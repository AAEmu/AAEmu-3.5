using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSUpdateDominionTaxRatePacket() : GamePacket(CSOffsets.CSUpdateDominionTaxRatePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var id = stream.ReadUInt16();
        var taxRate = stream.ReadInt32();

        Logger.Debug("UpdateDominionTaxRate, Id: {0}, TaxRate: {1}", id, taxRate);
        switch (DominionManager.Instance.SetTaxRate(Connection.ActiveChar, id, taxRate))
        {
            case DominionTaxChangeResult.InvalidRate:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.InvalidTaxation);
                break;
            case DominionTaxChangeResult.ChangeLater:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.TaxrateChangeLater);
                break;
            case DominionTaxChangeResult.NotOwner:
                Connection.ActiveChar.SendErrorMessage(ErrorMessageType.DominionNotInExpedition);
                break;
        }
    }
}
