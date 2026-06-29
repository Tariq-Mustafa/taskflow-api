using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Data;
using TaskFlow.Api.Dtos;
using TaskFlow.Api.Helpers;
using TaskFlow.Api.Models;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class TasksController : ControllerBase
{
    private readonly TaskFlowDbContext _context;
    private readonly IValidator<CreateTaskDto> _createValidator;
    private readonly IValidator<UpdateTaskDto> _updateValidator;
    private readonly IValidator<TaskQueryParameters> _queryValidator;

    public TasksController(
        TaskFlowDbContext context,
        IValidator<CreateTaskDto> createValidator,
        IValidator<UpdateTaskDto> updateValidator,
        IValidator<TaskQueryParameters> queryValidator)
    {
        _context = context;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _queryValidator = queryValidator;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<TaskResponseDto>>> GetTasks(
        [FromQuery] TaskQueryParameters parameters)
    {
        var validationError = await this.ValidateAsync(_queryValidator, parameters);
        if (validationError is not null)
        {
            return validationError;
        }

        var pageNumber = parameters.PageNumber;
        var pageSize = parameters.PageSize;

        var userId = User.GetUserId();

        var query = _context.Tasks
            .Where(t => t.UserId == userId)
            .AsQueryable();

        if (parameters.Status is not null)
        {
            query = query.Where(t => t.Status == parameters.Status);
        }

        if (parameters.Priority is not null)
        {
            query = query.Where(t => t.Priority == parameters.Priority);
        }

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim();

            query = query.Where(t =>
                t.Title.Contains(term) ||
                (t.Description != null && t.Description.Contains(term)));
        }

        if (parameters.DueAfter is not null)
        {
            query = query.Where(t => t.DueDate >= parameters.DueAfter);
        }

        if (parameters.DueBefore is not null)
        {
            query = query.Where(t => t.DueDate <= parameters.DueBefore);
        }

        query = ApplySort(query, parameters.SortBy, parameters.Descending);

        var totalCount = await query.CountAsync();

        var taskEntities = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var tasks = taskEntities.Select(TaskResponseDto.FromEntity).ToList();

        return Ok(new PagedResultDto<TaskResponseDto>
        {
            Items = tasks,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        });
    }

    private static IQueryable<TaskItem> ApplySort(
        IQueryable<TaskItem> query, TaskSortBy sortBy, bool descending)
    {
        return sortBy switch
        {
            TaskSortBy.DueDate => descending
                ? query.OrderByDescending(t => t.DueDate)
                : query.OrderBy(t => t.DueDate),

            TaskSortBy.Priority => descending
                ? query.OrderByDescending(t => t.Priority)
                : query.OrderBy(t => t.Priority),

            TaskSortBy.Title => descending
                ? query.OrderByDescending(t => t.Title)
                : query.OrderBy(t => t.Title),

            _ => descending
                ? query.OrderByDescending(t => t.CreatedAt)
                : query.OrderBy(t => t.CreatedAt)
        };
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TaskResponseDto>> GetTaskById(int id)
    {
        var userId = User.GetUserId();

        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        return Ok(TaskResponseDto.FromEntity(task));
    }

    [HttpPost]
    public async Task<ActionResult<TaskResponseDto>> CreateTask(CreateTaskDto dto)
    {
        var validationError = await this.ValidateAsync(_createValidator, dto);
        if (validationError is not null)
        {
            return validationError;
        }

        var userId = User.GetUserId();

        var task = new TaskItem
        {
            Title = dto.Title,
            Description = dto.Description,
            Priority = dto.Priority,
            DueDate = dto.DueDate,
            RecurrenceIntervalDays = dto.RecurrenceIntervalDays,
            UserId = userId
        };

        _context.Tasks.Add(task);
        await _context.SaveChangesAsync();

        var response = TaskResponseDto.FromEntity(task);

        return CreatedAtAction(nameof(GetTaskById), new { id = task.Id }, response);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateTask(int id, UpdateTaskDto dto)
    {
        var validationError = await this.ValidateAsync(_updateValidator, dto);
        if (validationError is not null)
        {
            return validationError;
        }

        var userId = User.GetUserId();

        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        var wasCompletedBeforeUpdate = task.Status == TaskItemStatus.Completed;

        task.Title = dto.Title;
        task.Description = dto.Description;
        task.Status = dto.Status;
        task.Priority = dto.Priority;
        task.DueDate = dto.DueDate;
        task.RecurrenceIntervalDays = dto.RecurrenceIntervalDays;
        task.UpdatedAt = DateTime.UtcNow;

        await MaybeSpawnNextRecurrenceAsync(task, wasCompletedBeforeUpdate);

        await _context.SaveChangesAsync();

        return Ok(TaskResponseDto.FromEntity(task));
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateTaskStatus(int id, [FromBody] TaskItemStatus status)
    {
        var userId = User.GetUserId();

        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        var wasCompletedBeforeUpdate = task.Status == TaskItemStatus.Completed;

        task.Status = status;
        task.UpdatedAt = DateTime.UtcNow;

        await MaybeSpawnNextRecurrenceAsync(task, wasCompletedBeforeUpdate);

        await _context.SaveChangesAsync();

        return Ok(TaskResponseDto.FromEntity(task));
    }

    private async Task MaybeSpawnNextRecurrenceAsync(TaskItem task, bool wasCompletedBeforeUpdate)
    {
        var justCompleted = !wasCompletedBeforeUpdate && task.Status == TaskItemStatus.Completed;

        if (!justCompleted || !task.IsRecurring)
        {
            return;
        }

        var intervalDays = task.RecurrenceIntervalDays!.Value;
        var nextDueDate = (task.DueDate ?? DateTime.UtcNow).AddDays(intervalDays);

        var nextOccurrence = new TaskItem
        {
            Title = task.Title,
            Description = task.Description,
            Priority = task.Priority,
            Status = TaskItemStatus.Pending,
            DueDate = nextDueDate,
            RecurrenceIntervalDays = intervalDays,
            ParentTaskId = task.Id,
            UserId = task.UserId
        };

        _context.Tasks.Add(nextOccurrence);

        _context.Notifications.Add(new Notification
        {
            UserId = task.UserId,
            Type = NotificationType.RecurringTaskCreated,
            Message = $"\"{task.Title}\" repeats every {intervalDays} day(s) — " +
                      $"the next occurrence is due {nextDueDate:yyyy-MM-dd}."
        });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteTask(int id)
    {
        var userId = User.GetUserId();

        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        task.IsDeleted = true;
        task.DeletedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return NoContent();
    }

    [HttpGet("deleted")]
    public async Task<ActionResult<List<TaskResponseDto>>> GetDeletedTasks()
    {
        var userId = User.GetUserId();

        var deletedTasks = await _context.Tasks
            .IgnoreQueryFilters()
            .Where(t => t.UserId == userId && t.IsDeleted)
            .OrderByDescending(t => t.DeletedAt)
            .ToListAsync();

        return Ok(deletedTasks.Select(TaskResponseDto.FromEntity).ToList());
    }

    [HttpPost("{id:int}/restore")]
    public async Task<ActionResult<TaskResponseDto>> RestoreTask(int id)
    {
        var userId = User.GetUserId();

        var task = await _context.Tasks
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        if (!task.IsDeleted)
        {
            return BadRequest(new { message = "This task is not deleted." });
        }

        task.IsDeleted = false;
        task.DeletedAt = null;

        await _context.SaveChangesAsync();

        return Ok(TaskResponseDto.FromEntity(task));
    }

    [HttpDelete("{id:int}/permanent")]
    public async Task<IActionResult> PermanentlyDeleteTask(int id)
    {
        var userId = User.GetUserId();

        var task = await _context.Tasks
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

        if (task is null)
        {
            return NotFound(new { message = $"Task {id} was not found." });
        }

        if (!task.IsDeleted)
        {
            return BadRequest(new { message = "Move this task to trash before purging it permanently." });
        }

        _context.Tasks.Remove(task);
        await _context.SaveChangesAsync();

        return NoContent();
    }
}
