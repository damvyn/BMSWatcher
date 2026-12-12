using System.Collections.Concurrent;
using BMSWatcher.Core;

namespace BMSWatcher.Core.Tests;

public class BatteryMonitorTests
{
    private static readonly BatteryDevice Device = new(1, false, "Pack");
    private static readonly MonitorTimings Fast = new()
    {
        LiveInterval = TimeSpan.FromMilliseconds(10),
        LiveRetry = TimeSpan.FromMilliseconds(10),
        BackgroundInterval = TimeSpan.FromMilliseconds(10),
        AttemptTimeout = TimeSpan.FromMilliseconds(200),
    };

    private sealed class FakeBattery : IBatteryConnector
    {
        public int Connects, Open, Reads;
        public Func<int, CancellationToken, Task> OnRead = (_, _) => Task.CompletedTask;

        public Task<IBatteryConnection> ConnectAsync(BatteryDevice device, CancellationToken cancel)
        {
            Interlocked.Increment(ref Connects);
            Interlocked.Increment(ref Open);
            return Task.FromResult<IBatteryConnection>(new Connection(this));
        }

        private sealed class Connection(FakeBattery owner) : IBatteryConnection
        {
            public async Task<BatteryReading> ReadAsync(CancellationToken cancel)
            {
                await owner.OnRead(Interlocked.Increment(ref owner.Reads), cancel);
                return new BatteryReading(DateTimeOffset.UtcNow, 13, -1, 50, 100, 50);
            }

            public ValueTask DisposeAsync()
            {
                Interlocked.Decrement(ref owner.Open);
                return ValueTask.CompletedTask;
            }
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition(), "Timed out waiting.");
    }

    private static BatteryMonitor Start(FakeBattery battery, MonitorMode mode, MonitorTimings? timings = null)
    {
        var monitor = new BatteryMonitor(battery, timings ?? Fast);
        monitor.Configure(Device, mode);
        monitor.Start();
        return monitor;
    }

    [Fact]
    public async Task Live_keeps_one_connection()
    {
        var battery = new FakeBattery();
        await using (Start(battery, MonitorMode.Live))
            await Until(() => battery.Reads >= 5);
        Assert.Equal(1, battery.Connects);
        Assert.Equal(0, battery.Open);
    }

    [Fact]
    public async Task Background_releases_the_battery_after_each_reading()
    {
        var battery = new FakeBattery();
        await using var monitor = Start(battery, MonitorMode.Background, Fast with { BackgroundInterval = TimeSpan.FromHours(1) });
        await Until(() => battery.Reads == 1 && battery.Open == 0);
    }

    [Fact]
    public async Task Showing_the_window_interrupts_the_background_wait()
    {
        var battery = new FakeBattery();
        await using var monitor = Start(battery, MonitorMode.Background, Fast with { BackgroundInterval = TimeSpan.FromHours(1) });
        await Until(() => battery.Reads == 1);
        monitor.Configure(Device, MonitorMode.Live);
        await Until(() => battery.Reads >= 3);
    }

    [Fact]
    public async Task Pausing_releases_the_battery()
    {
        var battery = new FakeBattery();
        await using var monitor = Start(battery, MonitorMode.Live);
        await Until(() => battery.Reads >= 1);
        monitor.Configure(Device, MonitorMode.Paused);
        await Until(() => battery.Open == 0);
        var reads = battery.Reads;
        await Task.Delay(100);
        Assert.Equal(reads, battery.Reads);
    }

    [Fact]
    public async Task Reconnects_after_a_failure_and_reports_it()
    {
        var battery = new FakeBattery { OnRead = (n, _) => n == 2 ? throw new IOException("lost") : Task.CompletedTask };
        var errors = new ConcurrentQueue<Exception>();
        await using var monitor = new BatteryMonitor(battery, Fast);
        monitor.ReadFailed += errors.Enqueue;
        monitor.Configure(Device, MonitorMode.Live);
        monitor.Start();
        await Until(() => battery.Reads >= 4);
        Assert.Equal(2, battery.Connects);
        Assert.Equal("lost", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task Gives_up_on_a_battery_that_never_answers()
    {
        var battery = new FakeBattery { OnRead = (_, cancel) => Task.Delay(Timeout.Infinite, cancel) };
        var errors = new ConcurrentQueue<Exception>();
        await using var monitor = new BatteryMonitor(battery, Fast);
        monitor.ReadFailed += errors.Enqueue;
        monitor.Configure(Device, MonitorMode.Live);
        monitor.Start();
        await Until(() => !errors.IsEmpty);
        Assert.IsType<TimeoutException>(errors.First());
    }
}
