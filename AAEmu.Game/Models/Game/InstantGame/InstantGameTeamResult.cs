using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game.InstantGame.Static;

namespace AAEmu.Game.Models.Game.InstantGame;

public class InstantGameTeamResult(VictoryState state, uint factionId) : PacketMarshaler
{
    public VictoryState State { get; set; } = state;
    public uint FactionId { get; set; } = factionId;
    public int RoundWins { get; set; }

    public int Score
    {
        get
        {
            var score = 0;
            foreach (var member in Members)
                score += member.Score;
            return score;
        }
    }

    public short TotalKills
    {
        get
        {
            var kills = 0;
            foreach (var member in Members)
                kills += member.Kills;
            return (short)kills;
        }
    }

    public short TotalDeaths
    {
        get
        {
            var deaths = 0;
            foreach (var member in Members)
                deaths += member.Deaths;
            return (short)deaths;
        }
    }

    public List<InstantGameTeamMember> Members { get; set; } = [];

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write((byte)State);
        stream.Write(FactionId);
        stream.Write(Score);
        stream.Write(TotalKills);
        stream.Write(TotalDeaths);
        stream.Write((byte)Members.Count);
        foreach (var member in Members)
        {
            stream.Write(member);
        }

        return stream;
    }
}
