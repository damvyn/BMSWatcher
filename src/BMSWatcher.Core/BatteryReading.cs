namespace BMSWatcher.Core;

/// <summary>One status report from the BMS. Current is positive while charging, negative while discharging.</summary>
public sealed record BatteryReading(
    DateTimeOffset Time,
    double Voltage,
    double Current,
    double RemainingAh,
    double CapacityAh,
    int ChargePercent)
{
    public double Watts => Voltage * Current;
}
