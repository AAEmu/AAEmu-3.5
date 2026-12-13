using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 3.5 guild assignment board update: three u32 ids, state and initial-load flag.
/// Layout confirmed by the 2026-02-16 AAC capture (opcode 0x1A5).
/// </summary>
public class SCTodayAssignmentChangedPacket(uint stepId, uint groupId, uint questId, byte state, byte initial)
    : GamePacket(SCOffsets.SCTodayAssignmentChangedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(stepId);
        stream.Write(groupId);
        stream.Write(questId);
        stream.Write(state);
        stream.Write(initial);
        return stream;
    }
}
