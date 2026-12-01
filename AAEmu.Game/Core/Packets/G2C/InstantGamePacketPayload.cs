using AAEmu.Commons.Network;

namespace AAEmu.Game.Core.Packets.G2C;

internal static class InstantGamePacketPayload
{
    internal static PacketStream WriteModeOne(PacketStream stream, PacketStream body)
    {
        var size = (ushort)(body.Count + sizeof(int));
        stream.Write((byte)1);
        stream.Write(size);
        stream.Write(size);
        stream.Write(body.Count);
        stream.Write(body, false);
        return stream;
    }
}
