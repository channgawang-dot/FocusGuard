namespace FocusGuard.Modules.Timing;

/// <summary>
/// Interface for the timing engine that triggers interruptions
/// </summary>
public interface ITimingEngine
{
    /// <summary>
    /// Gets or sets the interruption interval in seconds
    /// </summary>
    int IntervalSeconds { get; set; }

    /// <summary>
    /// Gets whether the timing engine is currently running
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Gets the current jitter in milliseconds
    /// </summary>
    double CurrentJitterMs { get; }

    /// <summary>
    /// Gets the time until the next interruption
    /// </summary>
    TimeSpan TimeUntilNextInterruption { get; }

    /// <summary>
    /// Starts the timing engine
    /// </summary>
    void Start();

    /// <summary>
    /// Stops the timing engine
    /// </summary>
    void Stop();

    /// <summary>
    /// Resets the timer to start a new interval
    /// </summary>
    void Reset();

    /// <summary>
    /// Event raised when an interruption should occur
    /// </summary>
    event EventHandler<InterruptionEventArgs>? InterruptionTriggered;
}

public class InterruptionEventArgs : EventArgs
{
    public DateTime TriggeredAt { get; set; }
    public double JitterMs { get; set; }
}
