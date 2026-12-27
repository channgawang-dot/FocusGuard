using Dapper;
using FocusGuard.Models;
using FocusGuard.Modules.Persistence;
using Serilog;

namespace FocusGuard.Modules.Tasks;

/// <summary>
/// Implementation of task management operations
/// </summary>
public class TaskManager : ITaskManager
{
    private readonly IDataPersistence _persistence;

    public event EventHandler<TaskEventArgs>? TaskUpdated;
    public event EventHandler<ProgressEventArgs>? ProgressRecorded;

    public TaskManager(IDataPersistence persistence)
    {
        _persistence = persistence;
    }

    public async Task<IEnumerable<TaskItem>> GetTasksAsync()
    {
        const string sql = "SELECT * FROM tasks ORDER BY priority DESC, created_at ASC";
        var tasks = await _persistence.QueryAsync<TaskItem>(sql);
        Log.Debug("Retrieved {Count} tasks", tasks.Count());
        return tasks;
    }

    public async Task<TaskItem?> GetTaskAsync(int taskId)
    {
        const string sql = "SELECT * FROM tasks WHERE id = @Id";
        return await _persistence.QueryAsync<TaskItem>(sql, new { Id = taskId })
            .ContinueWith(t => t.Result.FirstOrDefault());
    }

    public async Task<TaskItem> CreateTaskAsync(string name, string description, Priority priority, DateTime? targetCompletionTime)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Task name cannot be empty", nameof(name));

        const string sql = @"
            INSERT INTO tasks (name, description, priority, target_completion_time, current_status, progress_percentage, created_at, updated_at)
            VALUES (@Name, @Description, @Priority, @TargetCompletionTime, 0, 0, @CreatedAt, @UpdatedAt);
            SELECT last_insert_rowid();";

        var now = DateTime.UtcNow;
        var id = await _persistence.ExecuteScalarAsync<long>(sql, new
        {
            Name = name,
            Description = description,
            Priority = (int)priority,
            TargetCompletionTime = targetCompletionTime,
            CreatedAt = now,
            UpdatedAt = now
        });

        var task = new TaskItem
        {
            Id = (int)id,
            Name = name,
            Description = description,
            Priority = priority,
            TargetCompletionTime = targetCompletionTime,
            CurrentStatus = TaskProgressStatus.NotStarted,
            ProgressPercentage = 0,
            CreatedAt = now,
            UpdatedAt = now
        };

        Log.Information("Created task {Id}: {Name}", task.Id, task.Name);
        TaskUpdated?.Invoke(this, new TaskEventArgs { Task = task });
        return task;
    }

    public async Task UpdateTaskAsync(TaskItem task)
    {
        const string sql = @"
            UPDATE tasks 
            SET name = @Name, description = @Description, priority = @Priority, 
                target_completion_time = @TargetCompletionTime, progress_percentage = @ProgressPercentage,
                updated_at = @UpdatedAt
            WHERE id = @Id";

        task.UpdatedAt = DateTime.UtcNow;
        await _persistence.ExecuteAsync(sql, task);
        Log.Information("Updated task {Id}: {Name} (Progress: {Progress}%)", task.Id, task.Name, task.ProgressPercentage);
        TaskUpdated?.Invoke(this, new TaskEventArgs { Task = task });
    }

    public async Task DeleteTaskAsync(int taskId)
    {
        const string sql = "DELETE FROM tasks WHERE id = @Id";
        await _persistence.ExecuteAsync(sql, new { Id = taskId });
        Log.Information("Deleted task {Id}", taskId);
    }

    public async Task RecordProgressAsync(int taskId, TaskProgressStatus status, string? notes = null)
    {
        const string sql = @"
            INSERT INTO progress_records (task_id, status, notes, recorded_at)
            VALUES (@TaskId, @Status, @Notes, @RecordedAt);

            UPDATE tasks SET current_status = @Status, updated_at = @UpdatedAt WHERE id = @TaskId;";

        var now = DateTime.UtcNow;
        await _persistence.ExecuteAsync(sql, new
        {
            TaskId = taskId,
            Status = (int)status,
            Notes = notes ?? string.Empty,
            RecordedAt = now,
            UpdatedAt = now
        });

        var record = new ProgressRecord
        {
            TaskId = taskId,
            Status = status,
            Notes = notes ?? string.Empty,
            RecordedAt = now
        };

        Log.Information("Recorded progress for task {TaskId}: {Status}", taskId, status);
        ProgressRecorded?.Invoke(this, new ProgressEventArgs { Record = record });
    }

    /// <summary>
    /// Records progress percentage for a task
    /// </summary>
    public async Task RecordProgressPercentageAsync(int taskId, int progressPercentage, string? notes = null)
    {
        progressPercentage = Math.Clamp(progressPercentage, 0, 100);
        
        var status = progressPercentage switch
        {
            0 => TaskProgressStatus.NotStarted,
            100 => TaskProgressStatus.Completed,
            _ => TaskProgressStatus.InProgress
        };

        const string sql = @"
            INSERT INTO progress_records (task_id, status, progress_percentage, notes, recorded_at)
            VALUES (@TaskId, @Status, @ProgressPercentage, @Notes, @RecordedAt);

            UPDATE tasks SET current_status = @Status, progress_percentage = @ProgressPercentage, updated_at = @UpdatedAt WHERE id = @TaskId;";

        var now = DateTime.UtcNow;
        await _persistence.ExecuteAsync(sql, new
        {
            TaskId = taskId,
            Status = (int)status,
            ProgressPercentage = progressPercentage,
            Notes = notes ?? string.Empty,
            RecordedAt = now,
            UpdatedAt = now
        });

        var record = new ProgressRecord
        {
            TaskId = taskId,
            Status = status,
            Notes = notes ?? string.Empty,
            RecordedAt = now
        };

        Log.Information("Recorded progress for task {TaskId}: {Progress}% ({Status})", taskId, progressPercentage, status);
        ProgressRecorded?.Invoke(this, new ProgressEventArgs { Record = record });
    }

    public async Task<IEnumerable<ProgressRecord>> GetProgressHistoryAsync(int taskId)
    {
        const string sql = "SELECT * FROM progress_records WHERE task_id = @TaskId ORDER BY recorded_at DESC";
        return await _persistence.QueryAsync<ProgressRecord>(sql, new { TaskId = taskId });
    }

    public async Task ResetDailyProgressAsync()
    {
        const string sql = @"
            UPDATE tasks SET current_status = 0, progress_percentage = 0, updated_at = @UpdatedAt";

        await _persistence.ExecuteAsync(sql, new { UpdatedAt = DateTime.UtcNow });
        Log.Information("Reset daily progress for all tasks");
    }
}
