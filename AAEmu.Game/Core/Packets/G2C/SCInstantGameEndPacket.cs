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
    bool soloRounds = false)
    : GamePacket(SCOffsets.SCInstantGameEndPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneInstanceId);
        if (soloRounds)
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
            body.Write((byte)corps);
            body.Write(member.Character.Id);
            body.Write(member.Score);
            body.Write(member.Bonus);
            body.Write(member.BonusSet);
            body.Write(0u); // Achievement points
            body.Write(0u); // Achievement flags
            body.Write(member.Kills);
            body.Write(member.Assists);
            body.Write(member.Deaths);
            body.Write((byte)(corps == InstantCorps.Corps1 ? corps1Result.State : corps2Result.State));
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
}
