using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 0x157: the nation king changes the national tax rate of a dominion owned by an expedition
/// inside the kingdom. The 3.5 reader is <c>{u16 type, i32 taxRate}</c>.
/// </summary>
public class CSDominionUpdateNationalTaxRatePacket()
    : GamePacket(CSOffsets.CSDominionUpdateNationalTaxRatePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var id = stream.ReadUInt16();
        var taxRate = stream.ReadInt32();

        if (Connection.ActiveChar == null)
            return;

        switch (DominionManager.Instance.SetNationalTaxRate(Connection.ActiveChar, id, taxRate))
        {
            case DominionNationalTaxChangeResult.InvalidRate:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.DominionNationalTaxInvalidRate);
                break;
            case DominionNationalTaxChangeResult.ChangeLater:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.DominionNationalTaxLater);
                break;
            case DominionNationalTaxChangeResult.NotOwner:
            case DominionNationalTaxChangeResult.NotFound:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.DominionNationalTaxNoPermission);
                break;
        }
    }
}
