using BMSWatcher.Core;

namespace BMSWatcher.Core.Tests;

public class JbdProtocolTests
{
    // Captured from the real battery, a DP04S007L4S100A.
    private static readonly byte[] Status = Convert.FromHexString(
        "dd0300220528fee21ba427100004342e00000000000066470304010b8000000027101ba40000fa3f77");
    private static readonly byte[] CellVoltages = Convert.FromHexString("dd0400080ce50ce30ce60ce5fc3577");

    [Fact]
    public void Parses_the_captured_status_frame()
    {
        var reading = JbdProtocol.ParseStatus(Status, DateTimeOffset.UnixEpoch);

        Assert.Equal(13.20, reading.Voltage, 3);
        Assert.Equal(-2.86, reading.Current, 3);
        Assert.Equal(70.76, reading.RemainingAh, 3);
        Assert.Equal(100, reading.CapacityAh, 3);
        Assert.Equal(71, reading.ChargePercent);
        Assert.Equal(-37.75, reading.Watts, 2);
    }

    [Fact]
    public void Honours_the_coarse_unit_flag()
    {
        var frame = (byte[])Status.Clone();
        frame[29] = 0x80;

        var reading = JbdProtocol.ParseStatus(frame, DateTimeOffset.UnixEpoch);

        Assert.Equal(-28.6, reading.Current, 3);
        Assert.Equal(1000, reading.CapacityAh, 3);
    }

    [Fact]
    public void Rejects_other_responses() =>
        Assert.Throws<InvalidDataException>(() => JbdProtocol.ParseStatus(CellVoltages, DateTimeOffset.UnixEpoch));

    [Fact]
    public void Rejects_error_responses() =>
        Assert.Throws<InvalidDataException>(() =>
            JbdProtocol.ParseStatus(Convert.FromHexString("dd038000ff8077"), DateTimeOffset.UnixEpoch));

    [Fact]
    public void Query_is_the_documented_read_command() =>
        Assert.Equal("DDA50300FFFD77", Convert.ToHexString(JbdProtocol.StatusQuery));

    [Fact]
    public void Assembles_a_frame_split_into_20_byte_notifications()
    {
        var assembler = new JbdFrameAssembler();

        Assert.Null(assembler.Append(Status.AsSpan(0, 20)));
        Assert.Null(assembler.Append(Status.AsSpan(20, 20)));
        Assert.Equal(Status, assembler.Append(Status.AsSpan(40)));
    }

    [Fact]
    public void Skips_noise_before_a_frame()
    {
        byte[] noisy = [0x00, 0xDD, 0x12, 0x00, 0x00, 0x01, 0x02, 0x03, .. CellVoltages];
        Assert.Equal(CellVoltages, new JbdFrameAssembler().Append(noisy));
    }

    [Fact]
    public void Rejects_a_bad_checksum()
    {
        var frame = (byte[])Status.Clone();
        frame[5] ^= 1;
        Assert.Null(new JbdFrameAssembler().Append(frame));
    }
}
