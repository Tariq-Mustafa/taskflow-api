using TaskFlow.Api.Models;

namespace TaskFlow.Api.Dtos;

public class NotificationResponseDto
{
    public int Id { get; set; }

    public string Message { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; }

    public int? TaskItemId { get; set; }

    public static NotificationResponseDto FromEntity(Notification notification) => new()
    {
        Id = notification.Id,
        Message = notification.Message,
        Type = notification.Type.ToString(),
        IsRead = notification.IsRead,
        CreatedAt = notification.CreatedAt,
        TaskItemId = notification.TaskItemId
    };
}
