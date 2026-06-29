using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using TaskFlow.Api.Dtos;
using TaskFlow.Api.Models;
using Xunit;

namespace TaskFlow.IntegrationTests;

public class NotificationEndpointsTests : IntegrationTestBase
{
    public NotificationEndpointsTests(TaskFlowApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task GetNotifications_WithoutToken_Returns401()
    {
        var response = await Client.GetAsync("/api/notifications");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetNotifications_AfterCompletingRecurringTask_ReturnsNotification()
    {
        var token = await RegisterAndGetTokenAsync();
        AuthenticateAs(token);

        var createDto = new CreateTaskDto { Title = "Weekly sync", RecurrenceIntervalDays = 7 };
        var createResponse = await Client.PostAsJsonAsync("/api/tasks", createDto);
        var created = await createResponse.Content.ReadFromJsonAsync<TaskResponseDto>();

        await Client.PatchAsJsonAsync($"/api/tasks/{created!.Id}/status", TaskItemStatus.Completed);

        var response = await Client.GetAsync("/api/notifications");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var notifications = await response.Content.ReadFromJsonAsync<List<NotificationResponseDto>>();
        notifications.Should().NotBeEmpty();
        notifications.Should().Contain(n => !n.IsRead);
    }

    [Fact]
    public async Task MarkAsRead_UpdatesNotificationState()
    {
        var token = await RegisterAndGetTokenAsync();
        AuthenticateAs(token);

        var createDto = new CreateTaskDto { Title = "Daily standup", RecurrenceIntervalDays = 1 };
        var createResponse = await Client.PostAsJsonAsync("/api/tasks", createDto);
        var created = await createResponse.Content.ReadFromJsonAsync<TaskResponseDto>();

        await Client.PatchAsJsonAsync($"/api/tasks/{created!.Id}/status", TaskItemStatus.Completed);

        var listResponse = await Client.GetAsync("/api/notifications");
        var notifications = await listResponse.Content.ReadFromJsonAsync<List<NotificationResponseDto>>();
        var firstNotification = notifications!.First();

        var markReadResponse = await Client.PatchAsync(
            $"/api/notifications/{firstNotification.Id}/read", new StringContent(string.Empty));
        markReadResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await markReadResponse.Content.ReadFromJsonAsync<NotificationResponseDto>();
        updated!.IsRead.Should().BeTrue();
    }

    [Fact]
    public async Task MarkAllAsRead_ClearsUnreadFilter()
    {
        var token = await RegisterAndGetTokenAsync();
        AuthenticateAs(token);

        var createDto = new CreateTaskDto { Title = "Monthly report", RecurrenceIntervalDays = 30 };
        var createResponse = await Client.PostAsJsonAsync("/api/tasks", createDto);
        var created = await createResponse.Content.ReadFromJsonAsync<TaskResponseDto>();

        await Client.PatchAsJsonAsync($"/api/tasks/{created!.Id}/status", TaskItemStatus.Completed);

        var markAllResponse = await Client.PatchAsync(
            "/api/notifications/read-all", new StringContent(string.Empty));
        markAllResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var unreadResponse = await Client.GetAsync("/api/notifications?unreadOnly=true");
        var unread = await unreadResponse.Content.ReadFromJsonAsync<List<NotificationResponseDto>>();
        unread.Should().BeEmpty();
    }
}
