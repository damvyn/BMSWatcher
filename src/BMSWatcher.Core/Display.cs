using System.Globalization;

namespace BMSWatcher.Core;

public enum ChargeLevel { Good, Medium, Low }

/// <summary>Turns values into the short English texts shown in the window and tray.</summary>
public static class Display
{
    private const int MediumMargin = 20;

    public static ChargeLevel Level(int chargePercent, int lowThreshold) =>
        chargePercent <= lowThreshold ? ChargeLevel.Low
        : chargePercent <= lowThreshold + MediumMargin ? ChargeLevel.Medium
        : ChargeLevel.Good;

    public static string Power(BatteryReading reading) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(reading.Watts):0} W");

    public static string Capacity(BatteryReading reading) =>
        string.Create(CultureInfo.InvariantCulture, $"{reading.RemainingAh:0.0} / {reading.CapacityAh:0} Ah");

    public static string Estimate(TimeEstimate? estimate) => estimate switch
    {
        { State: PowerState.Idle } => "idle",
        { State: PowerState.Charging, Time: { } t } => t < TimeSpan.FromMinutes(1) ? "full" : $"{Duration(t)} to full",
        { State: PowerState.Discharging, Time: { } t } => $"{Duration(t)} left",
        _ => "",
    };

    public static string Duration(TimeSpan time) =>
        time.TotalHours >= 48 ? $"{(int)time.TotalDays} d {time.Hours} h"
        : time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min"
        : $"{(int)time.TotalMinutes} min";

    public static string Age(TimeSpan age) =>
        age.TotalSeconds < 60 ? $"{Math.Max(0, (int)age.TotalSeconds)} s ago" : $"{Duration(age)} ago";
}
