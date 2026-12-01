using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Network;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;

using RuntimeInstantGame = AAEmu.Game.Models.Game.InstantGame.InstantGame;

namespace AAEmu.UnitTests.Game.Models.Game.InstantGame;

[NotInParallel]
public class InstantGameEntryTests
{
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
}
