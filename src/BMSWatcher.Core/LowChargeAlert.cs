namespace BMSWatcher.Core;

/// <summary>Fires once when charge falls to the threshold, then stays quiet until charge recovers past it.</summary>
public sealed class LowChargeAlert
{
    public const int RearmMargin = 5;

    private bool _fired;

    public bool ShouldNotify(int chargePercent, int threshold)
    {
        if (chargePercent > threshold + RearmMargin)
            _fired = false;

        if (_fired || chargePercent > threshold)
            return false;

        _fired = true;
        return true;
    }

    public void Reset() => _fired = false;
}
