using FocusGuard.Models;
using Serilog;

namespace FocusGuard.Modules.Overlay;

/// <summary>
/// Implementation of overlay management
/// </summary>
public class OverlayManager : IOverlayManager
{
    private VerificationModalForm? _modal;

    public bool IsVisible => _modal?.Visible ?? false;

    public event EventHandler<ProgressReportEventArgs>? ProgressReportCompleted;

    public Task ShowAsync(IEnumerable<TaskItem> tasks)
    {
        Log.Information("Showing verification modal");

        if (_modal == null || _modal.IsDisposed)
        {
            _modal = new VerificationModalForm();
            _modal.ProgressReportCompleted += OnProgressReportCompleted;
        }

        _modal.SetTasks(tasks.ToList());
        
        // Show the modal on the UI thread
        if (_modal.InvokeRequired)
        {
            _modal.Invoke(() => ShowModalInternal());
        }
        else
        {
            ShowModalInternal();
        }

        return Task.CompletedTask;
    }

    private void ShowModalInternal()
    {
        _modal?.Show();
        _modal?.BringToFront();
        _modal?.Activate();
    }

    public void Hide()
    {
        Log.Information("Hiding verification modal");
        
        if (_modal != null)
        {
            if (_modal.InvokeRequired)
            {
                _modal.Invoke(() => _modal.HideIntentional());
            }
            else
            {
                _modal.HideIntentional();
            }
        }
    }

    private void OnProgressReportCompleted(object? sender, ProgressReportEventArgs e)
    {
        Log.Information("Progress report completed for {Count} tasks", e.TaskStatuses.Count);
        ProgressReportCompleted?.Invoke(this, e);
    }
}
