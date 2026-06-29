using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.Api.Data;
using TaskFlow.Api.Models;
using TaskFlow.Api.Services;
using TaskFlow.Tests.Helpers;
using Xunit;

namespace TaskFlow.Tests.Services;

public class TaskReminderJobTests : IDisposable
{
    private readonly TaskFlowDbContext _context;
    private readonly TaskReminderJob _job;
    private const int TestUserId = 1;

    public TaskReminderJobTests()
    {
        _context = TestDbContextFactory.Create();
        _job = new TaskReminderJob(_context, NullLogger<TaskReminderJob>.Instance);

        SeedUser();
    }

    private void SeedUser()
    {
        _context.Users.Add(new User
        {
            Id = TestUserId,
            Username = "reminderuser",
            Email = "reminderuser@example.com",
            PasswordHash = "irrelevant-for-these-tests"
        });
        _context.SaveChanges();
    }

    private TaskItem AddTask(
        string title,
        DateTime? dueDate,
        TaskItemStatus status = TaskItemStatus.Pending,
        DateTime? lastReminderSentAt = null)
    {
        var task = new TaskItem
        {
            Title = title,
            DueDate = dueDate,
            Status = status,
            LastReminderSentAt = lastReminderSentAt,
            UserId = TestUserId
        };

        _context.Tasks.Add(task);
        _context.SaveChanges();

        return task;
    }

    [Fact]
    public async Task RunAsync_TaskDueSoon_CreatesDueSoonNotification()
    {
        var task = AddTask("Submit report", dueDate: DateTime.UtcNow.AddHours(2));

        await _job.RunAsync();

        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.TaskItemId == task.Id);

        notification.Should().NotBeNull();
        notification!.Type.Should().Be(NotificationType.DueSoon);
        notification.Message.Should().Contain("due soon");
    }

    [Fact]
    public async Task RunAsync_TaskAlreadyOverdue_CreatesOverdueNotification()
    {
        var task = AddTask("Pay invoice", dueDate: DateTime.UtcNow.AddHours(-5));

        await _job.RunAsync();

        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.TaskItemId == task.Id);

        notification.Should().NotBeNull();
        notification!.Type.Should().Be(NotificationType.Overdue);
        notification.Message.Should().Contain("overdue");
    }

    [Fact]
    public async Task RunAsync_TaskDueFarInTheFuture_CreatesNoNotification()
    {
        AddTask("Plan next quarter", dueDate: DateTime.UtcNow.AddDays(5));

        await _job.RunAsync();

        var anyNotifications = await _context.Notifications.AnyAsync();

        anyNotifications.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_TaskWithNoDueDate_CreatesNoNotification()
    {
        AddTask("Someday task", dueDate: null);

        await _job.RunAsync();

        var anyNotifications = await _context.Notifications.AnyAsync();

        anyNotifications.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_CompletedTask_CreatesNoNotificationEvenIfOverdue()
    {
        AddTask("Finished early", dueDate: DateTime.UtcNow.AddHours(-1), status: TaskItemStatus.Completed);

        await _job.RunAsync();

        var anyNotifications = await _context.Notifications.AnyAsync();

        anyNotifications.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_TaskWithRecentReminder_DoesNotSendAnotherWithinCooldown()
    {
        AddTask(
            "Already reminded",
            dueDate: DateTime.UtcNow.AddHours(1),
            lastReminderSentAt: DateTime.UtcNow.AddHours(-2));

        await _job.RunAsync();

        var anyNotifications = await _context.Notifications.AnyAsync();

        anyNotifications.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_TaskWithReminderOlderThanCooldown_SendsAnotherReminder()
    {
        var task = AddTask(
            "Still overdue",
            dueDate: DateTime.UtcNow.AddHours(-1),
            lastReminderSentAt: DateTime.UtcNow.AddHours(-13));

        await _job.RunAsync();

        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.TaskItemId == task.Id);

        notification.Should().NotBeNull(
            "the cooldown window has passed, so a new reminder should be sent");
    }

    [Fact]
    public async Task RunAsync_SendingReminder_UpdatesLastReminderSentAt()
    {
        var task = AddTask("Needs a nudge", dueDate: DateTime.UtcNow.AddHours(3));

        await _job.RunAsync();

        var updatedTask = await _context.Tasks.FirstAsync(t => t.Id == task.Id);

        updatedTask.LastReminderSentAt.Should().NotBeNull();
        updatedTask.LastReminderSentAt!.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RunAsync_NoCandidateTasks_CompletesWithoutError()
    {
        var act = async () => await _job.RunAsync();

        await act.Should().NotThrowAsync();

        var anyNotifications = await _context.Notifications.AnyAsync();
        anyNotifications.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_MultipleCandidateTasks_CreatesOneNotificationPerTask()
    {
        AddTask("Task A", dueDate: DateTime.UtcNow.AddHours(1));
        AddTask("Task B", dueDate: DateTime.UtcNow.AddHours(-1));
        AddTask("Task C", dueDate: DateTime.UtcNow.AddHours(10));

        await _job.RunAsync();

        var notificationCount = await _context.Notifications.CountAsync();

        notificationCount.Should().Be(3);
    }

    [Fact]
    public async Task RunAsync_NotificationsAreScopedToTheCorrectUser()
    {
        _context.Users.Add(new User
        {
            Id = 2,
            Username = "seconduser",
            Email = "seconduser@example.com",
            PasswordHash = "irrelevant"
        });
        await _context.SaveChangesAsync();

        var task = new TaskItem
        {
            Title = "Someone else's task",
            DueDate = DateTime.UtcNow.AddHours(1),
            UserId = 2
        };
        _context.Tasks.Add(task);
        await _context.SaveChangesAsync();

        await _job.RunAsync();

        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.TaskItemId == task.Id);

        notification.Should().NotBeNull();
        notification!.UserId.Should().Be(2);
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
