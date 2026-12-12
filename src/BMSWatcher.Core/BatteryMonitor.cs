namespace BMSWatcher.Core;

public interface IBatteryConnector
{
    Task<IBatteryConnection> ConnectAsync(BatteryDevice device, CancellationToken cancel);
}

/// <summary>An open link to the battery. Disposing it lets other apps connect.</summary>
public interface IBatteryConnection : IAsyncDisposable
{
    Task<BatteryReading> ReadAsync(CancellationToken cancel);
}

public enum MonitorMode
{
    /// <summary>Stay connected and read often.</summary>
    Live,
    /// <summary>Connect briefly now and then, leaving the battery free for the phone app.</summary>
    Background,
    /// <summary>Do not touch the battery.</summary>
    Paused,
}

public sealed record MonitorTimings
{
    public TimeSpan LiveInterval { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan LiveRetry { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan BackgroundInterval { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Decides when to connect, read and let go. Events are raised on a background thread.</summary>
public sealed class BatteryMonitor(IBatteryConnector connector, MonitorTimings? timings = null) : IAsyncDisposable
{
    private readonly MonitorTimings _timings = timings ?? new MonitorTimings();
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private CancellationTokenSource _changed = new();
    private BatteryDevice? _device;
    private MonitorMode _mode = MonitorMode.Paused;
    private Task? _loop;

    public event Action<BatteryReading>? ReadingReceived;
    public event Action<Exception>? ReadFailed;

    public void Start() => _loop ??= Task.Run(RunAsync);

    /// <summary>Applies immediately, interrupting any wait or connection attempt in progress.</summary>
    public void Configure(BatteryDevice? device, MonitorMode mode)
    {
        CancellationTokenSource previous;
        lock (_gate)
        {
            if (_device == device && _mode == mode)
                return;
            _device = device;
            _mode = mode;
            previous = _changed;
            _changed = new CancellationTokenSource();
        }
        _ = previous.CancelAsync(); // async so the loop never continues on the caller's thread
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_loop is not null)
            await _loop;
    }

    private async Task RunAsync()
    {
        IBatteryConnection? connection = null;
        BatteryDevice? connectedTo = null;

        async Task DisconnectAsync()
        {
            var closing = connection;
            connection = null;
            connectedTo = null;
            if (closing is null)
                return;
            try { await closing.DisposeAsync(); }
            catch (Exception) { /* the link is already gone */ }
        }

        while (!_stop.IsCancellationRequested)
        {
            BatteryDevice? device;
            MonitorMode mode;
            CancellationToken changed;
            lock (_gate)
                (device, mode, changed) = (_device, _mode, _changed.Token);

            using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, changed);

            if (device is null || mode == MonitorMode.Paused)
            {
                await DisconnectAsync();
                await WaitAsync(Timeout.InfiniteTimeSpan, interrupted.Token);
                continue;
            }

            var wait = mode == MonitorMode.Live ? _timings.LiveInterval : _timings.BackgroundInterval;
            try
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(interrupted.Token);
                attempt.CancelAfter(_timings.AttemptTimeout);

                if (connectedTo != device)
                    await DisconnectAsync();
                if (connection is null)
                {
                    connection = await connector.ConnectAsync(device, attempt.Token);
                    connectedTo = device;
                }

                var reading = await connection.ReadAsync(attempt.Token);
                if (!interrupted.IsCancellationRequested)
                    ReadingReceived?.Invoke(reading);
            }
            catch (Exception e)
            {
                await DisconnectAsync();
                if (interrupted.IsCancellationRequested)
                    continue;
                ReadFailed?.Invoke(e is OperationCanceledException ? new TimeoutException("The battery did not respond.") : e);
                if (mode == MonitorMode.Live)
                    wait = _timings.LiveRetry;
            }

            if (mode == MonitorMode.Background)
                await DisconnectAsync();
            await WaitAsync(wait, interrupted.Token);
        }

        await DisconnectAsync();
    }

    private static async Task WaitAsync(TimeSpan time, CancellationToken cancel)
    {
        try { await Task.Delay(time, cancel); }
        catch (OperationCanceledException) { }
    }
}
