using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>0x0BE: asks for one nation's info window (u32 type).</summary>
public class CSSendNationInfoGetPacket() : GamePacket(CSOffsets.CSSendNationInfoGetPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var type = stream.ReadUInt32();
        var nation = NationManager.Instance.GetNation(type);
        if (nation == null)
            return;

        Connection.ActiveChar?.SendPacket(
            new SCNationInfoGetPacket(type, nation.Title, nation.Content, false));
    }
}
