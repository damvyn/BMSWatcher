namespace BMSWatcher.Core;

public enum PowerState { Idle, Discharging, Charging }

/// <param name="Time">Time until the reserve (discharging) or until full (charging). Null when idle.</param>
public sealed record TimeEstimate(PowerState State, TimeSpan? Time);

/// <summary>Estimates time remaining from the average current over the last few minutes.</summary>
public sealed class TimeEstimator
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>Below this the BMS is effectively reporting zero; it resolves steps of about 0.1 A.</summary>
    private const double IdleAmps = 0.1;

    /// <summary>A reading never speaks for more than this, so a gap (sleep, lost link) does not dominate.</summary>
    private static readonly TimeSpan MaxWeight = TimeSpan.FromSeconds(90);

    private readonly List<BatteryReading> _readings = [];

    public void Add(BatteryReading reading)
    {
        var state = StateOf(reading.Current);
        var opposite = state switch
        {
            PowerState.Charging => PowerState.Discharging,
            PowerState.Discharging => PowerState.Charging,
            _ => (PowerState?)null,
        };
        if (opposite is not null && _readings.Any(r => StateOf(r.Current) == opposite))
            _readings.Clear();

        _readings.Add(reading);
        _readings.RemoveAll(r => reading.Time - r.Time > Window || r.Time > reading.Time);
    }

    public void Reset() => _readings.Clear();

    public TimeEstimate? Estimate(int reservePercent)
    {
        if (_readings.Count == 0)
            return null;

        var latest = _readings[^1];
        var state = StateOf(latest.Current);
        if (state == PowerState.Idle)
            return new TimeEstimate(state, null);

        var ah = state == PowerState.Charging
            ? latest.CapacityAh - latest.RemainingAh
            : latest.RemainingAh - latest.CapacityAh * reservePercent / 100.0;
        return new TimeEstimate(state, TimeSpan.FromHours(Math.Max(0, ah) / Math.Abs(AverageCurrent())));
    }

    /// <summary>
    /// Weighted by time, because readings arrive every 2 s or every 60 s depending on window visibility.
    /// Each reading stands for the interval leading up to it.
    /// </summary>
    private double AverageCurrent()
    {
        double weighted = 0, total = 0;
        for (var i = 1; i < _readings.Count; i++)
        {
            var gap = _readings[i].Time - _readings[i - 1].Time;
            var weight = (gap < MaxWeight ? gap : MaxWeight).TotalSeconds;
            weighted += _readings[i].Current * weight;
            total += weight;
        }

        var latest = _readings[^1].Current;
        if (total <= 0)
            return latest;
        var average = weighted / total;
        return Math.Abs(average) < IdleAmps ? latest : average;
    }

    private static PowerState StateOf(double current) =>
        current >= IdleAmps ? PowerState.Charging
        : current <= -IdleAmps ? PowerState.Discharging
        : PowerState.Idle;
}
