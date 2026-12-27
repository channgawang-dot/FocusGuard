using FocusGuard.Models;

namespace FocusGuard.Modules.Tasks;

/// <summary>
/// Interface for task management operations
/// </summary>
public interface ITaskManager
{
    /// <summary>
    /// Gets all tasks for the current day
    /// </summary>
    Task<IEnumerable<TaskItem>> GetTasksAsync();

    /// <summary>
    /// Gets a specific task by ID
    /// </summary>
    Task<TaskItem?> GetTaskAsync(int taskId);

    /// <summary>
    /// Creates a new task
    /// </summary>
    Task<TaskItem> CreateTaskAsync(string name, string description, Priority priority, DateTime? targetCompletionTime);

    /// <summary>
    /// Updates an existing task
    /// </summary>
    Task UpdateTaskAsync(TaskItem task);

    /// <summary>
    /// Deletes a task
    /// </summary>
    Task DeleteTaskAsync(int taskId);

    /// <summary>
    /// Records progress for a task
    /// </summary>
    Task RecordProgressAsync(int taskId, TaskProgressStatus status, string? notes = null);

    /// <summary>
    /// Records progress percentage for a task (0-100)
    /// </summary>
    Task RecordProgressPercentageAsync(int taskId, int progressPercentage, string? notes = null);

    /// <summary>
    /// Gets progress history for a task
    /// </summary>
    Task<IEnumerable<ProgressRecord>> GetProgressHistoryAsync(int taskId);

    /// <summary>
    /// Resets progress for all tasks (called at startup)
    /// </summary>
    Task ResetDailyProgressAsync();

    /// <summary>
    /// Event raised when a task is updated
    /// </summary>
    event EventHandler<TaskEventArgs>? TaskUpdated;

    /// <summary>
    /// Event raised when progress is recorded
    /// </summary>
    event EventHandler<ProgressEventArgs>? ProgressRecorded;
}

public class TaskEventArgs : EventArgs
{
    public TaskItem Task { get; set; } = null!;
}

public class ProgressEventArgs : EventArgs
{
    public ProgressRecord Record { get; set; } = null!;
}
