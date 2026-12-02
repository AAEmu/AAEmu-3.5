using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Network;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;

using RuntimeInstantGame = AAEmu.Game.Models.Game.InstantGame.InstantGame;

namespace AAEmu.UnitTests.Game.Models.Game.InstantGame;

[NotInParallel]
public class InstantGameEntryTests
{
    [Test]
    [Arguments(7u, true)]
    [Arguments(13u, true)]
    [Arguments(11u, false)]
    public async Task OnlyCurrentSoloParticipantsGetOneVisitWhenTheOpeningCountdownEnds(uint field, bool tracked)
    {
        var participant = QueueCharacter(81);
        var departed = QueueCharacter(82);
        var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
        var team = new InstantGameTeamResult(VictoryState.Lose, 1);
        SetField(game, "_battlefield", new Battlefield
        {
            Id = field, ZoneKey = 302,
            RuleSet = new GameRuleSet { Mode = 1, CorpsSize = 1, RoundWinAllKillCorps = true, PlayRoundCount = 3, VictoryRoundWinCount = 2 }
        });
        SetField(game, "_players", new List<Character> { participant });
        SetField(game, "_members", new Dictionary<Character, InstantGameTeamMember>
        {
            [participant] = new() { Character = participant, Corps = team },
            [departed] = new() { Character = departed, Corps = team }
        });
        SetField(game, "_round", 1);
        SetField(game, "_roundOpensAt", long.MaxValue);
        participant.CurrentInstantGame = game;
        var open = typeof(RuntimeInstantGame).GetMethod("OpenFirstRound", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await Assert.That(((List<Character>)open.Invoke(game, null)!).Count).IsEqualTo(0);

        SetField(game, "_roundOpensAt", long.MinValue);
        var visitors = (List<Character>)open.Invoke(game, null)!;
        await Assert.That(visitors.Count).IsEqualTo(tracked ? 1 : 0);
        if (tracked)
            await Assert.That(visitors[0]).IsSameReferenceAs(participant);
        await Assert.That(((List<Character>)open.Invoke(game, null)!).Count).IsEqualTo(0);
    }

    [Test]
    public async Task LoginVisitSnapshotSeparatesFieldsAndOnlyShowsTheCurrentDay()
    {
        var character = new Character(null);
        var now = new DateTime(2026, 12, 2, 23, 59, 0, DateTimeKind.Utc);
        await Assert.That(character.GetArenaVisitCounts(now).Length).IsEqualTo(0);
        character.LoadArenaVisitSnapshot(now.Date,
        [
            new VisitCountItem { ZoneId = 302, Data = 13, Count = 2 },
            new VisitCountItem { ZoneId = 302, Data = 7, Count = 1 }
        ]);

        var visits = character.GetArenaVisitCounts(now);
        await Assert.That(visits.Length).IsEqualTo(2);
        await Assert.That(Array.Find(visits, item => item.Data == 13)!.Count).IsEqualTo(2);
        await Assert.That(Array.Find(visits, item => item.Data == 7)!.Count).IsEqualTo(1);

        var midnight = now.AddMinutes(1);
        await Assert.That(character.GetArenaVisitCounts(midnight).Length).IsEqualTo(0);
        character.ResetArenaVisits(midnight);
        await Assert.That(character.GetArenaVisitCounts(now).Length).IsEqualTo(0);
    }

    [Test]
    public async Task DisconnectRemovesTheQueuedSessionFromEveryField()
    {
        var lobby = new InstantGameManager();
        var oldSession = QueueCharacter(1);
        var newSession = QueueCharacter(1);
        var (dataField, previousData) = InstallBattlefields(new Battlefield { Id = 7 }, new Battlefield { Id = 13 });
        try
        {
            lobby.ApplyToBattlefield(7, InstantCorps.Any, oldSession);
            lobby.ApplyToBattlefield(13, InstantCorps.Any, oldSession);
            await Assert.That(QueueCount(lobby, 7)).IsEqualTo(1);
            await Assert.That(QueueCount(lobby, 13)).IsEqualTo(1);

            SetField(oldSession, "_isOnline", false);
            oldSession.Events.OnDisconnect(this, new OnDisconnectArgs { Player = oldSession });
            lobby.ApplyToBattlefield(13, InstantCorps.Any, newSession);

            await Assert.That(QueueCount(lobby, 7)).IsEqualTo(0);
            await Assert.That(QueueCount(lobby, 13)).IsEqualTo(1);
        }
        finally
        {
            dataField.SetValue(null, previousData);
        }
    }

    [Test]
    public async Task AnInvitedOpponentCanBeReplacedInTheSameUnstartedMatch()
    {
        var lobby = new InstantGameManager();
        var waiting = QueueCharacter(1);
        var disconnected = QueueCharacter(2);
        var replacement = QueueCharacter(2);
        var battlefield = new Battlefield { Id = 13, RuleSet = new GameRuleSet { Id = 30, CorpsSize = 1 } };
        var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
        SetField(game, "_battlefield", battlefield);
        SetField(game, "_zoneInstanceId", new ZoneInstanceId(302, 100));
        SetField(game, "_members", new Dictionary<Character, InstantGameTeamMember>());
        SetField(game, "_players", new List<Character>());
        SetField(game, "_characterCorps", new Dictionary<Character, InstantCorps>());
        var games = (List<RuntimeInstantGame>)typeof(InstantGameManager)
            .GetField("_instantGames", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lobby)!;
        games.Add(game);
        var (dataField, previousData) = InstallBattlefields(battlefield);
        try
        {
            game.AddPlayer(waiting, InstantCorps.Corps1);
            game.AddPlayer(disconnected, InstantCorps.Corps2);
            SetField(disconnected, "_isOnline", false);
            disconnected.Events.OnDisconnect(this, new OnDisconnectArgs { Player = disconnected });
            lobby.ApplyToBattlefield(13, InstantCorps.Any, replacement);

            lobby.BattlefieldTick(TimeSpan.FromSeconds(15));

            await Assert.That(replacement.CurrentInstantGame).IsSameReferenceAs(game);
            await Assert.That(waiting.CurrentInstantGame).IsSameReferenceAs(game);
            await Assert.That(game.IsFull).IsTrue();
        }
        finally
        {
            dataField.SetValue(null, previousData);
        }
    }

    [Test]
    public async Task RepeatedEnteredPacketRegistersTheParticipantOnce()
    {
        const FactionsEnum factionId = FactionsEnum.RedTeam;
        var character = new Character(null) { Faction = new SystemFaction { Id = factionId } };
        var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
        var members = new Dictionary<Character, InstantGameTeamMember>();
        var team = new InstantGameTeamResult(VictoryState.Lose, (uint)factionId);
        SetField(game, "_members", members);
        SetField(game, "_characterCorps", new Dictionary<Character, InstantCorps> { [character] = InstantCorps.Corps1 });
        SetField(game, "_corps1Result", team);
        SetField(game, "_zoneInstanceId", new ZoneInstanceId(302, 100));
        SetField(game, "_battlefield", new Battlefield
        {
            Id = 13, ZoneKey = 302, RuleSet = new GameRuleSet { Id = 30, CorpsSize = 1, Corps1FactionId = (uint)factionId }
        });
        character.CurrentInstantGame = game;
        var connection = new GameConnection(null) { ActiveChar = character };

        for (var i = 0; i < 2; i++)
        {
            var packet = new CSEnteredInstantGameWorldPacket { Connection = connection };
            packet.Read(new PacketStream(new byte[8]));
        }

        await Assert.That(members.Count).IsEqualTo(1);
        await Assert.That(team.Members.Count).IsEqualTo(1);

    }

    [Test]
    public async Task OnlyAnActiveArenaParticipantCanUseTheOpeningSkillOncePerRoundAndCooldown()
    {
        const uint skillId = 32450;
        var character = QueueCharacter(1);
        character.ObjId = 42;
        character.Hp = 1;
        var arena = new WorldInstance(new WorldTemplate(), 0, true, 100);
        var manager = new WorldManager(null, null, null, null, null);
        SetField(manager, "_worlds", new ConcurrentDictionary<uint, WorldInstance> { [100] = arena });
        var (worldField, previousWorld) = InstallSingleton(manager);
        try
        {
            character.ParentWorld = arena;
            var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
            SetField(game, "_world", arena);
            SetField(game, "_battlefield", new Battlefield
            {
                RuleSet = new GameRuleSet
                {
                    CorpsSize = 1, Mode = 1, RoundWinAllKillCorps = true, PlayRoundCount = 3,
                    VictoryRoundWinCount = 2, OpeningKillstreakSkillId = skillId
                }
            });
            var member = new InstantGameTeamMember { Character = character };
            SetField(game, "_members", new Dictionary<Character, InstantGameTeamMember> { [character] = member });
            SetField(game, "_round", 1);

            var authority = new SkillAuthority(new SkillAuthorityGameData());
            var caster = new SkillCasterUnit(character.ObjId);
            var target = new SkillCastUnitTarget(43);
            var skill = new SkillTemplate { Id = skillId };
            SkillResult Check() => authority.Check(character, caster, target, skill);

            await Assert.That(Check()).IsEqualTo(SkillResult.InvalidSkill);
            character.CurrentInstantGame = game;
            SetField(game, "_roundOpensAt", long.MaxValue);
            await Assert.That(Check()).IsEqualTo(SkillResult.InvalidSkill);

            SetField(game, "_roundOpensAt", long.MinValue);
            await Assert.That(Check()).IsEqualTo(SkillResult.Success);
            member.OpeningSkillUsedRound = 1;
            await Assert.That(Check()).IsEqualTo(SkillResult.CooldownTime);

            SetField(game, "_round", 2);
            SetField(game, "_restoringRound", true);
            await Assert.That(Check()).IsEqualTo(SkillResult.InvalidSkill);
            SetField(game, "_restoringRound", false);
            character.Cooldowns.AddCooldown(skillId, 300_000);
            await Assert.That(Check()).IsEqualTo(SkillResult.CooldownTime);
            character.Cooldowns.RemoveCooldown(skillId);
            await Assert.That(Check()).IsEqualTo(SkillResult.Success);

            SetField(game, "_resultsSent", true);
            await Assert.That(Check()).IsEqualTo(SkillResult.InvalidSkill);
            character.CurrentInstantGame = null;
            await Assert.That(Check()).IsEqualTo(SkillResult.InvalidSkill);
        }
        finally
        {
            worldField.SetValue(null, previousWorld);
        }
    }

    [Test]
    public async Task JoiningMakesTheCharacterResolvableOnlyInTheArenaWorld()
    {
        var source = new WorldInstance(new WorldTemplate(), 0, true, 0);
        var arena = new WorldInstance(new WorldTemplate(), 0, true, 100);
        var manager = new WorldManager(null, null, null, null, null);
        SetField(manager, "_worlds", new ConcurrentDictionary<uint, WorldInstance> { [0] = source, [100] = arena });
        var (worldField, previousWorld) = InstallSingleton(manager);
        var (positionField, previousPosition) = InstallSingleton(new SusManager(manager));
        try
        {
            var character = new Character(null) { ObjId = 42, ParentWorld = source };
            source.AddObject(character);
            var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
            SetField(game, "_members", new Dictionary<Character, InstantGameTeamMember>());
            SetField(game, "_characterCorps", new Dictionary<Character, InstantCorps> { [character] = InstantCorps.Corps1 });
            SetField(game, "_world", arena);
            SetField(game, "_battlefield", new Battlefield
            {
                Id = 13, Spawns = new BattlefieldSpawns { Corps1Spawn = new Point(2, 3, 4) }
            });

            game.PlayerInviteResponse(character, true, 1);
            game.PlayerInviteResponse(character, true, 1);

            await Assert.That(arena.GetUnit(character.ObjId)).IsSameReferenceAs(character);
            await Assert.That(source.GetUnit(character.ObjId)).IsNull();
            await Assert.That(character.MainWorldPosition.InstanceId).IsEqualTo(0u);
        }
        finally
        {
            positionField.SetValue(null, previousPosition);
            worldField.SetValue(null, previousWorld);
        }
    }

    [Test]
    public async Task DisconnectedParticipantIsRemovedFromTheArenaAndItsTeam()
    {
        const FactionsEnum factionId = FactionsEnum.RedTeam;
        var faction = new SystemFaction { Id = factionId };
        var character = new Character(null) { Faction = faction, FactionName = "Original" };
        var game = (RuntimeInstantGame)RuntimeHelpers.GetUninitializedObject(typeof(RuntimeInstantGame));
        var members = new Dictionary<Character, InstantGameTeamMember>();
        var players = new List<Character>();
        var team = new InstantGameTeamResult(VictoryState.Lose, (uint)factionId);
        SetField(game, "_players", players);
        SetField(game, "_members", members);
        SetField(game, "_characterCorps", new Dictionary<Character, InstantCorps>());
        SetField(game, "_corps1Result", team);
        SetField(game, "_zoneInstanceId", new ZoneInstanceId(302, 100));
        SetField(game, "_battlefield", new Battlefield
        {
            Id = 13, ZoneKey = 302, RuleSet = new GameRuleSet { Id = 30, CorpsSize = 1, Corps1FactionId = (uint)factionId }
        });

        game.AddPlayer(character, InstantCorps.Corps1);
        game.OnEnterWorld(character, 1);
        character.Faction = new SystemFaction { Id = FactionsEnum.BlueTeam };
        character.FactionName = "Arena";
        character.Events.OnDisconnect(this, new OnDisconnectArgs { Player = character });

        await Assert.That(character.CurrentInstantGame).IsNull();
        await Assert.That(players.Count).IsEqualTo(0);
        await Assert.That(members.Count).IsEqualTo(0);
        await Assert.That(team.Members.Count).IsEqualTo(0);
        await Assert.That(character.Faction).IsSameReferenceAs(faction);
        await Assert.That(character.FactionName).IsEqualTo("Original");
    }

    private static (FieldInfo Field, object Previous) InstallSingleton<T>(T instance) where T : class
    {
        var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, instance);
        return (field, previous);
    }

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static Character QueueCharacter(uint id)
    {
        var character = new Character(null) { Id = id };
        SetField(character, "_isOnline", true);
        return character;
    }

    private static int QueueCount(InstantGameManager lobby, uint field)
    {
        var queues = (IDictionary)typeof(InstantGameManager)
            .GetField("_matchmakingQueue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lobby)!;
        return (queues[field] as ICollection)?.Count ?? 0;
    }

    private static (FieldInfo Field, object Previous) InstallBattlefields(params Battlefield[] fields)
    {
        var data = new BattlefieldGameData();
        var battlefields = new Dictionary<uint, Battlefield>();
        foreach (var field in fields)
            battlefields.Add(field.Id, field);
        SetField(data, "_battlefields", battlefields);
        return InstallSingleton(data);
    }
}
