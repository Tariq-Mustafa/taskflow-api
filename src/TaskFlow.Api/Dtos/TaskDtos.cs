using System.ComponentModel.DataAnnotations;
using TaskFlow.Api.Models;

namespace TaskFlow.Api.Dtos;

public class CreateTaskDto
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateTime? DueDate { get; set; }

    [Range(1, 365)]
    public int? RecurrenceIntervalDays { get; set; }
}

public class UpdateTaskDto
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    public TaskItemStatus Status { get; set; }

    public TaskPriority Priority { get; set; }

    public DateTime? DueDate { get; set; }

    [Range(1, 365)]
    public int? RecurrenceIntervalDays { get; set; }
}

public class TaskResponseDto
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Status { get; set; } = string.Empty;

    public string Priority { get; set; } = string.Empty;

    public DateTime? DueDate { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public bool IsRecurring { get; set; }

    public int? RecurrenceIntervalDays { get; set; }

    public int? ParentTaskId { get; set; }

    public static TaskResponseDto FromEntity(TaskItem task) => new()
    {
        Id = task.Id,
        Title = task.Title,
        Description = task.Description,
        Status = task.Status.ToString(),
        Priority = task.Priority.ToString(),
        DueDate = task.DueDate,
        CreatedAt = task.CreatedAt,
        UpdatedAt = task.UpdatedAt,
        IsRecurring = task.IsRecurring,
        RecurrenceIntervalDays = task.RecurrenceIntervalDays,
        ParentTaskId = task.ParentTaskId
    };
}

public enum TaskSortBy
{
    CreatedAt = 0,
    DueDate = 1,
    Priority = 2,
    Title = 3
}

public class TaskQueryParameters
{
    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public TaskItemStatus? Status { get; set; }

    public TaskPriority? Priority { get; set; }

    public string? Search { get; set; }

    public DateTime? DueBefore { get; set; }

    public DateTime? DueAfter { get; set; }

    public TaskSortBy SortBy { get; set; } = TaskSortBy.CreatedAt;

    public bool Descending { get; set; } = true;
}

public class PagedResultDto<T>
{
    public List<T> Items { get; set; } = new();

    public int PageNumber { get; set; }

    public int PageSize { get; set; }

    public int TotalCount { get; set; }

    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => PageNumber > 1;

    public bool HasNextPage => PageNumber < TotalPages;
}
