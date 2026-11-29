using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Items;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSSwapItemsPacket() : GamePacket(CSOffsets.CSSwapItemsPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var fromItemId = stream.ReadUInt64();
        var toItemId = stream.ReadUInt64();

        var fromSlotType = (SlotType)stream.ReadByte();
        var fromSlot = stream.ReadByte();

        var toSlotType = (SlotType)stream.ReadByte();
        var toSlot = stream.ReadByte();

        var character = Connection.ActiveChar;
        if (character.Inventory.SplitOrMoveItem(Models.Game.Items.Actions.ItemTaskType.SwapItems, fromItemId, fromSlotType, fromSlot, toItemId, toSlotType, toSlot))
            return;

        if (fromSlotType == SlotType.Inventory && toSlotType == SlotType.Bank)
            character.SendErrorMessage(ErrorMessageType.InternalError, ErrorMessageType.NoErrorMessage, 0, false);
        else
            character.SendErrorMessage(ErrorMessageType.InvalidSlot);
    }
}
