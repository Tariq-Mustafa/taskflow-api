using System.ComponentModel.DataAnnotations.Schema;

namespace TaskFlow.Api.Models;

public enum TaskItemStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2
}

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

public class TaskItem
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public TaskItemStatus Status { get; set; } = TaskItemStatus.Pending;

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateTime? DueDate { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int? RecurrenceIntervalDays { get; set; }

    [NotMapped]
    public bool IsRecurring => RecurrenceIntervalDays is > 0;

    public int? ParentTaskId { get; set; }

    public TaskItem? ParentTask { get; set; }

    public DateTime? LastReminderSentAt { get; set; }

    public int UserId { get; set; }

    public User? User { get; set; }
}

