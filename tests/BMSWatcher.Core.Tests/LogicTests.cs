using BMSWatcher.Core;

namespace BMSWatcher.Core.Tests;

public class TimeEstimatorTests
{
    private static BatteryReading At(double seconds, double amps, double remaining = 50) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(seconds), 13.2, amps, remaining, 100, (int)remaining);

    private static TimeEstimate Run(int reserve, params BatteryReading[] readings)
    {
        var estimator = new TimeEstimator();
        foreach (var reading in readings)
            estimator.Add(reading);
        return estimator.Estimate(reserve)!;
    }

    [Fact]
    public void Nothing_to_say_without_readings() => Assert.Null(new TimeEstimator().Estimate(0));

    [Fact]
    public void Counts_down_to_empty() =>
        Assert.Equal(new TimeEstimate(PowerState.Discharging, TimeSpan.FromHours(10)), Run(0, At(0, -5)));

    [Fact]
    public void Counts_down_to_the_reserve() => Assert.Equal(TimeSpan.FromHours(6), Run(20, At(0, -5)).Time);

    [Fact]
    public void Is_zero_below_the_reserve() => Assert.Equal(TimeSpan.Zero, Run(60, At(0, -5)).Time);

    [Fact]
    public void Counts_up_to_full_while_charging() =>
        Assert.Equal(new TimeEstimate(PowerState.Charging, TimeSpan.FromHours(5)), Run(20, At(0, 10)));

    [Fact]
    public void Is_idle_near_zero_current() =>
        Assert.Equal(new TimeEstimate(PowerState.Idle, null), Run(0, At(0, -5), At(2, -0.05)));

    [Fact]
    public void Averages_by_time_not_by_number_of_readings()
    {
        // One minute at 2 A (one background reading), then 6 s at 13 A (three live readings): 198/66 = 3 A.
        var estimate = Run(0, At(0, -2), At(60, -2), At(62, -13), At(64, -13), At(66, -13));
        Assert.Equal(50.0 / 3, estimate.Time!.Value.TotalHours, 6);
    }

    [Fact]
    public void Forgets_readings_older_than_the_window() =>
        Assert.Equal(10, Run(0, At(0, -50), At(10, -50), At(400, -5)).Time!.Value.TotalHours, 6);

    [Fact]
    public void Starts_over_when_charging_begins() =>
        Assert.Equal(5, Run(0, At(0, -50), At(10, -50), At(12, 0), At(14, 10)).Time!.Value.TotalHours, 6);
}

public class LowChargeAlertTests
{
    [Fact]
    public void Fires_once_and_rearms_only_above_the_margin()
    {
        var alert = new LowChargeAlert();
        int[] charge = [22, 21, 20, 19, 20, 25, 20, 26, 21, 20];
        Assert.Equal(
            [false, false, true, false, false, false, false, false, false, true],
            charge.Select(c => alert.ShouldNotify(c, 20)));
    }

    [Fact]
    public void Fires_when_started_already_low() => Assert.True(new LowChargeAlert().ShouldNotify(12, 20));
}

public class DisplayTests
{
    [Theory]
    [InlineData(0.4, "24 min")]
    [InlineData(24.4, "24 h 24 min")]
    [InlineData(51, "2 d 3 h")]
    public void Formats_durations(double hours, string expected) =>
        Assert.Equal(expected, Display.Duration(TimeSpan.FromHours(hours)));

    [Theory]
    [InlineData(71, ChargeLevel.Good)]
    [InlineData(40, ChargeLevel.Medium)]
    [InlineData(20, ChargeLevel.Low)]
    public void Picks_a_level(int percent, ChargeLevel expected) => Assert.Equal(expected, Display.Level(percent, 20));
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "BMSWatcher-" + Guid.NewGuid());
    private string FilePath => Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, true);
    }

    [Fact]
    public void Round_trips()
    {
        var settings = new AppSettings { Battery = new(0xA5C237123456, false, "Pack"), ReservePercent = 10, WindowLeft = -5 };
        new SettingsStore(FilePath).Save(settings);
        Assert.Equal(settings, new SettingsStore(FilePath).Load());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void Falls_back_to_defaults(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, content);
        Assert.Equal(new AppSettings(), new SettingsStore(FilePath).Load());
    }

    [Fact]
    public void Keeps_a_copy_of_a_file_that_does_not_parse()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ not json");
        var store = new SettingsStore(FilePath);
        store.Save(store.Load());
        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".bad"));
    }

    [Fact]
    public void Missing_file_gives_defaults() => Assert.Equal(new AppSettings(), new SettingsStore(FilePath).Load());

    [Fact]
    public void Clamps_out_of_range_values()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, """{"LowChargePercent":500,"Opacity":0}""");
        var settings = new SettingsStore(FilePath).Load();
        Assert.Equal(90, settings.LowChargePercent);
        Assert.Equal(0.3, settings.Opacity);
    }
}
