namespace FocusGuard.Models;

/// <summary>
/// Task priority levels
/// </summary>
public enum Priority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

/// <summary>
/// Task completion status
/// </summary>
public enum TaskProgressStatus
{
    NotStarted = 0,
    InProgress = 1,
    Completed = 2
}
