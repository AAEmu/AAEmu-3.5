using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.Units.Static;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCUnitDeathPacket(uint objId, KillReason killReason, Unit killer = null,
    uint resurrectionWaitingTime = 15_000, uint autoResurrectionWaitingTime = 75_000,
    int lostExp = 0, byte deathDurabilityLossRatio = 0)
    : GamePacket(SCOffsets.SCUnitDeathPacket, 5)
{
    private InstantCorps? ArenaKillerCorps { get; init; }
    private bool FirstRound { get; init; }

    internal static SCUnitDeathPacket ForArenaRound(uint victimId, Unit killer, uint waitMs, bool firstRound,
        InstantCorps killerCorps) =>
        new(victimId, KillReason.PvpBattleField, killer, waitMs, waitMs)
        {
            ArenaKillerCorps = killerCorps,
            FirstRound = firstRound
        };

    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(objId);
        stream.Write((byte)killReason);
        stream.Write(resurrectionWaitingTime);
        stream.Write(autoResurrectionWaitingTime);
        stream.Write(lostExp);
        stream.Write(deathDurabilityLossRatio);
        stream.WriteBc(killer?.ObjId ?? 0);
        if (killer is { ObjId: > 0 })
        {
            stream.Write((byte)(ArenaKillerCorps.HasValue ? 1 : 0)); // GameType
            stream.Write((ushort)(ArenaKillerCorps.HasValue ? 1 : 0)); // Kill streak
            stream.Write(FirstRound);
            stream.Write((byte)0); // param2
            stream.Write((byte)ArenaKillerCorps.GetValueOrDefault(InstantCorps.Corps1));
            stream.Write(killer.Name);
        }

        return stream;
    }
}
