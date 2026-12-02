using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class InstantGamePacketWireFormatTests
{
    [Test]
    public async Task ArenaVisitPacketsMatchCapturedLoginChangeAndDailyReset()
    {
        var visit = new VisitCountItem { ZoneId = 302, Data = 13, Count = 2 };
        var snapshot = new SCInstanceVisitCountsPacket(visit);
        var change = new SCInstanceVisitCountChangePacket(visit);
        var reset = new SCDailyResetInstanceVisitsPacket();

        await Assert.That(snapshot.TypeId).IsEqualTo((ushort)0x007);
        await Assert.That(change.TypeId).IsEqualTo((ushort)0x1FB);
        await Assert.That(reset.TypeId).IsEqualTo((ushort)0x0F9);
        await Assert.That(Convert.ToHexString(snapshot.Write(new PacketStream()).GetBytes()))
            .IsEqualTo("010000002E0100000D00000002000000");
        await Assert.That(Convert.ToHexString(change.Write(new PacketStream()).GetBytes()))
            .IsEqualTo("2E0100000D00000002000000");
        await Assert.That(Convert.ToHexString(reset.Write(new PacketStream()).GetBytes())).IsEqualTo("03");
    }

    [Test]
    public async Task ArenaRewardNotificationUsesCapturedMailTypeAndUnreadStatus()
    {
        var mail = new BaseMail
        {
            Id = 53332272,
            MailType = MailType.BattlefieldReward,
            Title = "title",
            ReceiverName = "Participant",
            Header = { SenderName = ".battlefieldreward", Status = MailStatus.Unread, Attachments = 1 }
        };
        var packet = new SCGotMailPacket(mail.Header, new CountUnreadMail(), false);
        var stream = new PacketStream(packet.Write(new PacketStream()).GetBytes());

        await Assert.That(stream.ReadInt64()).IsEqualTo(mail.Id);
        await Assert.That(stream.ReadByte()).IsEqualTo((byte)45);
        await Assert.That(stream.ReadByte()).IsEqualTo((byte)1);
        await Assert.That(stream.ReadString()).IsEqualTo("title");
        await Assert.That(stream.ReadString()).IsEqualTo(".battlefieldreward");
        await Assert.That(stream.ReadByte()).IsEqualTo((byte)1);
    }

    [Test]
    [Arguments(true, "2E0100002E01000000C27E000001")]
    [Arguments(false, "2E0100002E01000000C27E000000")]
    public async Task KillstreakSkillAvailability_MatchesTheCapturedSlotZeroNotice(bool enabled, string expected)
    {
        var packet = new SCInstantGameKillstreakPacket(new ZoneInstanceId(302, 302), 0, 32450, enabled);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo(expected);
    }

    [Test]
    public async Task KillstreakReset_WritesOnlyTheMatchIdentifiers()
    {
        var packet = new SCInstantGameKillstreakResetPacket(new ZoneInstanceId(302, 302));
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E0100002E010000");
    }

    [Test]
    public async Task Applied_WritesMatchBeforeResult()
    {
        var packet = new SCAppliedToInstantGamePacket(7, InstantCorps.Any);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("0700000002000000");
    }

    [Test]
    public async Task JoinRequest_ReadsTheQualifiedIdWithoutAnAcceptByte()
    {
        var character = new Character(null);
        var packet = new CSJoinInstantGamePacket { Connection = new GameConnection(null) { ActiveChar = character } };
        var body = new PacketStream(Convert.FromHexString("3169C8002E0100000000000000"));

        packet.Read(body);

        await Assert.That(body.Pos).IsEqualTo(8);
    }

    [Test]
    public async Task PickBuffRequest_ReadsBuffAndQualifiedId()
    {
        var packet = new CSPickBuffInstantGamePacket();
        var body = new PacketStream(Convert.FromHexString("474000003169C8002E01000000000000"));

        packet.Read(body);

        await Assert.That(body.Pos).IsEqualTo(12);
    }

    [Test]
    public async Task PickBuffRequest_LeavesAnIncompleteBodyUnread()
    {
        var packet = new CSPickBuffInstantGamePacket();
        var body = new PacketStream(Convert.FromHexString("474000003169C8002E0100"));

        packet.Read(body);

        await Assert.That(body.Pos).IsEqualTo(0);
    }

    [Test]
    public async Task Joined_WritesOnlyInstanceRuleSetAndCorps()
    {
        var packet = new SCInstantGameJoinedPacket(new ZoneInstanceId(302, 304), InstantCorps.Corps2, new GameRuleSet { Id = 30 });
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E010000300100001E00000001");
    }

    [Test]
    public async Task Start_WritesDelayAndFirstRoundAfterTheTwoTimestamps()
    {
        var packet = new SCInstantGameStartPacket(new ZoneInstanceId(302, 302), 13162832, 13142832);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E0100002E010000308BC80050D9C800D007000001000000");
    }

    [Test]
    public async Task Ready_WritesTheArenaInstance()
    {
        var packet = new SCInstantGameReadyPacket(new ZoneInstanceId(302, 304));
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x1F3);
        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E01000030010000");
    }

    [Test]
    public async Task End_WritesSoloArenaScoreboardWithTwoTeamsAndMembersSortedById()
    {
        var winner = new InstantGameTeamResult(VictoryState.Win, 159) { RoundWins = 2 };
        winner.Members.Add(new InstantGameTeamMember
        {
            Character = new Character(null) { Id = 91456, Name = "Winner" }, Kills = 2,
            Score = 4050, Bonus = 50
        });
        var loser = new InstantGameTeamResult(VictoryState.Lose, 160);
        loser.Members.Add(new InstantGameTeamMember
        {
            Character = new Character(null) { Id = 46280, Name = "Loser" }, Deaths = 2,
            Score = 3950, Bonus = -50
        });

        var packet = new SCInstantGameEndPacket(new ZoneInstanceId(302, 302),
            BattlefieldEndingReason.AchievementRoundWinCount, winner, loser, CreateSoloRules());
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(body.Length).IsEqualTo(111);
        await Assert.That(Convert.ToHexString(body)).IsEqualTo(
            "2E0100002E01000001620062005E000000060002000000" +
            "020000000002000000020100000000000002000002000000" +
            "01C8B400006E0F0000CEFFFFFF000000005A0000001000000000000000020001" +
            "0040650100D20F00003200000000000000DC0000000700000002000000000002");
    }

    [Test]
    [Arguments(BattlefieldEndingReason.AchievementRoundWinCount, 150u, 5u, 90u, 16u)]
    [Arguments(BattlefieldEndingReason.TimeoverCompareRoundWinCount, 0u, 0u, 0u, 0u)]
    public async Task End_WritesObservedAchievementsForASplitMatch(BattlefieldEndingReason reason,
        uint winnerPoints, uint winnerFlags, uint loserPoints, uint loserFlags)
    {
        var winner = new InstantGameTeamResult(VictoryState.Win, 159) { RoundWins = 2 };
        winner.Members.Add(new InstantGameTeamMember { Character = new Character(null) { Id = 1 }, Kills = 2, Deaths = 1 });
        var loser = new InstantGameTeamResult(VictoryState.Lose, 160) { RoundWins = 1 };
        loser.Members.Add(new InstantGameTeamMember { Character = new Character(null) { Id = 2 }, Kills = 1, Deaths = 2 });
        var packet = new SCInstantGameEndPacket(new ZoneInstanceId(302, 302), reason, winner, loser, CreateSoloRules());
        var body = packet.Write(new PacketStream());

        body.Pos = 64;
        await Assert.That((body.ReadUInt32(), body.ReadUInt32())).IsEqualTo((winnerPoints, winnerFlags));
        body.Pos = 96;
        await Assert.That((body.ReadUInt32(), body.ReadUInt32())).IsEqualTo((loserPoints, loserFlags));
    }

    private static GameRuleSet CreateSoloRules() => new()
    {
        Mode = 1,
        CorpsSize = 1,
        RoundWinAllKillCorps = true,
        PlayRoundCount = 3,
        VictoryRoundWinCount = 2,
        BonusWinner = 150,
        BonusLoser = 90,
        BonusNoDeath = 70
    };

    [Test]
    public async Task RoundResult_WritesRoundWinnerTotalsAndCompletedRound()
    {
        var packet = new SCInstantGameRoundResultPacket(new ZoneInstanceId(302, 301),
            BattlefieldEndingReason.AchievementAllKillCorps, InstantCorps.Corps2, 0, 1, 1);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E0100002D0100000901000000000100000001000000");
    }

    [Test]
    public async Task UpdateTime_WritesNextRoundWithEqualTimestamps()
    {
        var packet = new SCInstantGameUpdateTimePacket(new ZoneInstanceId(302, 301), 143383555, 2);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E0100002D01000003DC8B0803DC8B0802000000");
    }

    [Test]
    public async Task Kill_WritesSoloArenaParticipantRecords()
    {
        var killer = new Character(null) { Id = 5780, Name = "Forum" };
        var victim = new Character(null) { Id = 46280, Name = "Dreamdrago" };
        var packet = new SCInstantGameKillPacket(new ZoneInstanceId(302, 301), killer, victim,
            InstantCorps.Corps2, InstantCorps.Corps1, 1, 1, 1, soloRounds: true);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo(
            "2E0100002D010000012F002F002B0000009416000001000500466F72756D0100000001000000C8B4000000000A00447265616D647261676F01000000");
    }

    [Test]
    public async Task SoloArenaDeath_WritesBothTimersAndRoundFields()
    {
        var killer = new Character(null) { ObjId = 105268, Name = "Dreamdrago" };
        var packet = SCUnitDeathPacket.ForArenaRound(105487, killer, 425_000, firstRound: true, InstantCorps.Corps1);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo(
            "0F9C0103287C0600287C06000000000000349B010101000100000A00447265616D647261676F");
    }
}
