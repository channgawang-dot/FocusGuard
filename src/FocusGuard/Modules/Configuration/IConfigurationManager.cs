using FocusGuard.Models;

namespace FocusGuard.Modules.Configuration;

/// <summary>
/// Loads and persists application settings stored in the SQLite configuration table.
/// </summary>
public interface IConfigurationManager
{
    /// <summary>
    /// Gets the configuration currently held in memory.
    /// Defaults apply until <see cref="LoadAsync"/> reads stored values.
    /// </summary>
    AppConfiguration Current { get; }

    /// <summary>
    /// Gets the interruption interval in seconds.
    /// </summary>
    int IntervalSeconds { get; }

    /// <summary>
    /// Gets whether <see cref="LoadAsync"/> has read the configuration table.
    /// False when the read could not be performed; true after a read, including when no rows exist.
    /// </summary>
    bool IsLoaded { get; }

    /// <summary>
    /// Loads configuration rows from SQLite.
    /// Missing keys keep their defaults (IntervalSeconds 1800, SoundEnabled true, StartWithWindows true).
    /// </summary>
    Task<AppConfiguration> LoadAsync();

    /// <summary>
    /// Persists the supplied configuration and applies <see cref="AppConfiguration.IntervalSeconds"/> to the timing engine when one is attached.
    /// </summary>
    Task SaveAsync(AppConfiguration configuration);

    /// <summary>
    /// Persists a new interruption interval and applies it to the timing engine when one is attached.
    /// </summary>
    Task SetIntervalSecondsAsync(int intervalSeconds);
}
