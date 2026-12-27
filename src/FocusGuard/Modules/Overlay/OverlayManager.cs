using FocusGuard.Models;
using Serilog;

namespace FocusGuard.Modules.Overlay;

/// <summary>
/// Implementation of overlay management
/// </summary>
public class OverlayManager : IOverlayManager
{
    private VerificationModalForm? _modal;
    private readonly SynchronizationContext? _syncContext;

    public bool IsVisible => _modal?.Visible ?? false;

    public event EventHandler<ProgressReportEventArgs>? ProgressReportCompleted;

    public OverlayManager()
    {
        // Capture the UI synchronization context on creation (should be on UI thread)
        _syncContext = SynchronizationContext.Current;
    }

    public Task ShowAsync(IEnumerable<TaskItem> tasks)
    {
        var taskList = tasks.ToList();
        Log.Information("Showing verification modal with {Count} tasks", taskList.Count);

        var tcs = new TaskCompletionSource<bool>();

        // Ensure we're on the UI thread
        if (_syncContext != null && SynchronizationContext.Current != _syncContext)
        {
            // We're on a background thread, marshal to UI thread
            _syncContext.Post(_ =>
            {
                try
                {
                    ShowModalInternal(taskList);
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Error showing modal on UI thread");
                    tcs.SetException(ex);
                }
            }, null);
        }
        else
        {
            // We're already on the UI thread
            try
            {
                ShowModalInternal(taskList);
                tcs.SetResult(true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error showing modal");
                tcs.SetException(ex);
            }
        }

        return tcs.Task;
    }

    private void ShowModalInternal(List<TaskItem> tasks)
    {
        // Create new modal if needed
        if (_modal == null || _modal.IsDisposed)
        {
            _modal = new VerificationModalForm();
            _modal.ProgressReportCompleted += OnProgressReportCompleted;
        }

        _modal.SetTasks(tasks);
        _modal.Show();
        _modal.BringToFront();
        _modal.Activate();
    }

    public void Hide()
    {
        Log.Information("Hiding verification modal");
        
        if (_modal == null) return;

        if (_syncContext != null && SynchronizationContext.Current != _syncContext)
        {
            _syncContext.Post(_ => HideModalInternal(), null);
        }
        else
        {
            HideModalInternal();
        }
    }

    private void HideModalInternal()
    {
        if (_modal != null && !_modal.IsDisposed)
        {
            _modal.HideIntentional();
        }
    }

    private void OnProgressReportCompleted(object? sender, ProgressReportEventArgs e)
    {
        Log.Information("Progress report completed for {Count} tasks with progress percentages", e.TaskProgress.Count);
        ProgressReportCompleted?.Invoke(this, e);
    }
}
