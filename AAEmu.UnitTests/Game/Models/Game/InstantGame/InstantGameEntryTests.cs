using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Network;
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
        SetField("_members", members);
        SetField("_characterCorps", new Dictionary<Character, InstantCorps> { [character] = InstantCorps.Corps1 });
        SetField("_corps1Result", team);
        SetField("_zoneInstanceId", new ZoneInstanceId(302, 100));
        SetField("_battlefield", new Battlefield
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

        void SetField(string name, object value)
        {
            game.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(game, value);
        }
    }
}
