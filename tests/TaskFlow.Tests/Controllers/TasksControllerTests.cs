using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Controllers;
using TaskFlow.Api.Data;
using TaskFlow.Api.Dtos;
using TaskFlow.Api.Models;
using TaskFlow.Api.Validators;
using TaskFlow.Tests.Helpers;
using Xunit;

namespace TaskFlow.Tests.Controllers;

public class TasksControllerTests : IDisposable
{
    private readonly TaskFlowDbContext _context;
    private readonly TasksController _controller;
    private const int TestUserId = 1;

    public TasksControllerTests()
    {
        _context = TestDbContextFactory.Create();
        _controller = new TasksController(
            _context,
            new CreateTaskDtoValidator(),
            new UpdateTaskDtoValidator(),
            new TaskQueryParametersValidator());
        _controller.SetCurrentUser(TestUserId);

        SeedUser();
    }

    private void SeedUser()
    {
        _context.Users.Add(new User
        {
            Id = TestUserId,
            Username = "testuser",
            Email = "testuser@example.com",
            PasswordHash = "irrelevant-for-these-tests"
        });
        _context.SaveChanges();
    }

    [Fact]
    public async Task CreateTask_WithValidData_ReturnsCreatedTask()
    {
        var dto = new CreateTaskDto { Title = "Write unit tests", Priority = TaskPriority.High };

        var result = await _controller.CreateTask(dto);

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        var task = created.Value.Should().BeOfType<TaskResponseDto>().Subject;
        task.Title.Should().Be("Write unit tests");
        task.Priority.Should().Be(nameof(TaskPriority.High));
        task.Status.Should().Be(nameof(TaskItemStatus.Pending));
    }

    [Fact]
    public async Task GetTaskById_WhenTaskExists_ReturnsTask()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Buy groceries" });
        var createdTask = ((CreatedAtActionResult)created.Result!).Value as TaskResponseDto;

