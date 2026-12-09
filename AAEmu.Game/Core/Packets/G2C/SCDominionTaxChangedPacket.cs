using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x079: peace-tax ledger update (IDA reader sub_399298C0).</summary>
public class SCDominionTaxChangedPacket(ushort zoneGroupId, int peaceTaxMoney, int peaceTaxAaPoint, bool balanced)
    : GamePacket(SCOffsets.SCDominionTaxChangedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(peaceTaxMoney);
        stream.Write(peaceTaxAaPoint);
        stream.Write(balanced);
        return stream;
    }
}
