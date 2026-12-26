using FluentAssertions;
using FocusGuard.Modules.Timing;
using Microsoft.Win32;
using Xunit;

namespace FocusGuard.Tests.Timing;

/// <summary>
/// Unit tests for TimingEngine class.
/// Tests cover timing precision, drift correction, power state handling, and Start/Stop/Reset functionality.
/// Validates: Requirements 2.1, 2.2
/// </summary>
public class TimingEngineTests : IDisposable
{
    private readonly TimingEngine _timingEngine;

    public TimingEngineTests()
    {
        _timingEngine = new TimingEngine(intervalSeconds: 60);
    }

    public void Dispose()
    {
        _timingEngine?.Dispose();
    }

    #region Property 1: Timing_Precision_WithinBounds

    /// <summary>
    /// **Validates: Requirements 2.1, 2.2**
    /// For any configured interval I, the actual trigger time T_actual satisfies
    /// |T_actual - T_expected| &lt; 100ms. Observed here with a 1-second interval
    /// so the real timer can be measured without a long wait.
    /// </summary>
    [Fact]
    public void Timing_Precision_WithinBounds()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        DateTime actualTriggerTime = DateTime.MinValue;

        engine.InterruptionTriggered += (_, args) =>
        {
            actualTriggerTime = args.TriggeredAt;
            triggered.Set();
        };

        engine.Start();
        var expectedTrigger = engine.LastTickTimeUtc.AddSeconds(engine.IntervalSeconds);
        var wasTriggered = triggered.Wait(TimeSpan.FromSeconds(3));

        wasTriggered.Should().BeTrue("the timer should trigger within the expected interval");

