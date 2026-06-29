using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using TaskFlow.Api.Dtos;
using TaskFlow.Api.Models;
using Xunit;

namespace TaskFlow.IntegrationTests;

public class TaskEndpointsTests : IntegrationTestBase
{
    public TaskEndpointsTests(TaskFlowApiFactory factory) : base(factory)
    {
    }

    private async Task AuthenticateAsNewUserAsync()
    {
        var token = await RegisterAndGetTokenAsync();
        AuthenticateAs(token);
    }

    [Fact]
    public async Task FullCrudLifecycle_CreateReadUpdateDelete_WorksEndToEnd()
    {
        await AuthenticateAsNewUserAsync();

        var createDto = new CreateTaskDto { Title = "Write integration tests", Priority = TaskPriority.High };
        var createResponse = await Client.PostAsJsonAsync("/api/tasks", createDto);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content.ReadFromJsonAsync<TaskResponseDto>();
        created!.Title.Should().Be("Write integration tests");

        var getResponse = await Client.GetAsync($"/api/tasks/{created.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updateDto = new UpdateTaskDto
        {
            Title = "Write integration tests (updated)",
            Status = TaskItemStatus.InProgress,
            Priority = TaskPriority.Medium
        };
        var updateResponse = await Client.PutAsJsonAsync($"/api/tasks/{created.Id}", updateDto);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await updateResponse.Content.ReadFromJsonAsync<TaskResponseDto>();
        updated!.Title.Should().Be("Write integration tests (updated)");
        updated.Status.Should().Be(nameof(TaskItemStatus.InProgress));

        var deleteResponse = await Client.DeleteAsync($"/api/tasks/{created.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getAfterDelete = await Client.GetAsync($"/api/tasks/{created.Id}");
        getAfterDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteThenRestore_TaskBecomesVisibleAgain()
    {
        await AuthenticateAsNewUserAsync();

        var created = await CreateTaskAsync("Task to restore");

        await Client.DeleteAsync($"/api/tasks/{created.Id}");

        var restoreResponse = await Client.PostAsync($"/api/tasks/{created.Id}/restore", new StringContent(string.Empty));
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var getResponse = await Client.GetAsync($"/api/tasks/{created.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteThenPermanentlyDelete_TaskIsGoneForGood()
    {
        await AuthenticateAsNewUserAsync();

        var created = await CreateTaskAsync("Task to purge");

        await Client.DeleteAsync($"/api/tasks/{created.Id}");

        var purgeResponse = await Client.DeleteAsync($"/api/tasks/{created.Id}/permanent");
        purgeResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var restoreResponse = await Client.PostAsync($"/api/tasks/{created.Id}/restore", new StringContent(string.Empty));
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetDeletedTasks_ListsOnlyTrashedTasks()
    {
        await AuthenticateAsNewUserAsync();

        var kept = await CreateTaskAsync("Keep me");
        var trashed = await CreateTaskAsync("Trash me");

        await Client.DeleteAsync($"/api/tasks/{trashed.Id}");

        var response = await Client.GetAsync("/api/tasks/deleted");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var deletedTasks = await response.Content.ReadFromJsonAsync<List<TaskResponseDto>>();
        deletedTasks.Should().ContainSingle(t => t.Id == trashed.Id);
        deletedTasks.Should().NotContain(t => t.Id == kept.Id);
    }

    [Fact]
    public async Task GetTasks_SearchQueryParameter_FiltersResultsOverHttp()
    {
        await AuthenticateAsNewUserAsync();

        await CreateTaskAsync("Buy milk");
        await CreateTaskAsync("Buy bread");
        await CreateTaskAsync("Walk the dog");

        var response = await Client.GetAsync("/api/tasks?search=Buy");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await response.Content.ReadFromJsonAsync<PagedResultDto<TaskResponseDto>>();
        paged!.TotalCount.Should().Be(2);
        paged.Items.Should().OnlyContain(t => t.Title.Contains("Buy"));
    }

    [Fact]
    public async Task GetTasks_PriorityAndSortQueryParameters_WorkTogetherOverHttp()
    {
        await AuthenticateAsNewUserAsync();

        await CreateTaskAsync("Low priority B", TaskPriority.Low);
        await CreateTaskAsync("Low priority A", TaskPriority.Low);
        await CreateTaskAsync("High priority task", TaskPriority.High);

        var response = await Client.GetAsync(
            "/api/tasks?priority=Low&sortBy=Title&descending=false");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await response.Content.ReadFromJsonAsync<PagedResultDto<TaskResponseDto>>();
        paged!.Items.Should().HaveCount(2);
        paged.Items.Select(t => t.Title).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task GetTasks_PaginationQueryParameters_WorkOverHttp()
    {
        await AuthenticateAsNewUserAsync();

        for (var i = 1; i <= 5; i++)
        {
            await CreateTaskAsync($"Task {i}");
        }

        var response = await Client.GetAsync("/api/tasks?pageNumber=2&pageSize=2");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await response.Content.ReadFromJsonAsync<PagedResultDto<TaskResponseDto>>();
        paged!.Items.Should().HaveCount(2);
        paged.TotalCount.Should().Be(5);
        paged.PageNumber.Should().Be(2);
    }

    [Fact]
    public async Task CompletingRecurringTask_CreatesNextOccurrenceVisibleOverHttp()
    {
        await AuthenticateAsNewUserAsync();

        var created = await CreateTaskAsync("Water the plants", recurrenceIntervalDays: 7);

        var statusResponse = await Client.PatchAsJsonAsync(
            $"/api/tasks/{created.Id}/status", TaskItemStatus.Completed);
        statusResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var listResponse = await Client.GetAsync("/api/tasks?pageSize=50");
        var paged = await listResponse.Content.ReadFromJsonAsync<PagedResultDto<TaskResponseDto>>();

        paged!.Items.Should().Contain(t =>
            t.Title == "Water the plants" && t.Id != created.Id,
            "completing a recurring task should create a new pending occurrence");
    }

    [Fact]
    public async Task CompletingRecurringTask_CreatesInAppNotification()
    {
        await AuthenticateAsNewUserAsync();

        var created = await CreateTaskAsync("Pay rent", recurrenceIntervalDays: 30);

        await Client.PatchAsJsonAsync($"/api/tasks/{created.Id}/status", TaskItemStatus.Completed);

        var notificationsResponse = await Client.GetAsync("/api/notifications");
        notificationsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var notifications = await notificationsResponse.Content
            .ReadFromJsonAsync<List<NotificationResponseDto>>();

        notifications.Should().Contain(n => n.Type == nameof(NotificationType.RecurringTaskCreated));
    }

    [Fact]
    public async Task UsersCannotSeeOrModifyEachOthersTasks()
    {
        var tokenA = await RegisterAndGetTokenAsync("alice");
        AuthenticateAs(tokenA);
        var aliceTask = await CreateTaskAsync("Alice's private task");

        var tokenB = await RegisterAndGetTokenAsync("bob");
        AuthenticateAs(tokenB);

        var getResponse = await Client.GetAsync($"/api/tasks/{aliceTask.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound,
            "Bob should not be able to see Alice's task, even by guessing its id");

        var deleteResponse = await Client.DeleteAsync($"/api/tasks/{aliceTask.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound,
            "Bob should not be able to delete Alice's task either");
    }

    private async Task<TaskResponseDto> CreateTaskAsync(
        string title, TaskPriority priority = TaskPriority.Medium, int? recurrenceIntervalDays = null)
    {
        var dto = new CreateTaskDto
        {
            Title = title,
            Priority = priority,
            RecurrenceIntervalDays = recurrenceIntervalDays,
            DueDate = recurrenceIntervalDays is null ? null : DateTime.UtcNow.Date
        };

        var response = await Client.PostAsJsonAsync("/api/tasks", dto);
        response.EnsureSuccessStatusCode();

        var task = await response.Content.ReadFromJsonAsync<TaskResponseDto>();
        return task!;
    }
}
