using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSRenameExpeditionPacket() : GamePacket(CSOffsets.CSRenameExpeditionPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var id = stream.ReadUInt32(); // type(id)
        var name = stream.ReadString();
        var isExpedition = stream.ReadBoolean();

        Logger.Debug("RenameExpedition, Id: {0}, Name: {1}, IsExpedition: {2}", id, name, isExpedition);

        if (isExpedition || Connection.ActiveChar == null)
            return;

        var nation = NationManager.Instance.GetNationForCharacter(Connection.ActiveChar);
        if (nation == null || nation.Id != id)
        {
            Connection.ActiveChar.SendPacket(new SCFactionRetryRenamePacket(false,
                (short)ErrorMessageType.OnlyNationOwner, name));
            return;
        }

        switch (NationManager.Instance.RenameNation(Connection.ActiveChar, name))
        {
            case NationRenameResult.Success:
                break;
            case NationRenameResult.InvalidName:
                Connection.ActiveChar.SendPacket(new SCFactionRetryRenamePacket(false,
                    (short)ErrorMessageType.ExpeditionNameCharacter, name));
                break;
            case NationRenameResult.NameExists:
                Connection.ActiveChar.SendPacket(new SCFactionRetryRenamePacket(false,
                    (short)ErrorMessageType.ExpeditionNameExist, name));
                break;
            case NationRenameResult.NotOwner:
                Connection.ActiveChar.SendPacket(new SCFactionRetryRenamePacket(false,
                    (short)ErrorMessageType.OnlyNationOwner, name));
                break;
            case NationRenameResult.NotFound:
                Connection.ActiveChar.SendPacket(new SCFactionRetryRenamePacket(false,
                    (short)ErrorMessageType.FactionRights, name));
                break;
        }
    }
}
