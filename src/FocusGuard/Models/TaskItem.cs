namespace FocusGuard.Models;

/// <summary>
/// Represents a task in the FocusGuard system
/// </summary>
public class TaskItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Priority Priority { get; set; } = Priority.Medium;
    public DateTime? TargetCompletionTime { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public TaskProgressStatus CurrentStatus { get; set; } = TaskProgressStatus.NotStarted;
    
    /// <summary>
    /// Progress percentage (0-100). Reset to 0 on application startup.
    /// </summary>
    public int ProgressPercentage { get; set; } = 0;
}