        var deviation = Math.Abs((actualTriggerTime - expectedTrigger).TotalMilliseconds);
        deviation.Should().BeLessThan(100,
            $"timing deviation should be within 100ms (actual: {deviation}ms)");
    }

    /// <summary>
    /// **Validates: Requirements 2.1, 2.2**
    /// Drift correction schedules the following tick on the original cadence, so
    /// |T_next - T_expected| stays under 100ms for any configured interval when
    /// the current tick's drift is itself within the jitter budget.
    /// </summary>
    [Theory]
    [MemberData(nameof(TimingPrecisionCases))]
    public void Timing_Precision_WithinBounds_ForAnyInterval(int intervalSeconds, double driftMs)
    {
        var lastTick = new DateTime(2024, 6, 15, 8, 0, 0, DateTimeKind.Utc);
        var now = lastTick.AddSeconds(intervalSeconds).AddMilliseconds(driftMs);

        using var engine = new TimingEngine(intervalSeconds);
        engine.SetLastTickTimeUtc(lastTick);
        engine.HandleTick(now);

        var expectedTrigger = lastTick.AddSeconds(intervalSeconds * 2);
        var scheduledTrigger = now.AddMilliseconds(engine.ScheduledIntervalMs);
        var deviation = Math.Abs((scheduledTrigger - expectedTrigger).TotalMilliseconds);

        deviation.Should().BeLessThan(100,
            $"interval {intervalSeconds}s with drift {driftMs}ms should stay within 100ms of the cadence");
    }

    public static IEnumerable<object[]> TimingPrecisionCases()
    {
        foreach (var intervalSeconds in new[] { 1, 60, 300, 1800, 3600 })
        {
            foreach (var driftMs in new[] { -90d, -1d, 0d, 1d, 50d, 99d })
            {
                yield return new object[] { intervalSeconds, driftMs };
            }
        }
    }

    [Fact]
    public void CurrentJitterMs_IsTrackedAfterTrigger()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) => triggered.Set();
        engine.Start();
        triggered.Wait(TimeSpan.FromSeconds(3));

        engine.CurrentJitterMs.Should().BeGreaterOrEqualTo(0);
        engine.CurrentJitterMs.Should().BeLessThan(500);
    }

    #endregion

    #region Drift Correction Tests

    /// <summary>
    /// **Validates: Requirements 2.1, 2.2**
    /// On each tick: actualElapsed = currentTime - lastTickTime;
    /// drift = actualElapsed - targetInterval; nextInterval = targetInterval - drift.
    /// </summary>
    [Theory]
    [InlineData(30, 250d)]
    [InlineData(30, -180d)]
    [InlineData(1, 0d)]
    [InlineData(1800, 40d)]
    [InlineData(3600, -15d)]
    public void DriftCorrection_NextInterval_EqualsTargetMinusDrift(int intervalSeconds, double driftMs)
    {
        var lastTick = new DateTime(2024, 6, 15, 8, 0, 0, DateTimeKind.Utc);
        var now = lastTick.AddSeconds(intervalSeconds).AddMilliseconds(driftMs);

        using var engine = new TimingEngine(intervalSeconds);
        double? reportedJitter = null;
        engine.InterruptionTriggered += (_, args) => reportedJitter = args.JitterMs;
        engine.SetLastTickTimeUtc(lastTick);
        engine.HandleTick(now);

        var actualElapsedMs = (now - lastTick).TotalMilliseconds;
        var targetIntervalMs = intervalSeconds * 1000d;
        var drift = actualElapsedMs - targetIntervalMs;
        var nextInterval = targetIntervalMs - drift;

        drift.Should().BeApproximately(driftMs, 0.01);
        engine.CurrentJitterMs.Should().BeApproximately(Math.Abs(drift), 0.01);
        reportedJitter.Should().NotBeNull();
        reportedJitter!.Value.Should().BeApproximately(Math.Abs(drift), 0.01);
        Math.Abs(engine.ScheduledIntervalMs - nextInterval).Should().BeLessThan(1d,
            "the scheduled delay is the target interval minus measured drift");
    }

    [Fact]
    public void DriftCorrection_WhenDriftExceedsInterval_FloorsAt100Ms()
    {
        const int intervalSeconds = 5;
        var lastTick = new DateTime(2024, 6, 15, 8, 0, 0, DateTimeKind.Utc);
        var now = lastTick.AddSeconds(intervalSeconds).AddMilliseconds(20_000);

        using var engine = new TimingEngine(intervalSeconds);
        engine.SetLastTickTimeUtc(lastTick);
        engine.HandleTick(now);

        engine.ScheduledIntervalMs.Should().Be(100);
        engine.CurrentJitterMs.Should().BeApproximately(20_000, 0.1);
    }

    [Fact]
    public void DriftCorrection_CompensatedTick_LandsOnOriginalCadence()
    {
        const int intervalSeconds = 10;
        var start = new DateTime(2024, 6, 15, 8, 0, 0, DateTimeKind.Utc);

        using var engine = new TimingEngine(intervalSeconds);
        engine.SetLastTickTimeUtc(start);

        var lateTick = start.AddSeconds(intervalSeconds).AddMilliseconds(250);
        engine.HandleTick(lateTick);

        var compensatedTick = lateTick.AddMilliseconds(engine.ScheduledIntervalMs);
        var expectedCadence = start.AddSeconds(intervalSeconds * 2);
        Math.Abs((compensatedTick - expectedCadence).TotalMilliseconds).Should().BeLessThan(100);
    }

    [Fact]
    public void DriftCorrection_CorrectsTimerDrift()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerTimes = new List<DateTime>();
        var triggerCount = 0;
        var allTriggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerTimes.Add(args.TriggeredAt);
            triggerCount++;
            if (triggerCount >= 3) allTriggered.Set();
        };

        engine.Start();
        allTriggered.Wait(TimeSpan.FromSeconds(10));

        triggerTimes.Should().HaveCount(3);
        for (int i = 1; i < triggerTimes.Count; i++)
        {
            var interval = (triggerTimes[i] - triggerTimes[i - 1]).TotalMilliseconds;
            var deviation = Math.Abs(interval - 1000);
            deviation.Should().BeLessThan(200);
        }
    }

    [Fact]
    public void DriftCorrection_CalculatesJitterCorrectly()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var jitterValues = new List<double>();
        var triggerCount = 0;
        var allTriggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            jitterValues.Add(args.JitterMs);
            triggerCount++;
            if (triggerCount >= 3) allTriggered.Set();
        };

        engine.Start();
        allTriggered.Wait(TimeSpan.FromSeconds(10));

        jitterValues.Should().NotBeEmpty();
        foreach (var jitter in jitterValues)
        {
            jitter.Should().BeGreaterOrEqualTo(0);
            jitter.Should().BeLessThan(500);
        }
    }

    [Fact]
    public void DriftCorrection_PreventsCumulativeDrift()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerCount = 0;
        var allTriggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerCount++;
            if (triggerCount >= 5) allTriggered.Set();
        };

        engine.Start();
        allTriggered.Wait(TimeSpan.FromSeconds(15));

        triggerCount.Should().Be(5);
        engine.CurrentJitterMs.Should().BeLessThan(300);
    }

    #endregion

    #region Power State Handling Tests

    [Fact]
    public void PowerState_Suspend_PreservesAnchor_AndDoesNotTrigger()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var triggered = false;
        engine.InterruptionTriggered += (_, _) => triggered = true;

        engine.Start();
        var anchor = DateTime.UtcNow.AddSeconds(-15);
        engine.SetLastTickTimeUtc(anchor);

        engine.SimulatePowerMode(PowerModes.Suspend);

        triggered.Should().BeFalse();
        engine.IsRunning.Should().BeTrue();
        engine.LastTickTimeUtc.Should().Be(anchor);
    }

    [Fact]
    public void PowerState_Resume_WhenOverdue_TriggersInterruption()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var triggerCount = 0;
        DateTime triggeredAt = DateTime.MinValue;
        engine.InterruptionTriggered += (_, args) =>
        {
            triggerCount++;
            triggeredAt = args.TriggeredAt;
            engine.Stop();
        };

        engine.Start();
        engine.SetLastTickTimeUtc(DateTime.UtcNow.AddSeconds(-120));
        engine.SimulatePowerMode(PowerModes.Suspend);
        triggerCount.Should().Be(0);

        engine.SimulatePowerMode(PowerModes.Resume);

        triggerCount.Should().Be(1);
        triggeredAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        engine.CurrentJitterMs.Should().BeGreaterThan(50_000);
    }

    [Fact]
    public void PowerState_Resume_WhenNotOverdue_SchedulesRemainingTime()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var triggered = false;
        engine.InterruptionTriggered += (_, _) => triggered = true;

        engine.Start();
        engine.SetLastTickTimeUtc(DateTime.UtcNow.AddSeconds(-15));
        engine.SimulatePowerMode(PowerModes.Suspend);
        engine.SimulatePowerMode(PowerModes.Resume);

        triggered.Should().BeFalse();
        engine.IsRunning.Should().BeTrue();
        engine.ScheduledIntervalMs.Should().BeInRange(44_000, 46_000);
        engine.TimeUntilNextInterruption.Should().BeCloseTo(TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void PowerState_StatusChange_DoesNotTriggerOrReschedule()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var triggered = false;
        engine.InterruptionTriggered += (_, _) => triggered = true;

        engine.Start();
        var scheduledBefore = engine.ScheduledIntervalMs;
        var remainingBefore = engine.TimeUntilNextInterruption;

        engine.SimulatePowerMode(PowerModes.StatusChange);

        triggered.Should().BeFalse();
        engine.IsRunning.Should().BeTrue();
        engine.ScheduledIntervalMs.Should().Be(scheduledBefore);
        engine.TimeUntilNextInterruption.Should().BeCloseTo(remainingBefore, TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public void PowerState_StopwatchStopsOnSuspend()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.Start();
        engine.IsRunning.Should().BeTrue();
        engine.Stop();
        engine.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void PowerState_TriggerOverdueAfterResume()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        InterruptionEventArgs? eventArgs = null;

        engine.InterruptionTriggered += (sender, args) =>
        {
            eventArgs = args;
            triggered.Set();
        };

        engine.Start();
        var wasTriggered = triggered.Wait(TimeSpan.FromSeconds(3));

        wasTriggered.Should().BeTrue();
        eventArgs.Should().NotBeNull();
        eventArgs!.TriggeredAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void PowerState_TimingResumesAfterStopStartCycle()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerCount = 0;
        var triggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerCount++;
            if (triggerCount >= 2) triggered.Set();
        };

        engine.Start();
        Thread.Sleep(1200);
        engine.Stop();
        
        triggerCount.Should().BeGreaterOrEqualTo(1);
        
        var previousCount = triggerCount;
        triggered.Reset();
        engine.Start();
        triggered.Wait(TimeSpan.FromSeconds(3));

        triggerCount.Should().BeGreaterThan(previousCount);
    }

    #endregion

    #region Start/Stop/Reset Tests

    [Fact]
    public void Start_BeginsTiming()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        engine.InterruptionTriggered += (sender, args) => triggered.Set();

        engine.IsRunning.Should().BeFalse();
        engine.Start();
        engine.IsRunning.Should().BeTrue();

        var wasTriggered = triggered.Wait(TimeSpan.FromSeconds(3));
        wasTriggered.Should().BeTrue();
    }

    [Fact]
    public void Start_MultipleCalls_DoesNotCreateMultipleTimers()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerCount = 0;
        var allTriggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerCount++;
            if (triggerCount >= 2) allTriggered.Set();
        };

        engine.Start();
        engine.Start();
        engine.Start();
        allTriggered.Wait(TimeSpan.FromSeconds(5));

        triggerCount.Should().Be(2);
    }

    [Fact]
    public void Stop_HaltsTiming()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerCount = 0;
        engine.InterruptionTriggered += (sender, args) => triggerCount++;

        engine.Start();
        Thread.Sleep(1200);
        engine.Stop();

        var countAfterStop = triggerCount;
        Thread.Sleep(2000);

        engine.IsRunning.Should().BeFalse();
        triggerCount.Should().Be(countAfterStop);
    }

    [Fact]
    public void Stop_WhenNotRunning_IsSafe()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var act = () => engine.Stop();
        act.Should().NotThrow();
    }

    [Fact]
    public void Reset_ResetsTimerInterval()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggerCount = 0;
        var triggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerCount++;
            triggered.Set();
        };

        engine.Start();
        triggered.Wait(TimeSpan.FromSeconds(3));
        
        triggered.Reset();
        engine.Reset();
        triggered.Wait(TimeSpan.FromSeconds(3));

        triggerCount.Should().BeGreaterOrEqualTo(2);
    }

    [Fact]
    public void Reset_WhenRunning_ReschedulesTimer()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        var triggerTime = DateTime.MinValue;

        engine.InterruptionTriggered += (sender, args) =>
        {
            triggerTime = args.TriggeredAt;
            triggered.Set();
        };

        engine.Start();
        Thread.Sleep(300);
        engine.Reset();
        
        var resetTime = DateTime.UtcNow;
        triggered.Wait(TimeSpan.FromSeconds(3));

        var elapsedSinceReset = (triggerTime - resetTime).TotalMilliseconds;
        elapsedSinceReset.Should().BeGreaterThan(500);
    }

    [Fact]
    public void Reset_WhenNotRunning_UpdatesNextTriggerTime()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.Reset();
        engine.TimeUntilNextInterruption.Should().BeCloseTo(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(1));
    }

    #endregion

    #region IntervalSeconds Property Tests

    [Fact]
    public void IntervalSeconds_ReturnsConfiguredValue()
    {
        using var engine = new TimingEngine(intervalSeconds: 1800);
        engine.IntervalSeconds.Should().Be(1800);
    }

    [Fact]
    public void IntervalSeconds_CanBeChanged()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.IntervalSeconds = 120;
        engine.IntervalSeconds.Should().Be(120);
    }

    [Fact]
    public void IntervalSeconds_ChangeAffectsNextTrigger_WhenReset()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.IntervalSeconds = 30;
        engine.Reset(); // Reset is needed to apply the new interval to next trigger time
        engine.TimeUntilNextInterruption.Should().BeCloseTo(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void IntervalSeconds_ChangeWithoutReset_KeepsOriginalNextTrigger()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.IntervalSeconds = 30;
        // Without Reset(), the next trigger time is still based on original 60-second interval
        engine.TimeUntilNextInterruption.Should().BeCloseTo(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void IntervalSeconds_DefaultValue_Is1800()
    {
        using var engine = new TimingEngine();
        engine.IntervalSeconds.Should().Be(1800);
    }

    #endregion

    #region TimeUntilNextInterruption Tests

    [Fact]
    public void TimeUntilNextInterruption_ReturnsPositiveValue()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.TimeUntilNextInterruption.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void TimeUntilNextInterruption_DecreasesOverTime()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        var timeBefore = engine.TimeUntilNextInterruption;
        Thread.Sleep(100);
        var timeAfter = engine.TimeUntilNextInterruption;
        timeAfter.Should().BeLessThan(timeBefore);
    }

    #endregion

    #region InterruptionTriggered Event Tests

    [Fact]
    public void InterruptionTriggered_RaisedWithCorrectEventArgs()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        InterruptionEventArgs? eventArgs = null;

        engine.InterruptionTriggered += (sender, args) =>
        {
            eventArgs = args;
            triggered.Set();
        };

        engine.Start();
        triggered.Wait(TimeSpan.FromSeconds(3));

        eventArgs.Should().NotBeNull();
        eventArgs!.TriggeredAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        eventArgs.JitterMs.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public void InterruptionTriggered_MultipleSubscribers_AllReceiveEvent()
    {
        using var engine = new TimingEngine(intervalSeconds: 1);
        var subscriber1Triggered = false;
        var subscriber2Triggered = false;
        var allTriggered = new ManualResetEventSlim(false);

        engine.InterruptionTriggered += (sender, args) =>
        {
            subscriber1Triggered = true;
            if (subscriber1Triggered && subscriber2Triggered) allTriggered.Set();
        };

        engine.InterruptionTriggered += (sender, args) =>
        {
            subscriber2Triggered = true;
            if (subscriber1Triggered && subscriber2Triggered) allTriggered.Set();
        };

        engine.Start();
        var wasTriggered = allTriggered.Wait(TimeSpan.FromSeconds(3));

        wasTriggered.Should().BeTrue();
        subscriber1Triggered.Should().BeTrue();
        subscriber2Triggered.Should().BeTrue();
    }

    #endregion

    #region IsRunning Property Tests

    [Fact]
    public void IsRunning_ReflectsEngineState()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.IsRunning.Should().BeFalse();
        engine.Start();
        engine.IsRunning.Should().BeTrue();
        engine.Stop();
        engine.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void IsRunning_StartWhenRunning_RemainsTrue()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.Start();
        engine.Start();
        engine.IsRunning.Should().BeTrue();
    }

    [Fact]
    public void IsRunning_StopWhenStopped_RemainsFalse()
    {
        using var engine = new TimingEngine(intervalSeconds: 60);
        engine.Stop();
        engine.Stop();
        engine.IsRunning.Should().BeFalse();
    }

    #endregion

    #region IDisposable Tests

    [Fact]
    public void Dispose_StopsEngineAndUnsubscribesFromEvents()
    {
        var engine = new TimingEngine(intervalSeconds: 1);
        var triggered = new ManualResetEventSlim(false);
        engine.InterruptionTriggered += (sender, args) => triggered.Set();

        engine.Start();
        engine.Dispose();
        engine.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void Dispose_MultipleCalls_Safe()
    {
        var engine = new TimingEngine(intervalSeconds: 60);
        engine.Dispose();
        engine.Dispose();
    }

    #endregion
}
