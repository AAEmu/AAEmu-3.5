using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Items;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCMateEquipmentChangedPacket(
    ItemAndLocation inventoryItem,
    ItemAndLocation mateItem,
    ushort mateTlId,
    uint characterId,
    uint mateId,
    bool bts,
    bool success) : GamePacket(SCOffsets.SCMateEquipmentChangedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(characterId);
        stream.Write(mateTlId);
        stream.Write(mateId);
        stream.Write(bts);
        stream.Write((byte)1);

        if (inventoryItem.Item == null)
            stream.Write(0u);
        else
            stream.Write(inventoryItem.Item);

        if (mateItem.Item == null)
            stream.Write(0u);
        else
            stream.Write(mateItem.Item);

        stream.Write((byte)inventoryItem.SlotType);
        stream.Write(inventoryItem.SlotNumber);
        stream.Write((byte)mateItem.SlotType);
        stream.Write(mateItem.SlotNumber);
        stream.Write(success);
        return stream;
    }
}