        var result = await _controller.GetTaskById(createdTask!.Id);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var task = ok.Value.Should().BeOfType<TaskResponseDto>().Subject;
        task.Title.Should().Be("Buy groceries");
    }

    [Fact]
    public async Task GetTaskById_WhenTaskDoesNotExist_ReturnsNotFound()
    {
        var result = await _controller.GetTaskById(999);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetTaskById_BelongingToAnotherUser_ReturnsNotFound()
    {
        _context.Users.Add(new User
        {
            Id = 2,
            Username = "otheruser",
            Email = "other@example.com",
            PasswordHash = "irrelevant"
        });
        _context.Tasks.Add(new TaskItem { Id = 50, Title = "Someone else's task", UserId = 2 });
        await _context.SaveChangesAsync();

        var result = await _controller.GetTaskById(50);

        result.Result.Should().BeOfType<NotFoundObjectResult>(
            "a user must not be able to fetch another user's task");
    }

    [Fact]
    public async Task UpdateTask_WhenTaskExists_UpdatesAndReturnsTask()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Original title" });
        var createdTask = ((CreatedAtActionResult)created.Result!).Value as TaskResponseDto;

        var updateDto = new UpdateTaskDto
        {
            Title = "Updated title",
            Status = TaskItemStatus.InProgress,
            Priority = TaskPriority.Low
        };

        var result = await _controller.UpdateTask(createdTask!.Id, updateDto);

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var task = ok.Value.Should().BeOfType<TaskResponseDto>().Subject;
        task.Title.Should().Be("Updated title");
        task.Status.Should().Be(nameof(TaskItemStatus.InProgress));
    }

    [Fact]
    public async Task UpdateTask_WhenTaskDoesNotExist_ReturnsNotFound()
    {
        var updateDto = new UpdateTaskDto { Title = "Doesn't matter" };

        var result = await _controller.UpdateTask(999, updateDto);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task DeleteTask_WhenTaskExists_SoftDeletesAndHidesFromNormalQueries()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Temporary task" });
        var createdTask = ((CreatedAtActionResult)created.Result!).Value as TaskResponseDto;

        var result = await _controller.DeleteTask(createdTask!.Id);

        result.Should().BeOfType<NoContentResult>();

        var getResult = await _controller.GetTaskById(createdTask.Id);
        getResult.Result.Should().BeOfType<NotFoundObjectResult>();

        var stillExists = await _context.Tasks
            .IgnoreQueryFilters()
            .AnyAsync(t => t.Id == createdTask.Id);
        stillExists.Should().BeTrue("soft delete should not remove the row from the database");
    }

    [Fact]
    public async Task DeleteTask_WhenTaskDoesNotExist_ReturnsNotFound()
    {
        var result = await _controller.DeleteTask(999);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetTasks_ReturnsOnlyCurrentUsersTasks()
    {
        await _controller.CreateTask(new CreateTaskDto { Title = "My task 1" });
        await _controller.CreateTask(new CreateTaskDto { Title = "My task 2" });

        _context.Users.Add(new User
        {
            Id = 2,
            Username = "otheruser",
            Email = "other@example.com",
            PasswordHash = "irrelevant"
        });
        _context.Tasks.Add(new TaskItem { Title = "Not mine", UserId = 2 });
        await _context.SaveChangesAsync();

        var result = await _controller.GetTasks(new TaskQueryParameters());

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.TotalCount.Should().Be(2);
        paged.Items.Should().OnlyContain(t => t.Title.StartsWith("My task"));
    }

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(2, 2, 2)]
    [InlineData(3, 2, 1)]
    public async Task GetTasks_Pagination_ReturnsCorrectPageSize(int pageNumber, int pageSize, int expectedCount)
    {
        for (var i = 1; i <= 5; i++)
        {
            await _controller.CreateTask(new CreateTaskDto { Title = $"Task {i}" });
        }

        var result = await _controller.GetTasks(new TaskQueryParameters
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.Should().HaveCount(expectedCount);
        paged.TotalCount.Should().Be(5);
        paged.PageNumber.Should().Be(pageNumber);
    }

    [Fact]
    public async Task GetTasks_FilteredByStatus_ReturnsOnlyMatchingTasks()
    {
        await _controller.CreateTask(new CreateTaskDto { Title = "Pending task" });
        var task2 = await _controller.CreateTask(new CreateTaskDto { Title = "In progress task" });
        var task2Id = (((CreatedAtActionResult)task2.Result!).Value as TaskResponseDto)!.Id;

        await _controller.UpdateTaskStatus(task2Id, TaskItemStatus.InProgress);

        var result = await _controller.GetTasks(new TaskQueryParameters
        {
            Status = TaskItemStatus.InProgress
        });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.Should().ContainSingle();
        paged.Items[0].Title.Should().Be("In progress task");
    }

    [Fact]
    public async Task GetTasks_PageSizeAboveMax_ReturnsBadRequest()
    {
        var result = await _controller.GetTasks(new TaskQueryParameters { PageSize = 500 });

        result.Result.Should().BeAssignableTo<ObjectResult>()
            .Which.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task GetTasks_ValidPageSize_ReturnsOk()
    {
        var result = await _controller.GetTasks(new TaskQueryParameters { PageSize = 50 });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.PageSize.Should().Be(50);
    }

    [Fact]
    public async Task GetDeletedTasks_ReturnsOnlySoftDeletedTasks()
    {
        var keep = await _controller.CreateTask(new CreateTaskDto { Title = "Keep me" });
        var trash = await _controller.CreateTask(new CreateTaskDto { Title = "Trash me" });

        var keepId = (((CreatedAtActionResult)keep.Result!).Value as TaskResponseDto)!.Id;
        var trashId = (((CreatedAtActionResult)trash.Result!).Value as TaskResponseDto)!.Id;

        await _controller.DeleteTask(trashId);

        var result = await _controller.GetDeletedTasks();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var deletedTasks = ok.Value.Should().BeAssignableTo<List<TaskResponseDto>>().Subject;
        deletedTasks.Should().ContainSingle(t => t.Id == trashId);
        deletedTasks.Should().NotContain(t => t.Id == keepId);
    }

    [Fact]
    public async Task RestoreTask_WhenSoftDeleted_MakesTaskVisibleAgain()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Oops deleted this" });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.DeleteTask(taskId);

        var restoreResult = await _controller.RestoreTask(taskId);

        var ok = restoreResult.Result.Should().BeOfType<OkObjectResult>().Subject;
        var restored = ok.Value.Should().BeOfType<TaskResponseDto>().Subject;
        restored.Id.Should().Be(taskId);

        var getResult = await _controller.GetTaskById(taskId);
        getResult.Result.Should().BeOfType<OkObjectResult>(
            "a restored task should be visible through normal queries again");
    }

    [Fact]
    public async Task RestoreTask_WhenNotDeleted_ReturnsBadRequest()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Never deleted" });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        var result = await _controller.RestoreTask(taskId);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task PermanentlyDeleteTask_WhenSoftDeleted_RemovesRowFromDatabase()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Doomed task" });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.DeleteTask(taskId);

        var result = await _controller.PermanentlyDeleteTask(taskId);

        result.Should().BeOfType<NoContentResult>();

        var stillExists = await _context.Tasks
            .IgnoreQueryFilters()
            .AnyAsync(t => t.Id == taskId);
        stillExists.Should().BeFalse("a permanently deleted task should no longer exist at all");
    }

    [Fact]
    public async Task PermanentlyDeleteTask_WhenNotSoftDeletedFirst_ReturnsBadRequest()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "Not in trash yet" });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        var result = await _controller.PermanentlyDeleteTask(taskId);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetTasks_SearchByTitle_ReturnsOnlyMatchingTasks()
    {
        await _controller.CreateTask(new CreateTaskDto { Title = "Buy milk" });
        await _controller.CreateTask(new CreateTaskDto { Title = "Buy bread" });
        await _controller.CreateTask(new CreateTaskDto { Title = "Walk the dog" });

        var result = await _controller.GetTasks(new TaskQueryParameters { Search = "Buy" });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.TotalCount.Should().Be(2);
        paged.Items.Should().OnlyContain(t => t.Title.Contains("Buy"));
    }

    [Fact]
    public async Task GetTasks_SearchByDescription_MatchesEvenIfTitleDiffers()
    {
        await _controller.CreateTask(new CreateTaskDto
        {
            Title = "Groceries",
            Description = "Don't forget the oat milk"
        });
        await _controller.CreateTask(new CreateTaskDto { Title = "Unrelated task" });

        var result = await _controller.GetTasks(new TaskQueryParameters { Search = "oat milk" });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.Should().ContainSingle(t => t.Title == "Groceries");
    }

    [Fact]
    public async Task GetTasks_FilteredByPriority_ReturnsOnlyMatchingTasks()
    {
        await _controller.CreateTask(new CreateTaskDto { Title = "Urgent fix", Priority = TaskPriority.High });
        await _controller.CreateTask(new CreateTaskDto { Title = "Someday task", Priority = TaskPriority.Low });

        var result = await _controller.GetTasks(new TaskQueryParameters { Priority = TaskPriority.High });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.Should().ContainSingle(t => t.Title == "Urgent fix");
    }

    [Fact]
    public async Task GetTasks_SortByTitleAscending_ReturnsAlphabeticalOrder()
    {
        await _controller.CreateTask(new CreateTaskDto { Title = "Zebra task" });
        await _controller.CreateTask(new CreateTaskDto { Title = "Apple task" });
        await _controller.CreateTask(new CreateTaskDto { Title = "Mango task" });

        var result = await _controller.GetTasks(new TaskQueryParameters
        {
            SortBy = TaskSortBy.Title,
            Descending = false
        });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.Select(t => t.Title).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task GetTasks_SortByDueDateDescending_ReturnsLatestDueDateFirst()
    {
        var now = DateTime.UtcNow;
        await _controller.CreateTask(new CreateTaskDto { Title = "Due soon", DueDate = now.AddDays(1) });
        await _controller.CreateTask(new CreateTaskDto { Title = "Due later", DueDate = now.AddDays(10) });

        var result = await _controller.GetTasks(new TaskQueryParameters
        {
            SortBy = TaskSortBy.DueDate,
            Descending = true
        });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var paged = ok.Value.Should().BeOfType<PagedResultDto<TaskResponseDto>>().Subject;
        paged.Items.First().Title.Should().Be("Due later");
    }

    [Fact]
    public async Task CreateTask_WithRecurrenceInterval_MarksTaskAsRecurring()
    {
        var dto = new CreateTaskDto { Title = "Water the plants", RecurrenceIntervalDays = 7 };

        var result = await _controller.CreateTask(dto);

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        var task = created.Value.Should().BeOfType<TaskResponseDto>().Subject;
        task.IsRecurring.Should().BeTrue();
        task.RecurrenceIntervalDays.Should().Be(7);
    }

    [Fact]
    public async Task UpdateTaskStatus_CompletingRecurringTask_CreatesNextOccurrence()
    {
        var dueDate = DateTime.UtcNow.Date;
        var created = await _controller.CreateTask(new CreateTaskDto
        {
            Title = "Water the plants",
            RecurrenceIntervalDays = 7,
            DueDate = dueDate
        });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.UpdateTaskStatus(taskId, TaskItemStatus.Completed);

        var nextOccurrence = await _context.Tasks
            .FirstOrDefaultAsync(t => t.ParentTaskId == taskId);

        nextOccurrence.Should().NotBeNull("completing a recurring task should spawn the next occurrence");
        nextOccurrence!.Status.Should().Be(TaskItemStatus.Pending);
        nextOccurrence.DueDate.Should().Be(dueDate.AddDays(7));
        nextOccurrence.RecurrenceIntervalDays.Should().Be(7);
    }

    [Fact]
    public async Task UpdateTaskStatus_CompletingRecurringTask_CreatesNotification()
    {
        var created = await _controller.CreateTask(new CreateTaskDto
        {
            Title = "Pay rent",
            RecurrenceIntervalDays = 30
        });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.UpdateTaskStatus(taskId, TaskItemStatus.Completed);

        var notificationExists = await _context.Notifications
            .AnyAsync(n => n.UserId == TestUserId && n.Type == NotificationType.RecurringTaskCreated);

        notificationExists.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateTaskStatus_CompletingNonRecurringTask_DoesNotCreateNextOccurrence()
    {
        var created = await _controller.CreateTask(new CreateTaskDto { Title = "One-off task" });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.UpdateTaskStatus(taskId, TaskItemStatus.Completed);

        var anyChildTasks = await _context.Tasks.AnyAsync(t => t.ParentTaskId == taskId);

        anyChildTasks.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateTaskStatus_CompletingRecurringTaskTwice_OnlyCreatesOneNextOccurrence()
    {
        var created = await _controller.CreateTask(new CreateTaskDto
        {
            Title = "Weekly review",
            RecurrenceIntervalDays = 7
        });
        var taskId = (((CreatedAtActionResult)created.Result!).Value as TaskResponseDto)!.Id;

        await _controller.UpdateTaskStatus(taskId, TaskItemStatus.Completed);
        await _controller.UpdateTaskStatus(taskId, TaskItemStatus.Completed);

        var occurrenceCount = await _context.Tasks.CountAsync(t => t.ParentTaskId == taskId);

        occurrenceCount.Should().Be(1, "re-saving an already-completed task should not spawn duplicate occurrences");
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
