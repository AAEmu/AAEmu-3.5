using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>3.5 serializer: bApply, skillType, incStatsKind, decStatsKind, incStatsPoint, decStatsPoint.</summary>
public class CSBlessUthstinApplyStatsPacket() : GamePacket(CSOffsets.CSBlessUthstinApplyStatsPacket, 5)
{
    public bool Apply { get; private set; }
    public int SkillType { get; private set; }
    public int IncStatsKind { get; private set; }
    public int DecStatsKind { get; private set; }
    public int IncStatsPoint { get; private set; }
    public int DecStatsPoint { get; private set; }

    public override void Read(PacketStream stream)
    {
        Apply = stream.ReadBoolean();
        SkillType = stream.ReadInt32();
        IncStatsKind = stream.ReadInt32();
        DecStatsKind = stream.ReadInt32();
        IncStatsPoint = stream.ReadInt32();
        DecStatsPoint = stream.ReadInt32();
        // 3.5 capture 2026-07-25 carries two additional u32 fields after the points.
        stream.ReadInt32();
        stream.ReadInt32();

        if (CharacterBlessUthstin.Enabled)
            Connection.ActiveChar?.BlessUthstin?.TryConfirm(Apply, SkillType, IncStatsKind, DecStatsKind,
                IncStatsPoint, DecStatsPoint);
    }
}
