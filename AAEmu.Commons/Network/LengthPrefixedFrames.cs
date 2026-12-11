#nullable enable

namespace AAEmu.Commons.Network;

/// <summary>
/// Результат выделения одного кадра с префиксом длины.
/// </summary>
public enum LengthPrefixedFrameResult
{
    /// <summary>Кадр ещё не собран: поток нужно сохранить и ждать следующие байты.</summary>
    NeedMore,
    /// <summary>Готовый кадр лежит в <c>frame</c>, остаток остался в исходном потоке.</summary>
    GotFrame,
    /// <summary>
    /// Префикс есть, но длина полезной нагрузки меньше минимума. Префикс выброшен,
    /// остаток остался в исходном потоке.
    /// </summary>
    DroppedInvalidLength
}

/// <summary>
/// Разделение кадров вида [u16 длина][полезная нагрузка].
/// <see cref="PacketStream.ReadUInt16"/> при нехватке байт возвращает 0, поэтому нельзя
/// отождествлять неудачное чтение длины с кадром нулевой длины: это приводит
/// к бесконечной диспетчеризации opcode 0.
/// </summary>
public static class LengthPrefixedFrames
{
    public const int LengthPrefixBytes = sizeof(ushort);
    /// <summary>Минимальная полезная нагрузка, способная нести opcode.</summary>
    public const int MinOpcodePayloadBytes = sizeof(ushort);

    /// <summary>
    /// Достаёт один кадр из <paramref name="stream"/>. При <see cref="LengthPrefixedFrameResult.NeedMore"/>
    /// тот же экземпляр следует сохранить как LastPacket (Pos сброшен в 0).
    /// </summary>
    public static LengthPrefixedFrameResult TryTake(
        ref PacketStream? stream,
        int minPayloadBytes,
        out PacketStream? frame)
    {
        frame = null;
        if (stream == null || stream.Count == 0)
            return LengthPrefixedFrameResult.NeedMore;

        stream.Pos = 0;
        if (stream.Count < LengthPrefixBytes)
            return LengthPrefixedFrameResult.NeedMore;

        var payloadLength = stream.ReadUInt16();
        if (payloadLength < minPayloadBytes)
        {
            SliceConsumed(ref stream, LengthPrefixBytes);
            return LengthPrefixedFrameResult.DroppedInvalidLength;
        }

        var total = payloadLength + LengthPrefixBytes;
        if (total > stream.Count)
        {
            stream.Pos = 0;
            return LengthPrefixedFrameResult.NeedMore;
        }

        frame = new PacketStream();
        frame.Replace(stream, 0, total);
        SliceConsumed(ref stream, total);
        return LengthPrefixedFrameResult.GotFrame;
    }

    private static void SliceConsumed(ref PacketStream? stream, int consumed)
    {
        if (stream == null)
            return;

        if (stream.Count > consumed)
        {
            var rest = new PacketStream();
            rest.Replace(stream, consumed, stream.Count - consumed);
            stream = rest;
            return;
        }

        stream = null;
    }
}
