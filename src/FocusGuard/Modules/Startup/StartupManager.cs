using System.Diagnostics;
using FocusGuard.Modules.Configuration;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;
using FocusGuard.Modules.Overlay;
using Serilog;

namespace FocusGuard.Modules.Startup;

/// <summary>
/// Implementation of Windows startup management
/// </summary>
public class StartupManager : IStartupManager
{
    private const string AppName = "FocusGuard";

    private readonly IDataPersistence _persistence;
    private readonly ITaskManager _taskManager;
    private readonly ITimingEngine _timingEngine;
    private readonly IOverlayManager _overlayManager;
    private readonly IStartupRegistry _startupRegistry;
    private readonly IConfigurationManager _configurationManager;

    public bool IsRegisteredForStartup => CheckStartupRegistration();

    public event EventHandler<InitializationEventArgs>? InitializationComplete;
    public event EventHandler<InitializationErrorEventArgs>? InitializationError;

    public StartupManager(
        IDataPersistence persistence,
        ITaskManager taskManager,
        ITimingEngine timingEngine,
        IOverlayManager overlayManager,
        IConfigurationManager? configurationManager = null)
        : this(persistence, taskManager, timingEngine, overlayManager, new WindowsStartupRegistry(), configurationManager)
    {
    }

    internal StartupManager(
        IDataPersistence persistence,
        ITaskManager taskManager,
        ITimingEngine timingEngine,
        IOverlayManager overlayManager,
        IStartupRegistry startupRegistry,
        IConfigurationManager? configurationManager = null)
    {
        _persistence = persistence;
        _taskManager = taskManager;
        _timingEngine = timingEngine;
        _overlayManager = overlayManager;
        _startupRegistry = startupRegistry;
        _configurationManager = configurationManager ?? new ConfigurationManager(persistence, timingEngine);
    }

    public Task<bool> RegisterStartupAsync()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exePath))
            {
                Log.Error("Could not get executable path for startup registration");
                return Task.FromResult(false);
            }

            _startupRegistry.SetValue(AppName, $"\"{exePath}\"");
            Log.Information("Registered application for Windows startup");
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to register for Windows startup");
            return Task.FromResult(false);
        }
    }

    public Task<bool> UnregisterStartupAsync()
    {
        try
        {
            _startupRegistry.DeleteValue(AppName);
            Log.Information("Unregistered application from Windows startup");
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to unregister from Windows startup");
            return Task.FromResult(false);
        }
    }

    private bool CheckStartupRegistration()
    {
        try
        {
            return _startupRegistry.GetValue(AppName) != null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to check startup registration");
            return false;
        }
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Log.Information("Starting FocusGuard initialization...");

            // Step 1: Initialize database. The schema has to exist before configuration rows can be read.
            Log.Debug("Initializing database...");
            await _persistence.InitializeAsync();

            // Step 2: Load configuration and apply the interruption interval before the timer starts.
            Log.Debug("Loading configuration...");
            var configuration = await _configurationManager.LoadAsync();
            if (_configurationManager.IsLoaded)
            {
                _timingEngine.IntervalSeconds = configuration.IntervalSeconds;
            }

            // Step 3: Load tasks
            Log.Debug("Loading tasks...");
            var tasks = await _taskManager.GetTasksAsync();
            Log.Debug("Loaded {Count} tasks", tasks.Count());

            // Step 4: Reset progress on startup (new session)
            Log.Debug("Resetting task progress for new session...");
            await _taskManager.ResetDailyProgressAsync();

            // Step 5: Initialize timing engine
            Log.Debug("Starting timing engine...");
            _timingEngine.Start();

            // Step 6: Set up interruption handler
            _timingEngine.InterruptionTriggered += OnInterruptionTriggered;

            Log.Information("FocusGuard initialization complete");
            InitializationComplete?.Invoke(this, new InitializationEventArgs { CompletedAt = DateTime.UtcNow });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to initialize FocusGuard");
            InitializationError?.Invoke(this, new InitializationErrorEventArgs
            {
                Message = "Failed to initialize application",
                Exception = ex
            });
            throw;
        }
    }

    private async void OnInterruptionTriggered(object? sender, Timing.InterruptionEventArgs e)
    {
        Log.Information("Interruption triggered at {Time}", e.TriggeredAt);
        
        try
        {
            var tasks = (await _taskManager.GetTasksAsync()).ToList();
            
            if (tasks.Count == 0)
            {
                Log.Warning("No tasks found for interruption - skipping modal");
                return;
            }
            
            // Subscribe to progress reports to save them
            _overlayManager.ProgressReportCompleted -= OnProgressReportCompleted;
            _overlayManager.ProgressReportCompleted += OnProgressReportCompleted;
            
            await _overlayManager.ShowAsync(tasks);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error handling interruption");
        }
    }

    private async void OnProgressReportCompleted(object? sender, ProgressReportEventArgs e)
    {
        Log.Information("Saving progress reports for {Count} tasks", e.TaskProgress.Count);
        
        try
        {
            foreach (var kvp in e.TaskProgress)
            {
                var taskId = kvp.Key;
                var progressPercentage = kvp.Value;
                var notes = e.TaskNotes.TryGetValue(taskId, out var n) ? n : null;
                
                await _taskManager.RecordProgressPercentageAsync(taskId, progressPercentage, notes);
            }
            
            Log.Information("Progress reports saved successfully");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error saving progress reports");
        }
    }
}
