using FocusGuard.Models;

using FocusGuard.Models;

namespace FocusGuard.Modules.Overlay;

/// <summary>
/// Interface for managing the verification modal overlay
/// </summary>
public interface IOverlayManager
{
    /// <summary>
    /// Gets whether the overlay is currently visible
    /// </summary>
    bool IsVisible { get; }

    /// <summary>
    /// Shows the verification modal overlay
    /// </summary>
    Task ShowAsync(IEnumerable<TaskItem> tasks);

    /// <summary>
    /// Hides the verification modal overlay
    /// </summary>
    void Hide();

    /// <summary>
    /// Event raised when the user completes progress reporting
    /// </summary>
    event EventHandler<ProgressReportEventArgs>? ProgressReportCompleted;
}

public class ProgressReportEventArgs : EventArgs
{
    public Dictionary<int, TaskProgressStatus> TaskStatuses { get; set; } = new();
    public Dictionary<int, int> TaskProgress { get; set; } = new(); // 0-100 percentage
    public Dictionary<int, string> TaskNotes { get; set; } = new();
    public DateTime CompletedAt { get; set; }
}
