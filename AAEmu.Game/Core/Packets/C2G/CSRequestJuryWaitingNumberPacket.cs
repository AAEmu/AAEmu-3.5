using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSRequestJuryWaitingNumberPacket() : GamePacket(CSOffsets.CSRequestJuryWaitingNumberPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        Connection.ActiveChar?.SendPacket(new SCJuryWaitingNumberPacket(Connection.ActiveChar.JuryPoint));
    }
}
