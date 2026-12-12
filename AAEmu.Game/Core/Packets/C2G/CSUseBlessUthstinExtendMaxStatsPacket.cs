using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент расширяет лимит Утстина «весами» (предмет 8001352).</summary>
public class CSUseBlessUthstinExtendMaxStatsPacket() : GamePacket(CSOffsets.CSUseBlessUthstinExtendMaxStatsPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        if (CharacterBlessUthstin.Enabled)
            Connection.ActiveChar?.BlessUthstin?.TryUseExtend();
    }
}
