namespace TaskFlow.Api.Models;

public enum NotificationType
{
    DueSoon = 0,
    Overdue = 1,
    RecurringTaskCreated = 2
}

public class Notification
{
    public int Id { get; set; }

    public string Message { get; set; } = string.Empty;

    public NotificationType Type { get; set; }

    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int UserId { get; set; }

    public User? User { get; set; }

    public int? TaskItemId { get; set; }

    public TaskItem? TaskItem { get; set; }
}
