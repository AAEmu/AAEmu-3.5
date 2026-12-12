#nullable enable

using System.Buffers.Binary;
using System.Text;

namespace AAEmu.Commons.Network;

/// <summary>Направление кадра в записи трассировки.</summary>
public enum PacketTraceDirection : byte
{
    ClientToServer = 0,
    ServerToClient = 1
}

/// <summary>
/// Простой формат записи клиент↔сервер: AARC1, ver, createdMs, затем чанки
/// [dir u8][unixMs i64][len i32][bytes]. Внутри чанка — обычные кадры игры.
/// </summary>
public static class PacketTrace
{
    public const string Magic = "AARC1";
    public const int Version = 1;
    public const int HeaderSize = 5 + sizeof(int) + sizeof(long);
    public const int ChunkHeaderSize = sizeof(byte) + sizeof(long) + sizeof(int);

    public static void WriteHeader(Stream stream)
    {
        stream.Write(Encoding.ASCII.GetBytes(Magic));
        Span<byte> scratch = stackalloc byte[sizeof(int) + sizeof(long)];
        BinaryPrimitives.WriteInt32LittleEndian(scratch, Version);
        BinaryPrimitives.WriteInt64LittleEndian(scratch[sizeof(int)..], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        stream.Write(scratch);
    }

    public static bool TryReadHeader(Stream stream)
    {
        var magic = new byte[5];
        if (stream.Read(magic, 0, magic.Length) != magic.Length ||
            Encoding.ASCII.GetString(magic) != Magic)
            return false;

        Span<byte> scratch = stackalloc byte[sizeof(int) + sizeof(long)];
        if (stream.Read(scratch) != scratch.Length)
            return false;
        return BinaryPrimitives.ReadInt32LittleEndian(scratch) == Version;
    }

    public static void WriteChunk(Stream stream, PacketTraceDirection direction, byte[] bytes, int count)
    {
        Span<byte> header = stackalloc byte[ChunkHeaderSize];
        header[0] = (byte)direction;
        BinaryPrimitives.WriteInt64LittleEndian(header[1..9], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        BinaryPrimitives.WriteInt32LittleEndian(header[9..], count);
        stream.Write(header);
        stream.Write(bytes, 0, count);
    }

    /// <summary>Читает следующий чанк; null означает конец записи.</summary>
    public static PacketTraceChunk? ReadChunk(Stream stream)
    {
        Span<byte> header = stackalloc byte[ChunkHeaderSize];
        var read = stream.Read(header);
        if (read == 0)
            return null;
        if (read != ChunkHeaderSize)
            throw new InvalidDataException("Truncated packet trace chunk header.");

        var direction = (PacketTraceDirection)header[0];
        var unixMs = BinaryPrimitives.ReadInt64LittleEndian(header[1..9]);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header[9..]);
        if (length < 0 || length > 16 * 1024 * 1024)
            throw new InvalidDataException($"Invalid packet trace chunk length {length}.");

        var bytes = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var n = stream.Read(bytes, offset, length - offset);
            if (n == 0)
                throw new InvalidDataException("Truncated packet trace chunk body.");
            offset += n;
        }
        return new PacketTraceChunk(direction, unixMs, bytes);
    }

    /// <summary>Достаёт кадры [u16 len][payload] из чанка.</summary>
    public static IEnumerable<ushort> FrameOpCodes(byte[] bytes, int count)
    {
        var pos = 0;
        while (pos + sizeof(ushort) <= count)
        {
            var length = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos));
            if (length < sizeof(ushort) || pos + sizeof(ushort) + length > count)
                yield break;
            yield return BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + sizeof(ushort)));
            pos += sizeof(ushort) + length;
        }
    }
}

public sealed record PacketTraceChunk(PacketTraceDirection Direction, long UnixMs, byte[] Bytes);
