namespace FocusGuard.Models;

/// <summary>
/// Application configuration settings
/// </summary>
public class AppConfiguration
{
    /// <summary>
    /// Default interruption interval: 30 minutes.
    /// </summary>
    public const int DefaultIntervalSeconds = 1800;

    /// <summary>
    /// Interruption interval in seconds (default: 30 minutes)
    /// </summary>
    public int IntervalSeconds { get; set; } = DefaultIntervalSeconds;

    /// <summary>
    /// Whether to play sound when interruption occurs
    /// </summary>
    public bool SoundEnabled { get; set; } = true;

    /// <summary>
    /// Whether to start automatically with Windows
    /// </summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>
    /// Path to the SQLite database file
    /// </summary>
    public string DatabasePath { get; set; } = 
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), 
                     "FocusGuard", "focusguard.db");
}
