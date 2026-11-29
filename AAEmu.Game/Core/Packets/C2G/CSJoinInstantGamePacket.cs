using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSJoinInstantGamePacket() : GamePacket(CSOffsets.CSJoinInstantGamePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var qualifiedId = stream.ReadUInt64();
        var character = Connection.ActiveChar;
        character.CurrentInstantGame?.PlayerInviteResponse(character, true, qualifiedId);
    }
}
