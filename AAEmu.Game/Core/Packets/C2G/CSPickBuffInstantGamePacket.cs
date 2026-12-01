using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSPickBuffInstantGamePacket() : GamePacket(CSOffsets.CSPickBuffInstantGamePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        if (stream.LeftBytes < sizeof(uint) + sizeof(ulong))
            return;

        var buffId = stream.ReadUInt32();
        var qualifiedId = stream.ReadUInt64();
        var character = Connection?.ActiveChar;
        character?.CurrentInstantGame?.PickBuff(character, buffId, qualifiedId);
    }
}
