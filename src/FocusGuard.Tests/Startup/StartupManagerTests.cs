using System.Diagnostics;
using FluentAssertions;
using FocusGuard.Models;
using FocusGuard.Modules.Overlay;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Startup;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;
using Moq;

namespace FocusGuard.Tests.Startup;

/// <summary>
/// Unit tests for Startup Manager.
/// Registry tests use a fake Run key and never open HKCU\...\Run.
/// **Validates: Requirements 1.1, 1.2, 1.3**
/// </summary>
public class StartupManagerTests
{
    private readonly Mock<IDataPersistence> _persistence = new();
    private readonly Mock<ITaskManager> _taskManager = new();
    private readonly Mock<ITimingEngine> _timingEngine = new();
    private readonly Mock<IOverlayManager> _overlayManager = new();
    private readonly FakeStartupRegistry _registry = new();

    public StartupManagerTests()
    {
        _persistence.Setup(p => p.InitializeAsync()).Returns(Task.CompletedTask);
        _taskManager.Setup(t => t.GetTasksAsync()).ReturnsAsync(new List<TaskItem>());
        _overlayManager
            .Setup(o => o.ShowAsync(It.IsAny<IEnumerable<TaskItem>>()))
            .Returns(Task.CompletedTask);
    }

    private StartupManager CreateManager() =>
        new(_persistence.Object, _taskManager.Object, _timingEngine.Object, _overlayManager.Object, _registry);

