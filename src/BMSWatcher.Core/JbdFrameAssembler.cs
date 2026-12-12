namespace BMSWatcher.Core;

/// <summary>Rebuilds whole frames from Bluetooth notifications, which carry at most 20 bytes each.</summary>
public sealed class JbdFrameAssembler
{
    private readonly List<byte> _buffer = [];

    public void Reset() => _buffer.Clear();

    /// <summary>Adds a chunk and returns a valid frame once one is complete, otherwise null.</summary>
    public byte[]? Append(ReadOnlySpan<byte> chunk)
    {
        _buffer.AddRange(chunk);

        while (true)
        {
            var start = _buffer.IndexOf(JbdProtocol.FrameStart);
            if (start < 0)
            {
                _buffer.Clear();
                return null;
            }
            _buffer.RemoveRange(0, start);

            if (_buffer.Count < JbdProtocol.HeaderLength)
                return null;
            var length = _buffer[3] + JbdProtocol.Overhead;
            if (_buffer.Count < length)
                return null;

            var frame = _buffer.GetRange(0, length).ToArray();
            if (IsValid(frame))
            {
                _buffer.RemoveRange(0, length);
                return frame;
            }

            _buffer.RemoveAt(0); // false start: look for the next one
        }
    }

    private static bool IsValid(byte[] frame)
    {
        var checksumAt = frame.Length - 3;
        var sum = 0;
        for (var i = 2; i < checksumAt; i++)
            sum += frame[i];

        var expected = (ushort)(0x10000 - sum);
        var actual = (ushort)(frame[checksumAt] << 8 | frame[checksumAt + 1]);
        return frame[^1] == JbdProtocol.FrameEnd && expected == actual;
    }
}
