using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Data;
using TaskFlow.Api.Models;

namespace TaskFlow.Api.Services;

public class TaskReminderJob
{
    private static readonly TimeSpan DueSoonWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan ReminderCooldown = TimeSpan.FromHours(12);

    private readonly TaskFlowDbContext _context;
    private readonly ILogger<TaskReminderJob> _logger;

    public TaskReminderJob(TaskFlowDbContext context, ILogger<TaskReminderJob> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task RunAsync()
    {
        var now = DateTime.UtcNow;
        var dueSoonCutoff = now.Add(DueSoonWindow);
        var cooldownCutoff = now.Subtract(ReminderCooldown);

        var candidateTasks = await _context.Tasks
            .Where(t => t.Status != TaskItemStatus.Completed)
            .Where(t => t.DueDate != null && t.DueDate <= dueSoonCutoff)
            .Where(t => t.LastReminderSentAt == null || t.LastReminderSentAt <= cooldownCutoff)
            .ToListAsync();

        if (candidateTasks.Count == 0)
        {
            _logger.LogInformation("TaskReminderJob: no tasks need a reminder right now.");
            return;
        }

        foreach (var task in candidateTasks)
        {
            var isOverdue = task.DueDate < now;

            var notification = new Notification
            {
                UserId = task.UserId,
                TaskItemId = task.Id,
                Type = isOverdue ? NotificationType.Overdue : NotificationType.DueSoon,
                Message = isOverdue
                    ? $"\"{task.Title}\" is overdue (was due {task.DueDate:yyyy-MM-dd})."
                    : $"\"{task.Title}\" is due soon ({task.DueDate:yyyy-MM-dd})."
            };

            _context.Notifications.Add(notification);
            task.LastReminderSentAt = now;

            _logger.LogInformation(
                "Reminder created for task {TaskId} (user {UserId}): {Message}",
                task.Id, task.UserId, notification.Message);
        }

        await _context.SaveChangesAsync();
    }
}
