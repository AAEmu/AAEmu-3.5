using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент применяет «скальпель Утстина» (предмет 8001353).</summary>
public class CSUseBlessUthstinInitStatsPacket() : GamePacket(CSOffsets.CSUseBlessUthstinInitStatsPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        if (CharacterBlessUthstin.Enabled)
            Connection.ActiveChar?.BlessUthstin?.TryUseInit();
    }
}
