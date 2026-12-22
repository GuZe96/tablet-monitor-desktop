using System.Buffers.Binary;

namespace TabletMonitor;

public static class MsgType
{
    public const byte Hello = 1, Config = 2, Frame = 3, KeyframeRequest = 4, Ping = 5, Pong = 6, Bye = 7, Touch = 8;
}

/// <summary>Why the PC says Bye: one byte, which the tablet turns into words.</summary>
public static class ByeReason
{
    public const byte WrongKey = 1, WrongVersion = 2, StartFailed = 3;
}

public record Message(byte Type, byte[] Payload);

public record Hello(int Version, int Width, int Height, int Dpi, int Fps, byte Codecs, byte[] Token)
{
    public static Hello Parse(ReadOnlySpan<byte> p)
    {
        if (p.Length != 33) throw new InvalidDataException($"Hello of {p.Length} bytes");
        return new Hello(
            BinaryPrimitives.ReadUInt16BigEndian(p),
            BinaryPrimitives.ReadInt32BigEndian(p[2..]),
            BinaryPrimitives.ReadInt32BigEndian(p[6..]),
            BinaryPrimitives.ReadInt32BigEndian(p[10..]),
            BinaryPrimitives.ReadUInt16BigEndian(p[14..]),
            p[16],
            p[17..].ToArray());
    }
}

public static class Protocol
{
    public const int MaxPayload = 8 * 1024 * 1024;

    /// <summary>null if the stream ends (even in the middle of a message).</summary>
    public static async ValueTask<Message?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[5];
        if (!await Fill(stream, header, ct)) return null;
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length > MaxPayload) throw new InvalidDataException($"Message of {length} bytes");
        var payload = new byte[length];
        return await Fill(stream, payload, ct) ? new Message(header[4], payload) : null;
    }

    public static async ValueTask WriteAsync(Stream stream, byte type, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        var buffer = new byte[5 + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(buffer, payload.Length);
        buffer[4] = type;
        payload.CopyTo(buffer.AsMemory(5));
        await stream.WriteAsync(buffer, ct);
    }

    static async ValueTask<bool> Fill(Stream stream, byte[] buffer, CancellationToken ct) =>
        await stream.ReadAtLeastAsync(buffer, buffer.Length, false, ct) == buffer.Length;
}