    #region Registry registration

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// Registration writes the FocusGuard Run value and then reports the app as registered.
    /// </summary>
    [Fact]
    public async Task RegisterStartupAsync_WritesRunValue_AndReportsRegistered()
    {
        var manager = CreateManager();
        var exePath = Process.GetCurrentProcess().MainModule?.FileName;

        manager.IsRegisteredForStartup.Should().BeFalse();

        var registered = await manager.RegisterStartupAsync();

        registered.Should().BeTrue();
        _registry.StoredValue("FocusGuard").Should().Be($"\"{exePath}\"");
        manager.IsRegisteredForStartup.Should().BeTrue();
        WindowsStartupRegistry.RunKeyPath.Should().Be(@"Software\Microsoft\Windows\CurrentVersion\Run");
    }

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// An existing Run value is reported without writing to the registry again.
    /// </summary>
    [Fact]
    public void IsRegisteredForStartup_True_WhenRunValueAlreadyPresent()
    {
        _registry.Seed("FocusGuard", "\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
        var manager = CreateManager();

        manager.IsRegisteredForStartup.Should().BeTrue();
        _registry.Operations.Should().Equal("get:FocusGuard");
    }

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// Unregister removes the Run value. A missing value is still success.
    /// </summary>
    [Fact]
    public async Task UnregisterStartupAsync_RemovesRunValue()
    {
        _registry.Seed("FocusGuard", "\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
        var manager = CreateManager();

        var removed = await manager.UnregisterStartupAsync();

        removed.Should().BeTrue();
        _registry.StoredValue("FocusGuard").Should().BeNull();
        manager.IsRegisteredForStartup.Should().BeFalse();

        var removedAgain = await manager.UnregisterStartupAsync();
        removedAgain.Should().BeTrue();
    }

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// Registry access denied is logged inside StartupManager and returned as failure.
    /// The call must not throw, so the process keeps running, and an existing value is left in place.
    /// </summary>
    [Fact]
    public async Task RegisterStartupAsync_WhenRegistryAccessDenied_ReturnsFalseAndDoesNotThrow()
    {
        _registry.Seed("FocusGuard", "\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
        _registry.DenyAccess = true;
        var manager = CreateManager();

        var registered = await manager.RegisterStartupAsync();

        registered.Should().BeFalse();
        _registry.StoredValue("FocusGuard").Should().Be("\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
    }

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// Access denied while removing the Run value does not throw and does not delete the value.
    /// </summary>
    [Fact]
    public async Task UnregisterStartupAsync_WhenRegistryAccessDenied_ReturnsFalseAndDoesNotThrow()
    {
        _registry.Seed("FocusGuard", "\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
        _registry.DenyAccess = true;
        var manager = CreateManager();

        var removed = await manager.UnregisterStartupAsync();

        removed.Should().BeFalse();
        _registry.StoredValue("FocusGuard").Should().Be("\"C:\\Program Files\\FocusGuard\\FocusGuard.exe\"");
    }

    /// <summary>
    /// **Validates: Requirements 1.1**
    /// A denied registry read is treated as not registered instead of crashing startup.
    /// </summary>
    [Fact]
    public void IsRegisteredForStartup_WhenRegistryAccessDenied_ReturnsFalseAndDoesNotThrow()
    {
        _registry.DenyAccess = true;
        var manager = CreateManager();

        var act = () => manager.IsRegisteredForStartup;

        act.Should().NotThrow().Which.Should().BeFalse();
    }

    #endregion

    #region Initialization sequence

    /// <summary>
    /// **Validates: Requirements 1.2, 1.3**
    /// Startup initializes persistence, loads the task roster, then starts the timing engine.
    /// The overlay is prepared (interruption handler wired) but not shown, and no user prompt is required.
    /// Completing this sequence is the login start path; the unit test does not wait on a Windows logon.
    /// </summary>
    [Fact]
    public async Task InitializeAsync_RunsPersistenceThenTasksThenTiming_WithoutShowingOverlay()
    {
        var order = new List<string>();
        var tasks = new List<TaskItem>
        {
            new() { Id = 7, Name = "Finish the lab report" }
        };

        _persistence.Setup(p => p.InitializeAsync()).Returns(() =>
        {
            order.Add("persistence");
            return Task.CompletedTask;
        });
        _taskManager.Setup(t => t.GetTasksAsync()).Returns(() =>
        {
            order.Add("tasks");
            return Task.FromResult<IEnumerable<TaskItem>>(tasks);
        });
        _timingEngine.Setup(t => t.Start()).Callback(() => order.Add("timing"));

        var shown = new TaskCompletionSource<IReadOnlyList<TaskItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _overlayManager
            .Setup(o => o.ShowAsync(It.IsAny<IEnumerable<TaskItem>>()))
            .Callback<IEnumerable<TaskItem>>(items => shown.TrySetResult(items.ToList()))
            .Returns(Task.CompletedTask);

        var manager = CreateManager();
        InitializationEventArgs? completed = null;
        manager.InitializationComplete += (_, args) => completed = args;

        await manager.InitializeAsync();

        order.Should().Equal("persistence", "tasks", "timing");
        _timingEngine.Verify(t => t.Start(), Times.Once);
        _overlayManager.Verify(o => o.ShowAsync(It.IsAny<IEnumerable<TaskItem>>()), Times.Never);
        _overlayManager.Verify(o => o.Hide(), Times.Never);
        completed.Should().NotBeNull();
        completed!.CompletedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));

        _timingEngine.Raise(
            engine => engine.InterruptionTriggered += null,
            new InterruptionEventArgs { TriggeredAt = DateTime.UtcNow });

        var shownTasks = await shown.Task.WaitAsync(TimeSpan.FromSeconds(2));
        shownTasks.Should().ContainSingle(task => task.Id == 7 && task.Name == "Finish the lab report");
    }

    /// <summary>
    /// **Validates: Requirements 1.3**
    /// A failure while initializing persistence is reported and does not start the timer or show the overlay.
    /// </summary>
    [Fact]
    public async Task InitializeAsync_WhenPersistenceFails_ReportsErrorAndDoesNotStartTiming()
    {
        var dbError = new InvalidOperationException("database unavailable");
        _persistence.Setup(p => p.InitializeAsync()).ThrowsAsync(dbError);

        var manager = CreateManager();
        InitializationErrorEventArgs? reported = null;
        var completed = false;
        manager.InitializationError += (_, args) => reported = args;
        manager.InitializationComplete += (_, _) => completed = true;

        var act = async () => await manager.InitializeAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("database unavailable");
        reported.Should().NotBeNull();
        reported!.Exception.Should().BeSameAs(dbError);
        reported.Message.Should().NotBeNullOrWhiteSpace();
        completed.Should().BeFalse();
        _taskManager.Verify(t => t.GetTasksAsync(), Times.Never);
        _timingEngine.Verify(t => t.Start(), Times.Never);
        _overlayManager.Verify(o => o.ShowAsync(It.IsAny<IEnumerable<TaskItem>>()), Times.Never);
    }

    #endregion

    /// <summary>
    /// In-memory stand-in for HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
    /// </summary>
    private sealed class FakeStartupRegistry : IStartupRegistry
    {
        private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);

        public bool DenyAccess { get; set; }

        public List<string> Operations { get; } = new();

        public void Seed(string name, object value) => _values[name] = value;

        public object? StoredValue(string name) =>
            _values.TryGetValue(name, out var value) ? value : null;

        public object? GetValue(string name)
        {
            Operations.Add($"get:{name}");
            ThrowIfDenied();
            return StoredValue(name);
        }

        public void SetValue(string name, string value)
        {
            Operations.Add($"set:{name}");
            ThrowIfDenied();
            _values[name] = value;
        }

        public void DeleteValue(string name)
        {
            Operations.Add($"delete:{name}");
            ThrowIfDenied();
            _values.Remove(name);
        }

        private void ThrowIfDenied()
        {
            if (DenyAccess)
            {
                throw new UnauthorizedAccessException("Access to the registry key is denied.");
            }
        }
    }
}
