using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>0x1B6: the nation owner updates the title/content shown in the nation window.</summary>
public class CSSendNationInfoSetPacket() : GamePacket(CSOffsets.CSSendNationInfoSetPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var title = stream.ReadString();
        var content = stream.ReadString();

        if (Connection.ActiveChar == null || NationManager.Instance.SetNationInfo(Connection.ActiveChar, title, content))
            return;

        Connection.ActiveChar.SendErrorMessage(ErrorMessageType.OnlyNationOwner);
    }
}
