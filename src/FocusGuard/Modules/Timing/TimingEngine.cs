using System.Diagnostics;
using Microsoft.Win32;
using Serilog;

namespace FocusGuard.Modules.Timing;

/// <summary>
/// Implementation of the timing engine with drift correction
/// </summary>
public class TimingEngine : ITimingEngine, IDisposable
{
    private readonly Stopwatch _stopwatch;
    private System.Threading.Timer? _timer;
    private DateTime _lastTickTime;
    private DateTime _nextTriggerTime;
    private double _currentJitterMs;
    private long _scheduledIntervalMs;
    private bool _disposed;

    public int IntervalSeconds { get; set; }
    public bool IsRunning { get; private set; }
    public double CurrentJitterMs => _currentJitterMs;
    public TimeSpan TimeUntilNextInterruption => _nextTriggerTime - DateTime.UtcNow;

    public event EventHandler<InterruptionEventArgs>? InterruptionTriggered;

    /// <summary>
    /// UTC timestamp of the last tick (or of <see cref="Start"/> / <see cref="Reset"/>).
    /// </summary>
    internal DateTime LastTickTimeUtc => _lastTickTime;

    /// <summary>
    /// Delay, in milliseconds, last scheduled for the next tick after drift correction
    /// or a power-resume adjustment.
    /// </summary>
    internal long ScheduledIntervalMs => _scheduledIntervalMs;

    public TimingEngine(int intervalSeconds = 1800)
    {
        IntervalSeconds = intervalSeconds;
        _stopwatch = new Stopwatch();
        _lastTickTime = DateTime.UtcNow;
        _nextTriggerTime = DateTime.UtcNow.AddSeconds(intervalSeconds);

        // Subscribe to power mode changes
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public void Start()
    {
        if (IsRunning) return;

        IsRunning = true;
        _lastTickTime = DateTime.UtcNow;
        _nextTriggerTime = _lastTickTime.AddSeconds(IntervalSeconds);

        // Use high-resolution timer with drift correction
        var intervalMs = IntervalSeconds * 1000;
        _scheduledIntervalMs = intervalMs;
        _timer = new System.Threading.Timer(OnTimerTick, null, intervalMs, Timeout.Infinite);

        _stopwatch.Restart();
        Log.Information("Timing engine started with interval {Interval}s", IntervalSeconds);
    }

    public void Stop()
    {
        if (!IsRunning) return;

        IsRunning = false;
        _timer?.Dispose();
        _timer = null;
        _stopwatch.Stop();

        Log.Information("Timing engine stopped");
    }

    public void Reset()
    {
        _lastTickTime = DateTime.UtcNow;
        _nextTriggerTime = _lastTickTime.AddSeconds(IntervalSeconds);

        if (IsRunning)
        {
            var intervalMs = IntervalSeconds * 1000;
            _scheduledIntervalMs = intervalMs;
            _timer?.Change(intervalMs, Timeout.Infinite);
        }

        Log.Debug("Timing engine reset");
    }

    private void OnTimerTick(object? state)
    {
        HandleTick(DateTime.UtcNow);
    }

    /// <summary>
    /// Applies one drift-corrected tick at <paramref name="now"/>.
    /// Test seam so ticks can be simulated without waiting on the clock.
    /// </summary>
    internal void HandleTick(DateTime now)
    {
        var expectedTime = _lastTickTime.AddSeconds(IntervalSeconds);
        var drift = (now - expectedTime).TotalMilliseconds;
        _currentJitterMs = Math.Abs(drift);

        // nextInterval = targetInterval - drift, floored at 100ms
        var correctedInterval = IntervalSeconds * 1000 - (long)drift;
        correctedInterval = Math.Max(correctedInterval, 100);
        _scheduledIntervalMs = correctedInterval;

        Log.Debug("Timer tick: jitter={Jitter}ms, corrected={Corrected}ms",
            _currentJitterMs, correctedInterval);

        // Update tracking variables
        _lastTickTime = now;
        _nextTriggerTime = now.AddSeconds(IntervalSeconds);

        // Raise the interruption event
        InterruptionTriggered?.Invoke(this, new InterruptionEventArgs
        {
            TriggeredAt = now,
            JitterMs = _currentJitterMs
        });

        // Schedule next tick with drift correction
        if (IsRunning)
        {
            _timer?.Change((int)correctedInterval, Timeout.Infinite);
        }
    }

    /// <summary>
    /// Moves the last-tick anchor so power-resume elapsed time can be simulated.
    /// </summary>
    internal void SetLastTickTimeUtc(DateTime lastTickTimeUtc)
    {
        _lastTickTime = lastTickTimeUtc;
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        HandlePowerMode(e.Mode);
    }

    /// <summary>
    /// Simulates <see cref="SystemEvents.PowerModeChanged"/>.
    /// </summary>
    internal void SimulatePowerMode(PowerModes mode)
    {
        HandlePowerMode(mode);
    }

    private void HandlePowerMode(PowerModes mode)
    {
        switch (mode)
        {
            case PowerModes.Suspend:
                Log.Information("System suspending, pausing timing");
                _stopwatch.Stop();
                break;

            case PowerModes.Resume:
                Log.Information("System resuming, checking for overdue interruptions");
                _stopwatch.Start();

                // Check if we missed any interruptions during sleep
                var elapsedSinceLastTick = DateTime.UtcNow - _lastTickTime;
                if (elapsedSinceLastTick.TotalSeconds >= IntervalSeconds)
                {
                    Log.Information("Triggering overdue interruption after resume");
                    HandleTick(DateTime.UtcNow);
                }
                else
                {
                    // Adjust the next trigger time
                    var remainingMs = (int)(IntervalSeconds * 1000 - elapsedSinceLastTick.TotalMilliseconds);
                    var delayMs = Math.Max(remainingMs, 100);
                    _scheduledIntervalMs = delayMs;
                    _timer?.Change(delayMs, Timeout.Infinite);
                    _nextTriggerTime = DateTime.UtcNow.AddMilliseconds(remainingMs);
                }
                break;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _disposed = true;
        }
    }
}
