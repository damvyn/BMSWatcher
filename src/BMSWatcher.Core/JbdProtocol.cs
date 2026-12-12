using System.Buffers.Binary;

namespace BMSWatcher.Core;

/// <summary>
/// The JBD (Jiabaida) BMS protocol, limited to the one query this app needs.
/// Deliberately has no way to build a write command, so the app cannot change battery settings.
/// </summary>
/// <remarks>
/// Response frame: DD, command, status, data length, data, 2-byte checksum, 77.
/// The checksum is 0x10000 minus the sum of status, length and data.
/// </remarks>
public static class JbdProtocol
{
    public static readonly Guid Service = BluetoothUuid(0xFF00);
    public static readonly Guid NotifyCharacteristic = BluetoothUuid(0xFF01);
    public static readonly Guid WriteCharacteristic = BluetoothUuid(0xFF02);

    internal const byte FrameStart = 0xDD;
    internal const byte FrameEnd = 0x77;
    internal const byte StatusCommand = 0x03;
    internal const int HeaderLength = 4;
    internal const int Overhead = 7;

    private const int MinStatusDataLength = 23;

    /// <summary>The "report status" query. A5 marks it as a read.</summary>
    public static byte[] StatusQuery => [FrameStart, 0xA5, StatusCommand, 0x00, 0xFF, 0xFD, FrameEnd];

    /// <summary>Decodes a complete, checksum-verified status frame.</summary>
    public static BatteryReading ParseStatus(ReadOnlySpan<byte> frame, DateTimeOffset time)
    {
        if (frame.Length < Overhead || frame[1] != StatusCommand)
            throw new InvalidDataException("Not a status response.");
        if (frame[2] != 0)
            throw new InvalidDataException($"The BMS reported error 0x{frame[2]:X2}.");

        var data = frame.Slice(HeaderLength, frame[3]);
        if (data.Length < MinStatusDataLength)
            throw new InvalidDataException("The status response is too short.");

        // Some boards report current and capacity in units of 0.1 instead of 0.01, flagged after the temperatures.
        var flagIndex = MinStatusDataLength + 2 * data[22];
        var scale = flagIndex < data.Length && (data[flagIndex] & 0x80) != 0 ? 10.0 : 100.0;

        return new BatteryReading(
            time,
            Voltage: BinaryPrimitives.ReadUInt16BigEndian(data) / 100.0,
            Current: BinaryPrimitives.ReadInt16BigEndian(data[2..]) / scale,
            RemainingAh: BinaryPrimitives.ReadUInt16BigEndian(data[4..]) / scale,
            CapacityAh: BinaryPrimitives.ReadUInt16BigEndian(data[6..]) / scale,
            ChargePercent: Math.Min((int)data[19], 100));
    }

    private static Guid BluetoothUuid(ushort id) => new($"0000{id:x4}-0000-1000-8000-00805f9b34fb");
}
