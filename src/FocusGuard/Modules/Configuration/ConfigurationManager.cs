using System.Globalization;
using FocusGuard.Models;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Timing;
using Serilog;

namespace FocusGuard.Modules.Configuration;

/// <summary>
/// SQLite-backed application settings. IntervalSeconds is the timing engine interruption interval.
/// </summary>
public class ConfigurationManager : IConfigurationManager
{
    public const string IntervalSecondsKey = "IntervalSeconds";
    public const string SoundEnabledKey = "SoundEnabled";
    public const string StartWithWindowsKey = "StartWithWindows";

    private const string SelectSql =
        @"SELECT ""key"" AS Key, ""value"" AS Value FROM configuration";

    private const string UpsertSql =
        @"INSERT OR REPLACE INTO configuration (""key"", ""value"", updated_at)
          VALUES (@Key, @Value, @UpdatedAt)";

    private readonly IDataPersistence _persistence;
    private readonly ITimingEngine? _timingEngine;
    private readonly AppConfiguration _configuration;

    public ConfigurationManager(
        IDataPersistence persistence,
        ITimingEngine? timingEngine = null,
        AppConfiguration? configuration = null)
    {
        _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
        _timingEngine = timingEngine;

        if (configuration is null)
        {
            _configuration = new AppConfiguration();
            // Keep an explicitly constructed engine interval when the database cannot be read.
            if (timingEngine is not null)
            {
                _configuration.IntervalSeconds = timingEngine.IntervalSeconds;
            }
        }
        else
        {
            _configuration = configuration;
        }
    }

    public AppConfiguration Current => _configuration;

    public int IntervalSeconds => _configuration.IntervalSeconds;

    public bool IsLoaded { get; private set; }

    public async Task<AppConfiguration> LoadAsync()
    {
        var query = _persistence.QueryAsync<ConfigurationEntry>(SelectSql);
        if (query is null)
        {
            Log.Debug("Configuration query was not available; keeping the current interval");
            return _configuration;
        }

        var rows = await query;
        ApplyDefaults(_configuration);
        if (rows is not null)
        {
            foreach (var row in rows)
            {
                ApplyRow(_configuration, row);
            }
        }

        IsLoaded = true;
        ApplyIntervalToTimingEngine();
        Log.Information("Loaded configuration. IntervalSeconds={IntervalSeconds}", _configuration.IntervalSeconds);
        return _configuration;
    }

    public async Task SaveAsync(AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.IntervalSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuration),
                configuration.IntervalSeconds,
                "IntervalSeconds must be a positive number of seconds.");
        }

        var updatedAt = DateTime.UtcNow;
        await UpsertAsync(IntervalSecondsKey, configuration.IntervalSeconds.ToString(CultureInfo.InvariantCulture), updatedAt);
        await UpsertAsync(SoundEnabledKey, configuration.SoundEnabled ? "true" : "false", updatedAt);
        await UpsertAsync(StartWithWindowsKey, configuration.StartWithWindows ? "true" : "false", updatedAt);

        if (!ReferenceEquals(_configuration, configuration))
        {
            _configuration.IntervalSeconds = configuration.IntervalSeconds;
            _configuration.SoundEnabled = configuration.SoundEnabled;
            _configuration.StartWithWindows = configuration.StartWithWindows;
        }

        ApplyIntervalToTimingEngine();
        Log.Information("Persisted configuration. IntervalSeconds={IntervalSeconds}", _configuration.IntervalSeconds);
    }

    public async Task SetIntervalSecondsAsync(int intervalSeconds)
    {
        if (intervalSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(intervalSeconds),
                intervalSeconds,
                "IntervalSeconds must be a positive number of seconds.");
        }

        await UpsertAsync(IntervalSecondsKey, intervalSeconds.ToString(CultureInfo.InvariantCulture), DateTime.UtcNow);
        _configuration.IntervalSeconds = intervalSeconds;
        ApplyIntervalToTimingEngine();
        Log.Information("Persisted IntervalSeconds={IntervalSeconds}", intervalSeconds);
    }

    private async Task UpsertAsync(string key, string value, DateTime updatedAt)
    {
        await _persistence.ExecuteAsync(UpsertSql, new { Key = key, Value = value, UpdatedAt = updatedAt });
    }

    private void ApplyIntervalToTimingEngine()
    {
        if (_timingEngine is null)
        {
            return;
        }

        _timingEngine.IntervalSeconds = _configuration.IntervalSeconds;
        if (_timingEngine.IsRunning)
        {
            _timingEngine.Reset();
        }
    }

    private static void ApplyDefaults(AppConfiguration configuration)
    {
        configuration.IntervalSeconds = AppConfiguration.DefaultIntervalSeconds;
        configuration.SoundEnabled = true;
        configuration.StartWithWindows = true;
    }

    private static void ApplyRow(AppConfiguration configuration, ConfigurationEntry row)
    {
        if (string.IsNullOrWhiteSpace(row.Key) || row.Value is null)
        {
            return;
        }

        var key = row.Key.Trim();
        var value = row.Value.Trim();

        if (key.Equals(IntervalSecondsKey, StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
            {
                configuration.IntervalSeconds = seconds;
            }

            return;
        }

        if (key.Equals(SoundEnabledKey, StringComparison.OrdinalIgnoreCase)
            && bool.TryParse(value, out var soundEnabled))
        {
            configuration.SoundEnabled = soundEnabled;
            return;
        }

        if (key.Equals(StartWithWindowsKey, StringComparison.OrdinalIgnoreCase)
            && bool.TryParse(value, out var startWithWindows))
        {
            configuration.StartWithWindows = startWithWindows;
        }
    }

    /// <summary>
    /// Row shape for the configuration table. Public so Dapper can map it.
    /// </summary>
    public sealed class ConfigurationEntry
    {
        public string Key { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }
}
