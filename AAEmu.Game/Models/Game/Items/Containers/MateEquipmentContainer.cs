using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Items.Containers;

public class MateEquipmentContainer : EquipmentContainer
{
    public MateEquipmentContainer(uint ownerId, SlotType containerType, bool createWithNewId, Unit parentUnit) : base(ownerId, containerType, createWithNewId, parentUnit)
    {
        // Fancy way of getting the last enum value + 1 for equipment slots
        ContainerSize = (int)Enum.GetValues<EquipmentItemSlot>().Max() + 1;
    }

    public override void OnEnterContainer(Item item, ItemContainer lastContainer, byte previousSlot)
    {
        base.OnEnterContainer(item, lastContainer, previousSlot); // base EquipmentContainer

        // Extra pockets for mates
        if (ParentUnit is not Units.Mate mate)
        {
            return;
        }

        var inventoryItem = new ItemAndLocation
        {
            Item = item,
            SlotType = lastContainer.ContainerType,
            SlotNumber = previousSlot,
        };
        var mateItem = new ItemAndLocation
        {
            Item = null,
            SlotType = ContainerType,
            SlotNumber = (byte)item.Slot,
        };
        Owner.SendPacket(new SCMateEquipmentChangedPacket(inventoryItem, mateItem, mate.TlId, Owner.Id, mate.Id, false, true));
    }

    public override void OnLeaveContainer(Item item, ItemContainer newContainer, byte previousSlot)
    {
        base.OnLeaveContainer(item, newContainer, previousSlot); // base EquipmentContainer

        // Extra pockets for mates
        if (ParentUnit is not Units.Mate mate)
        {
            return;
        }

        var inventoryItem = new ItemAndLocation
        {
            Item = null,
            SlotType = item.SlotType,
            SlotNumber = (byte)item.Slot,
        };
        var mateItem = new ItemAndLocation
        {
            Item = item,
            SlotType = ContainerType,
            SlotNumber = previousSlot,
        };
        Owner.SendPacket(new SCMateEquipmentChangedPacket(inventoryItem, mateItem, mate.TlId, Owner.Id, mate.Id, false, true));
    }
}
