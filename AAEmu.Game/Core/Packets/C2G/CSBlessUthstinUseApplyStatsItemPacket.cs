using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 3.5 capture 2026-07-25: u64 item instance id followed by five unparsed bytes.
/// </summary>
public class CSBlessUthstinUseApplyStatsItemPacket() : GamePacket(CSOffsets.CSBlessUthstinUseApplyStatsItemPacket, 5)
{
    public ulong ItemInstanceId { get; private set; }

    public override void Read(PacketStream stream)
    {
        ItemInstanceId = stream.ReadUInt64();
        for (var i = 0; i < 5; i++)
            stream.ReadByte();

        if (CharacterBlessUthstin.Enabled)
            Connection.ActiveChar?.BlessUthstin?.TryUseApplyItem(ItemInstanceId);
    }
}
