namespace FocusGuard.Models;

/// <summary>
/// Records progress self-reporting events for tasks
/// </summary>
public class ProgressRecord
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskProgressStatus Status { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
}
