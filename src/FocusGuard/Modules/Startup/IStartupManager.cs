namespace FocusGuard.Modules.Startup;

/// <summary>
/// Interface for Windows startup management
/// </summary>
public interface IStartupManager
{
    /// <summary>
    /// Gets whether the application is registered for Windows startup
    /// </summary>
    bool IsRegisteredForStartup { get; }

    /// <summary>
    /// Registers the application to start on Windows login
    /// </summary>
    Task<bool> RegisterStartupAsync();

    /// <summary>
    /// Removes the application from Windows startup
    /// </summary>
    Task<bool> UnregisterStartupAsync();

    /// <summary>
    /// Initializes all application components
    /// </summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Event raised when initialization is complete
    /// </summary>
    event EventHandler<InitializationEventArgs>? InitializationComplete;

    /// <summary>
    /// Event raised when an error occurs during initialization
    /// </summary>
    event EventHandler<InitializationErrorEventArgs>? InitializationError;
}

public class InitializationEventArgs : EventArgs
{
    public DateTime CompletedAt { get; set; }
}

public class InitializationErrorEventArgs : EventArgs
{
    public string Message { get; set; } = string.Empty;
    public Exception? Exception { get; set; }
}
