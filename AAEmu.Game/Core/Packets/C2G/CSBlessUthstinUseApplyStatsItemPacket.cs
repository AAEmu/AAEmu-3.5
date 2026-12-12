using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент использует предмет правила (8001318) и ждёт предложение счётчиков.</summary>
public class CSBlessUthstinUseApplyStatsItemPacket() : GamePacket(CSOffsets.CSBlessUthstinUseApplyStatsItemPacket, 5)
{
    public long ItemId { get; private set; }

    public override void Read(PacketStream stream)
    {
        ItemId = stream.ReadInt64();
        if (CharacterBlessUthstin.Enabled)
            Connection.ActiveChar?.BlessUthstin?.TryUseApplyItem(ItemId);
    }
}
