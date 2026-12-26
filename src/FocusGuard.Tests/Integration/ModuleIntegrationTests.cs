using FluentAssertions;
using FocusGuard.Models;
using FocusGuard.Modules.Configuration;
using FocusGuard.Modules.Overlay;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Startup;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;

namespace FocusGuard.Tests.Integration;

/// <summary>
/// Integration tests for component interactions: real SQLite file, real timing timer,
/// and StartupManager initialization across persistence, tasks, configuration, and timing.
/// The overlay is a recording stand-in because showing the fullscreen modal needs an interactive session.
/// **Validates: Requirements 6.3**
/// </summary>
public class ModuleIntegrationTests
{
    /// <summary>
    /// **Validates: Requirements 6.3**
    /// InitializeAsync opens the on-disk database, loads the stored interval and task roster,
    /// then starts the timing engine. A 1-second interval proves the timer was started with
    /// the configured value: the default 30-minute interval would not fire in this test.
    /// </summary>
    [Fact]
    public async Task InitializeAsync_WiresPersistenceTasksConfigurationAndTiming()
    {
        using var scope = new IntegrationScope(intervalSeconds: AppConfiguration.DefaultIntervalSeconds);
        var triggered = new TaskCompletionSource<InterruptionEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        scope.Timing.InterruptionTriggered += (_, args) => triggered.TrySetResult(args);

        await scope.Persistence.InitializeAsync();
        await scope.Configuration.SaveAsync(new AppConfiguration
        {
            IntervalSeconds = 1,
            SoundEnabled = false,
            StartWithWindows = true
        });

        var target = DateTime.UtcNow.AddHours(2);
        var created = await scope.Tasks.CreateTaskAsync(
            "Write the integration tests",
            "Cover startup, timing, and SQLite",
            Priority.High,
            target);

        InitializationEventArgs? completed = null;
        InitializationErrorEventArgs? failed = null;
        scope.Startup.InitializationComplete += (_, args) => completed = args;
        scope.Startup.InitializationError += (_, args) => failed = args;

        await scope.Startup.InitializeAsync();

        failed.Should().BeNull();
        completed.Should().NotBeNull();
        completed!.CompletedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));

        File.Exists(scope.DatabasePath).Should().BeTrue();
        scope.Persistence.DatabasePath.Should().Be(scope.DatabasePath);
        scope.DatabasePath.Should().NotContain(":memory:");

        scope.Configuration.IsLoaded.Should().BeTrue();
        scope.Configuration.IntervalSeconds.Should().Be(1);
        scope.Configuration.Current.SoundEnabled.Should().BeFalse();
        scope.Timing.IntervalSeconds.Should().Be(1);
        scope.Timing.IsRunning.Should().BeTrue();
        scope.Overlay.IsVisible.Should().BeFalse();

        var loaded = (await scope.Tasks.GetTasksAsync()).ToList();
        loaded.Should().ContainSingle(task => task.Id == created.Id && task.Name == "Write the integration tests");

        var shown = await scope.Overlay.Shown.WaitAsync(TimeSpan.FromSeconds(5));
        var interruption = await triggered.Task.WaitAsync(TimeSpan.FromSeconds(1));

        shown.Should().ContainSingle(task => task.Id == created.Id && task.Name == "Write the integration tests");
        scope.Overlay.IsVisible.Should().BeTrue();
        interruption.TriggeredAt.Should().BeCloseTo(
            scope.Timing.LastTickTimeUtc.AddSeconds(1),
            TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// **Validates: Requirements 6.3**
    /// The timing engine's real timer, not a simulated tick, raises InterruptionTriggered
    /// for a 1-second interval.
    /// </summary>
    [Fact]
    public async Task TimingEngine_ActualTimer_RaisesInterruptionWithinTwoSeconds()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new TaskCompletionSource<InterruptionEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.InterruptionTriggered += (_, args) => triggered.TrySetResult(args);

        var started = DateTime.UtcNow;
        engine.Start();

        engine.IsRunning.Should().BeTrue();
        var args = await triggered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        args.TriggeredAt.Should().BeCloseTo(started.AddSeconds(1), TimeSpan.FromSeconds(2));
        args.JitterMs.Should().BeGreaterOrEqualTo(0);
        engine.CurrentJitterMs.Should().BeGreaterOrEqualTo(0);
        engine.IsRunning.Should().BeTrue();

        engine.Stop();
        engine.IsRunning.Should().BeFalse();
    }

    /// <summary>
    /// **Validates: Requirements 6.3**
    /// Task and progress rows are written to a real SQLite file, survive a new connection,
    /// and a committed task delete removes that task's progress rows without touching another task.
    /// </summary>
    [Fact]
    public async Task RealSqliteFile_PersistsTasksAndCascadesProgressOnDelete()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FocusGuardIntegration", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "focusguard.db");
        SQLitePersistence? persistence = null;

        try
        {
            persistence = new SQLitePersistence(databasePath);
            await persistence.InitializeAsync();
            var tasks = new TaskManager(persistence);

            databasePath.Should().NotContain(":memory:");
            File.Exists(databasePath).Should().BeTrue();
            new FileInfo(databasePath).Length.Should().BeGreaterThan(0);

            var target = new DateTime(2026, 4, 2, 15, 30, 0, DateTimeKind.Utc);
            var keep = await tasks.CreateTaskAsync("Keep the lab notes", "Do not delete", Priority.Low, null);
            var remove = await tasks.CreateTaskAsync("Remove the draft", "Delete me", Priority.Critical, target);

            await tasks.UpdateTaskAsync(new TaskItem
            {
                Id = remove.Id,
                Name = "Remove the revised draft",
                Description = "Delete me after the rename",
                Priority = Priority.High,
                TargetCompletionTime = target
            });
            await tasks.RecordProgressAsync(keep.Id, TaskProgressStatus.Completed, "notes filed");
            await tasks.RecordProgressAsync(remove.Id, TaskProgressStatus.InProgress, "still drafting");

            var updated = await tasks.GetTaskAsync(remove.Id);
            updated.Should().NotBeNull();
            updated!.Name.Should().Be("Remove the revised draft");
            updated.Description.Should().Be("Delete me after the rename");
            updated.Priority.Should().Be(Priority.High);
            updated.CurrentStatus.Should().Be(TaskProgressStatus.InProgress);
            // SQLite stores datetime as strings without timezone info; compare the UTC ticks
            updated.TargetCompletionTime.Should().NotBeNull();
            updated.TargetCompletionTime!.Value.ToUniversalTime().Ticks.Should().Be(target.ToUniversalTime().Ticks);

            var history = (await tasks.GetProgressHistoryAsync(remove.Id)).ToList();
            history.Should().ContainSingle();
            history[0].TaskId.Should().Be(remove.Id);
            history[0].Status.Should().Be(TaskProgressStatus.InProgress);
            history[0].Notes.Should().Be("still drafting");
            // SQLite stores datetime as strings without timezone info; compare after converting to UTC
            history[0].RecordedAt.ToUniversalTime().Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));

            persistence.Dispose();
            persistence = new SQLitePersistence(databasePath);
            await persistence.InitializeAsync();
            tasks = new TaskManager(persistence);

            var reloaded = await tasks.GetTaskAsync(remove.Id);
            reloaded.Should().NotBeNull();
            reloaded!.Name.Should().Be("Remove the revised draft");
            reloaded.CurrentStatus.Should().Be(TaskProgressStatus.InProgress);

            var reloadedHistory = (await tasks.GetProgressHistoryAsync(remove.Id)).ToList();
            reloadedHistory.Should().ContainSingle(record => record.Notes == "still drafting");

            await tasks.DeleteTaskAsync(remove.Id);

            (await tasks.GetTaskAsync(remove.Id)).Should().BeNull();
            var removedProgress = await persistence.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM progress_records WHERE task_id = @Id",
                new { Id = remove.Id });
            var keptProgress = await persistence.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM progress_records WHERE task_id = @Id",
                new { Id = keep.Id });
            var keptTask = await persistence.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM tasks WHERE id = @Id",
                new { Id = keep.Id });

            removedProgress.Should().Be(0, "a committed task delete removes that task's progress rows");
            keptProgress.Should().Be(1);
            keptTask.Should().Be(1);

            persistence.Dispose();
            persistence = new SQLitePersistence(databasePath);
            await persistence.InitializeAsync();

            var progressAfterReopen = await persistence.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM progress_records WHERE task_id = @Id",
                new { Id = remove.Id });
            var keptAfterReopen = await persistence.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM tasks WHERE name = @Name",
                new { Name = "Keep the lab notes" });
            progressAfterReopen.Should().Be(0);
            keptAfterReopen.Should().Be(1);
        }
        finally
        {
            persistence?.Dispose();
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
            catch
            {
                // Ignore cleanup errors from a still-locked SQLite file.
            }
        }
    }

    private sealed class IntegrationScope : IDisposable
    {
        public string DirectoryPath { get; }
        public string DatabasePath { get; }
        public SQLitePersistence Persistence { get; }
        public TaskManager Tasks { get; }
        public TimingEngine Timing { get; }
        public ConfigurationManager Configuration { get; }
        public RecordingOverlay Overlay { get; }
        public StartupManager Startup { get; }

        public IntegrationScope(int intervalSeconds)
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), "FocusGuardIntegration", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
            DatabasePath = Path.Combine(DirectoryPath, "focusguard.db");
            Persistence = new SQLitePersistence(DatabasePath);
            Tasks = new TaskManager(Persistence);
            Timing = new TimingEngine(intervalSeconds);
            Configuration = new ConfigurationManager(Persistence, Timing);
            Overlay = new RecordingOverlay();
            Startup = new StartupManager(
                Persistence,
                Tasks,
                Timing,
                Overlay,
                new NoOpStartupRegistry(),
                Configuration);
        }

        public void Dispose()
        {
            Timing.Dispose();
            Persistence.Dispose();
            try
            {
                if (Directory.Exists(DirectoryPath))
                {
                    Directory.Delete(DirectoryPath, true);
                }
            }
            catch
            {
                // Ignore cleanup errors from a still-locked SQLite file.
            }
        }
    }

    /// <summary>
    /// Records overlay shows without creating a WinForms window.
    /// </summary>
    private sealed class RecordingOverlay : IOverlayManager
    {
        private readonly TaskCompletionSource<IReadOnlyList<TaskItem>> _shown =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<TaskItem>> Shown => _shown.Task;

        public bool IsVisible { get; private set; }

        public event EventHandler<ProgressReportEventArgs>? ProgressReportCompleted
        {
            add { }
            remove { }
        }

        public Task ShowAsync(IEnumerable<TaskItem> tasks)
        {
            IsVisible = true;
            _shown.TrySetResult(tasks.ToList());
            return Task.CompletedTask;
        }

        public void Hide()
        {
            IsVisible = false;
        }
    }

    private sealed class NoOpStartupRegistry : IStartupRegistry
    {
        public object? GetValue(string name) => null;

        public void SetValue(string name, string value)
        {
        }

        public void DeleteValue(string name)
        {
        }
    }
}
