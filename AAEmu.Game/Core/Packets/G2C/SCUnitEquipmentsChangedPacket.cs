using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCUnitEquipmentsChangedPacket : GamePacket
{
    private readonly uint _objectId;
    private readonly (byte slot, Item item)[] _items;

    public SCUnitEquipmentsChangedPacket(uint objectId, (byte slot, Item item)[] items) : base(SCOffsets.SCUnitEquipmentsChangedPacket, 5)
    {
        _objectId = objectId;
        _items = items;
    }

    public SCUnitEquipmentsChangedPacket(uint objectId, byte slot, Item item) : base(SCOffsets.SCUnitEquipmentsChangedPacket, 5)
    {
        _objectId = objectId;
        _items = [(slot, item)];
    }

    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(_objectId);
        stream.Write((byte)_items.Length); // TODO max 28
        var flags = 0u;
        for (var i = 0; i < _items.Length; i++)
        {
            var (slot, item) = _items[i];
            stream.Write(slot);
            if (item == null)
                stream.Write(0u);
            else
                stream.Write(item);

            if (item?.Template is EquipItemTemplate { ItemRndAttrCategoryId: > 0, RndAttrUnitModifierLifetime: 0 })
                flags |= 1u << i;
        }

        stream.Write(flags);
        return stream;
    }
}
