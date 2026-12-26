using FluentAssertions;
using FocusGuard.Models;
using FocusGuard.Modules.Configuration;
using FocusGuard.Modules.Overlay;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Startup;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;
using Moq;

namespace FocusGuard.Tests.Configuration;

/// <summary>
/// Unit tests for SQLite configuration load, defaults, and IntervalSeconds persistence.
/// **Validates: Requirements 2.2**
/// </summary>
public class ConfigurationManagerTests : IDisposable
{
    private readonly string _testDbDirectory;
    private readonly List<IDisposable> _disposables = new();

    public ConfigurationManagerTests()
    {
        _testDbDirectory = Path.Combine(Path.GetTempPath(), "FocusGuardTests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_testDbDirectory);
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // Ignore cleanup errors from temp SQLite files and timing engines.
            }
        }

        if (Directory.Exists(_testDbDirectory))
        {
            try
            {
                Directory.Delete(_testDbDirectory, true);
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }
    }

    /// <summary>
    /// **Validates: Requirements 2.2**
    /// A stored IntervalSeconds row is loaded and applied to the timing engine.
    /// Other settings stay at their defaults when those rows are absent.
    /// </summary>
    [Fact]
    public async Task LoadAsync_WhenIntervalSecondsRowExists_ReturnsStoredValueAndAppliesIt()
    {
        var persistence = await CreateInitializedPersistenceAsync();
        await persistence.ExecuteAsync(
            @"INSERT INTO configuration (""key"", ""value"", updated_at) VALUES (@Key, @Value, @UpdatedAt)",
            new
            {
                Key = ConfigurationManager.IntervalSecondsKey,
                Value = "900",
                UpdatedAt = DateTime.UtcNow
            });

        var engine = CreateEngine(AppConfiguration.DefaultIntervalSeconds);
        var manager = new ConfigurationManager(persistence, engine);

        var loaded = await manager.LoadAsync();

        manager.IsLoaded.Should().BeTrue();
        loaded.IntervalSeconds.Should().Be(900);
        manager.IntervalSeconds.Should().Be(900);
        manager.Current.SoundEnabled.Should().BeTrue();
        manager.Current.StartWithWindows.Should().BeTrue();
        engine.IntervalSeconds.Should().Be(900);
    }

    /// <summary>
    /// **Validates: Requirements 2.2**
    /// With no configuration rows, the interruption interval defaults to 30 minutes.
    /// </summary>
    [Fact]
    public async Task LoadAsync_WhenNoRowsExist_UsesDefaults()
    {
        var persistence = await CreateInitializedPersistenceAsync();
        var engine = CreateEngine(999);
        var manager = new ConfigurationManager(persistence, engine);

        var loaded = await manager.LoadAsync();

        manager.IsLoaded.Should().BeTrue();
        loaded.IntervalSeconds.Should().Be(AppConfiguration.DefaultIntervalSeconds);
        loaded.SoundEnabled.Should().BeTrue();
        loaded.StartWithWindows.Should().BeTrue();
        engine.IntervalSeconds.Should().Be(1800);
        engine.IsRunning.Should().BeFalse();
    }

    /// <summary>
    /// **Validates: Requirements 2.2**
    /// Updating IntervalSeconds writes the SQLite row and a later load returns that value.
    /// </summary>
    [Fact]
    public async Task SetIntervalSecondsAsync_PersistsAndReloadsIntervalSeconds()
    {
        var databasePath = Path.Combine(_testDbDirectory, "persist.db");
        var persistence = CreatePersistence(databasePath);
        await persistence.InitializeAsync();
        await persistence.ExecuteAsync(
            @"INSERT INTO configuration (""key"", ""value"", updated_at) VALUES (@Key, @Value, @UpdatedAt)",
            new
            {
                Key = ConfigurationManager.SoundEnabledKey,
                Value = "false",
                UpdatedAt = DateTime.UtcNow
            });

        var engine = CreateEngine(AppConfiguration.DefaultIntervalSeconds);
        var manager = new ConfigurationManager(persistence, engine);

        await manager.SetIntervalSecondsAsync(600);

        manager.IntervalSeconds.Should().Be(600);
        engine.IntervalSeconds.Should().Be(600);

        persistence.Dispose();

        var reloadedPersistence = CreatePersistence(databasePath);
        var reloaded = await new ConfigurationManager(reloadedPersistence).LoadAsync();

        reloaded.IntervalSeconds.Should().Be(600);
        reloaded.SoundEnabled.Should().BeFalse();
        reloaded.StartWithWindows.Should().BeTrue();
    }

    /// <summary>
    /// **Validates: Requirements 2.2**
    /// Startup reads the stored interval and applies it before the timing engine starts.
    /// </summary>
    [Fact]
    public async Task InitializeAsync_LoadsStoredIntervalSecondsBeforeStartingTimer()
    {
        var persistence = await CreateInitializedPersistenceAsync();
        await persistence.ExecuteAsync(
            @"INSERT INTO configuration (""key"", ""value"", updated_at) VALUES (@Key, @Value, @UpdatedAt)",
            new
            {
                Key = ConfigurationManager.IntervalSecondsKey,
                Value = "420",
                UpdatedAt = DateTime.UtcNow
            });

        var engine = CreateEngine(AppConfiguration.DefaultIntervalSeconds);
        var tasks = new Mock<ITaskManager>();
        tasks.Setup(t => t.GetTasksAsync()).ReturnsAsync(Array.Empty<TaskItem>());
        var overlay = new Mock<IOverlayManager>();
        var configuration = new ConfigurationManager(persistence);

        var startup = new StartupManager(
            persistence,
            tasks.Object,
            engine,
            overlay.Object,
            configuration);

        await startup.InitializeAsync();

        configuration.IsLoaded.Should().BeTrue();
        configuration.IntervalSeconds.Should().Be(420);
        engine.IntervalSeconds.Should().Be(420);
        engine.IsRunning.Should().BeTrue();
        overlay.Verify(o => o.ShowAsync(It.IsAny<IEnumerable<TaskItem>>()), Times.Never);
    }

    private async Task<SQLitePersistence> CreateInitializedPersistenceAsync()
    {
        var path = Path.Combine(_testDbDirectory, Guid.NewGuid().ToString("N") + ".db");
        var persistence = CreatePersistence(path);
        await persistence.InitializeAsync();
        return persistence;
    }

    private SQLitePersistence CreatePersistence(string path)
    {
        var persistence = new SQLitePersistence(path);
        _disposables.Add(persistence);
        return persistence;
    }

    private TimingEngine CreateEngine(int intervalSeconds)
    {
        var engine = new TimingEngine(intervalSeconds);
        _disposables.Add(engine);
        return engine;
    }
}
