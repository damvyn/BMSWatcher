using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using BMSWatcher.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace BMSWatcher.App;

/// <summary>Connects to a JBD battery through the Windows Bluetooth LE API.</summary>
public sealed class BleBatteryConnector : IBatteryConnector
{
    private static readonly TimeSpan ScanTime = TimeSpan.FromSeconds(10);

    public async Task<IBatteryConnection> ConnectAsync(BatteryDevice battery, CancellationToken cancel)
    {
        // Windows only knows the device if it has been seen recently; otherwise listen for it first.
        var device = await OpenAsync(battery, cancel);
        if (device is null && await BatteryScanner.WaitForAsync(battery.Address, ScanTime, cancel))
            device = await OpenAsync(battery, cancel);
        if (device is null)
            throw new IOException("Battery not found. It may be out of range or connected to another app.");

        GattDeviceService? service = null;
        try
        {
            var services = await device
                .GetGattServicesForUuidAsync(JbdProtocol.Service, BluetoothCacheMode.Uncached).AsTask(cancel);
            Check(services.Status);
            service = services.Services.FirstOrDefault() ?? throw new IOException("This device is not a JBD battery.");

            var notify = await FindAsync(service, JbdProtocol.NotifyCharacteristic, cancel);
            var write = await FindAsync(service, JbdProtocol.WriteCharacteristic, cancel);

            var connection = new Connection(device, service, notify, write);
            Check(await notify.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(cancel));
            return connection;
        }
        catch
        {
            service?.Dispose();
            device.Dispose();
            throw;
        }
    }

    private static async Task<BluetoothLEDevice?> OpenAsync(BatteryDevice battery, CancellationToken cancel) =>
        await BluetoothLEDevice.FromBluetoothAddressAsync(
            battery.Address,
            battery.IsRandomAddress ? BluetoothAddressType.Random : BluetoothAddressType.Public).AsTask(cancel);

    private static async Task<GattCharacteristic> FindAsync(GattDeviceService service, Guid id, CancellationToken cancel)
    {
        var found = await service.GetCharacteristicsForUuidAsync(id, BluetoothCacheMode.Uncached).AsTask(cancel);
        Check(found.Status);
        return found.Characteristics.FirstOrDefault() ?? throw new IOException("This device is not a JBD battery.");
    }

    private static void Check(GattCommunicationStatus status)
    {
        if (status != GattCommunicationStatus.Success)
            throw new IOException("Cannot reach the battery. It may be out of range or connected to another app.");
    }

    private sealed class Connection : IBatteryConnection
    {
        private const int Attempts = 3;
        private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(1.5);

        private readonly BluetoothLEDevice _device;
        private readonly GattDeviceService _service;
        private readonly GattCharacteristic _notify;
        private readonly GattCharacteristic _write;
        private readonly JbdFrameAssembler _assembler = new();
        private readonly Lock _gate = new();
        private TaskCompletionSource<byte[]>? _reply;

        public Connection(BluetoothLEDevice device, GattDeviceService service, GattCharacteristic notify, GattCharacteristic write)
        {
            (_device, _service, _notify, _write) = (device, service, notify, write);
            _notify.ValueChanged += OnNotification;
        }

        public async Task<BatteryReading> ReadAsync(CancellationToken cancel)
        {
            // The BMS can miss a query, particularly the first one after connecting.
            for (var attempt = 1; ; attempt++)
            {
                var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_gate)
                {
                    _assembler.Reset();
                    _reply = reply;
                }

                Check(await _write.WriteValueAsync(
                    JbdProtocol.StatusQuery.AsBuffer(), GattWriteOption.WriteWithoutResponse).AsTask(cancel));
                try
                {
                    return JbdProtocol.ParseStatus(await reply.Task.WaitAsync(ReplyTimeout, cancel), DateTimeOffset.UtcNow);
                }
                catch (TimeoutException) when (attempt < Attempts)
                {
                }
            }
        }

        private void OnNotification(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            lock (_gate)
            {
                if (_assembler.Append(args.CharacteristicValue.ToArray()) is { } frame)
                    _reply?.TrySetResult(frame);
            }
        }

        public ValueTask DisposeAsync()
        {
            // Windows drops the link once every object using it is disposed.
            _notify.ValueChanged -= OnNotification;
            _service.Dispose();
            _device.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
