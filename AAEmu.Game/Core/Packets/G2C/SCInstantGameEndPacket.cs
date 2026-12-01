using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCInstantGameEndPacket(
    ZoneInstanceId zoneInstanceId,
    BattlefieldEndingReason battlefieldEndingReason,
    InstantGameTeamResult corps1Result,
    InstantGameTeamResult corps2Result,
    GameRuleSet rules)
    : GamePacket(SCOffsets.SCInstantGameEndPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneInstanceId);
        if (rules.UsesSoloRounds)
            return WriteSoloResult(stream);

        stream.Write((byte)battlefieldEndingReason);
        stream.Write(corps1Result);
        stream.Write(corps2Result);

        return stream;
    }

    private PacketStream WriteSoloResult(PacketStream stream)
    {
        var body = new PacketStream();
        body.Write((ushort)battlefieldEndingReason);
        body.Write(2);
        WriteTeam(corps1Result);
        WriteTeam(corps2Result);

        var members = new List<(InstantCorps Corps, InstantGameTeamMember Member)>();
        foreach (var member in corps1Result.Members)
            members.Add((InstantCorps.Corps1, member));
        foreach (var member in corps2Result.Members)
            members.Add((InstantCorps.Corps2, member));
        members.Sort(static (left, right) => left.Member.Character.Id.CompareTo(right.Member.Character.Id));
        body.Write(members.Count);
        foreach (var (corps, member) in members)
        {
            var state = corps == InstantCorps.Corps1 ? corps1Result.State : corps2Result.State;
            var (points, flags) = GetSoloAchievement(state, member.Deaths);
            body.Write((byte)corps);
            body.Write(member.Character.Id);
            body.Write(member.Score);
            body.Write(member.Bonus);
            body.Write(member.BonusSet);
            body.Write(points);
            body.Write(flags);
            body.Write(member.Kills);
            body.Write(member.Assists);
            body.Write(member.Deaths);
            body.Write((byte)state);
        }
        return InstantGamePacketPayload.WriteModeOne(stream, body);

        void WriteTeam(InstantGameTeamResult team)
        {
            body.Write((uint)team.State);
            body.Write((byte)0);
            body.Write(team.TotalKills);
            body.Write(team.TotalDeaths);
            body.Write((byte)team.RoundWins);
        }
    }

    private (uint Points, uint Flags) GetSoloAchievement(VictoryState state, ushort deaths)
    {
        if (battlefieldEndingReason != BattlefieldEndingReason.AchievementRoundWinCount)
            return default;

        // These flag combinations were observed in the AAC solo round results.
        return state switch
        {
            VictoryState.Win when deaths == 0 => (rules.BonusWinner + rules.BonusNoDeath, 0x07u),
            VictoryState.Win => (rules.BonusWinner, 0x05u),
            VictoryState.Lose => (rules.BonusLoser, 0x10u),
            _ => default
        };
    }
}
