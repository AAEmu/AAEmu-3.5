using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.InstantGame.Static;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSApplyToInstantGamePacket() : GamePacket(CSOffsets.CSApplyToInstantGamePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var battlefieldId = stream.ReadUInt32();
        InstantGameManager.Instance.ApplyToBattlefield(battlefieldId, InstantCorps.Any, Connection.ActiveChar);
    }
}
