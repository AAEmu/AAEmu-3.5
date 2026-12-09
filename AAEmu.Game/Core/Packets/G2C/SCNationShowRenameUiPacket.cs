using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x28C: opens the nation rename dialog (empty body; the 3.5 serializer is a no-op).</summary>
public class SCNationShowRenameUiPacket() : GamePacket(SCOffsets.SCNationShowRenameUiPacket, 5)
{
    public override PacketStream Write(PacketStream stream) => stream;
}
