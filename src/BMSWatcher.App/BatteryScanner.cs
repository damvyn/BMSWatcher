using System.IO;
using BMSWatcher.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;

namespace BMSWatcher.App;

/// <summary>Listens for batteries advertising the JBD service. Raises events on a background thread.</summary>
public sealed class BatteryScanner : IDisposable
{
    private readonly BluetoothLEAdvertisementWatcher _watcher = new() { ScanningMode = BluetoothLEScanningMode.Active };
    private readonly Dictionary<ulong, string> _names = [];
    private readonly HashSet<ulong> _batteries = [];

    public event Action<BatteryDevice>? Found;
    public event Action? Failed;

    public BatteryScanner()
    {
        _watcher.Received += OnReceived;
        _watcher.Stopped += (_, args) =>
        {
            if (args.Error != BluetoothError.Success)
                Failed?.Invoke();
        };
    }

    public void Start() => _watcher.Start();

    public void Dispose()
    {
        _watcher.Received -= OnReceived;
        if (_watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started)
            _watcher.Stop();
    }

    /// <summary>Waits until the given device is heard. Returns false if it stays silent.</summary>
    public static async Task<bool> WaitForAsync(ulong address, TimeSpan time, CancellationToken cancel)
    {
        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += (_, args) =>
        {
            if (args.BluetoothAddress == address)
                heard.TrySetResult();
        };
        watcher.Stopped += (_, args) =>
        {
            if (args.Error != BluetoothError.Success)
                heard.TrySetException(new IOException("Bluetooth is off or unavailable."));
        };

        watcher.Start();
        try
        {
            await heard.Task.WaitAsync(time, cancel);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started)
                watcher.Stop();
        }
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        // The name and the service list can arrive in separate packets, so remember both per address.
        BatteryDevice device;
        lock (_names)
        {
            var address = args.BluetoothAddress;
            if (args.Advertisement.LocalName is { Length: > 0 } name)
                _names[address] = name;
            if (args.Advertisement.ServiceUuids.Contains(JbdProtocol.Service))
                _batteries.Add(address);
            if (!_batteries.Contains(address))
                return;
            device = new BatteryDevice(
                address,
                args.BluetoothAddressType == BluetoothAddressType.Random,
                _names.GetValueOrDefault(address, "Unnamed battery"));
        }
        Found?.Invoke(device);
    }
}
