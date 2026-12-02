using AAEmu.Commons.IO;
using AAEmu.Commons.Utils;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.DoodadObj;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.GameData;

public class BattlefieldGameDataTests
{
    [Test]
    public async Task DrillCampUsesArenaZoneAndCapturedNorthSpawn()
    {
        var battlefield = LoadBattlefields().GetBattlefield(7);
        var first = battlefield.Spawns.Corps1Spawn;
        var second = battlefield.Spawns.Corps2Spawn;

        await Assert.That(battlefield.RuleSet.Id).IsEqualTo(22u);
        await Assert.That((battlefield.RuleSet.BonusWinner, battlefield.RuleSet.BonusLoser, battlefield.RuleSet.BonusNoDeath))
            .IsEqualTo((150u, 90u, 70u));
        await Assert.That((first.ZoneId, first.X, first.Y, first.Z, first.RotationZ))
            .IsEqualTo((302u, 575.722473f, 612.203491f, 300.972992f, (sbyte)-64));
        await Assert.That((second.ZoneId, second.X, second.Y, second.Z))
            .IsEqualTo((302u, 576.601135f, 402.121735f, 303.864990f));
    }

    [Test]
    public async Task OnlyTheDrillCampSoloArenaHasOpeningBuffChoices()
    {
        var battlefields = LoadBattlefields();

        await Assert.That(battlefields.GetBattlefield(7).PickBuffIds.SetEquals(
            [16453u, 16454u, 16455u, 16456u, 16516u, 16517u, 16518u, 16519u])).IsTrue();
        await Assert.That(battlefields.GetBattlefield(13).PickBuffIds.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments(7u)]
    [Arguments(13u)]
    public async Task SoloArenaLoadsItsAuthoredGateOpening(uint fieldId)
    {
        var rules = LoadBattlefields().GetBattlefield(fieldId).RuleSet;

        await Assert.That(rules.OpeningDoodadPhases.Count).IsEqualTo(1);
        await Assert.That(rules.OpeningDoodadPhases.GetValueOrDefault(9472u)).IsEqualTo(26509);
    }

    [Test]
    public async Task ArenaGateSpawnsMatchBothCapturedPositions()
    {
        var path = Path.Combine(FileManager.AppPath, "Data", "Worlds", "instance_training_camp_1on1", "doodad_spawns.json");
        var loaded = JsonHelper.TryDeserializeObject(File.ReadAllText(path), out List<DoodadSpawner> spawners, out _);
        await Assert.That(loaded).IsTrue();

        var positions = new HashSet<(float X, float Y, float Z, float Yaw)>();
        var gateCount = 0;
        foreach (var spawner in spawners)
        {
            if (spawner.UnitId != 9472)
                continue;
            gateCount++;
            var position = spawner.Position;
            positions.Add((position.X, position.Y, position.Z, position.Yaw));
        }

        await Assert.That(gateCount).IsEqualTo(2);
        await Assert.That(positions.SetEquals(
            [(576.44921875f, 593.353515625f, 255.6758f, 180f), (576.44921875f, 417.671875f, 255.6758f, 0f)])).IsTrue();
    }

    [Test]
    [Arguments(7510u, 576.349609375f, 610.666015625f, 299.9727f, 180f)]
    [Arguments(7511u, 576.0625f, 401.15625f, 303.8652f, 0f)]
    public async Task ArenaRespawnGuardsUseTheirCapturedPosition(uint templateId, float x, float y, float z, float yaw)
    {
        var path = Path.Combine(FileManager.AppPath, "Data", "Worlds", "instance_training_camp_1on1", "doodad_spawns.json");
        var loaded = JsonHelper.TryDeserializeObject(File.ReadAllText(path), out List<DoodadSpawner> spawners, out _);
        await Assert.That(loaded).IsTrue();
        var guard = spawners.Single(spawner => spawner.UnitId == templateId);
        var position = guard.Position;
        await Assert.That((position.X, position.Y, position.Z, position.Yaw)).IsEqualTo((x, y, z, yaw));
    }

    [Test]
    public async Task LoadsTheRoundOpeningSkillFromTheRules()
    {
        var battlefields = LoadBattlefields();

        await Assert.That(battlefields.GetBattlefield(7).RuleSet.OpeningKillstreakSkillId).IsEqualTo(32450u);
        await Assert.That(battlefields.GetBattlefield(13).RuleSet.OpeningKillstreakSkillId).IsEqualTo(0u);
    }

    [Test]
    public async Task LoadsTheKillstreakResetEventFromTheRules()
    {
        var battlefields = LoadBattlefields();

        await Assert.That(battlefields.GetBattlefield(7).RuleSet.ResetKillstreakAfterRound).IsTrue();
        await Assert.That(battlefields.GetBattlefield(11).RuleSet.ResetKillstreakAfterRound).IsTrue();
        await Assert.That(battlefields.GetBattlefield(13).RuleSet.ResetKillstreakAfterRound).IsFalse();
    }

    [Test]
    public async Task SoloArenaParticipationRewardsUseTheSharedFirstPlaceItem()
    {
        var battlefields = LoadBattlefields();

        await Assert.That(battlefields.GetBattlefield(7).ParticipationRewardItemId).IsEqualTo(9001254u);
        await Assert.That(battlefields.GetBattlefield(13).ParticipationRewardItemId).IsEqualTo(9001254u);
        await Assert.That(battlefields.GetBattlefield(11).ParticipationRewardItemId).IsEqualTo(0u);
    }

    private static BattlefieldGameData LoadBattlefields()
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(FileManager.AppPath, "Data", "compact.sqlite3"),
            Mode = SqliteOpenMode.ReadOnly
        };
        using var compact = new SqliteConnection(settings.ConnectionString);
        compact.Open();
        var data = new BattlefieldGameData();
        data.Load(compact, null);
        return data;
    }

    [Test]
    public async Task SoloArenaLoadsBothCapturedSpawnPositions()
    {
        var battlefield = LoadBattlefields().GetBattlefield(13);
        await Assert.That(battlefield).IsNotNull();
        await Assert.That(battlefield.ZoneKey).IsEqualTo(302u);
        await Assert.That(battlefield.RuleSet.Id).IsEqualTo(30u);
        await Assert.That((battlefield.RuleSet.BonusWinner, battlefield.RuleSet.BonusLoser, battlefield.RuleSet.BonusNoDeath))
            .IsEqualTo((150u, 90u, 70u));
        await Assert.That(battlefield.RuleSet.CorpsSize).IsEqualTo(1u);
        await Assert.That(battlefield.RuleSet.UsesSoloRounds).IsTrue();
        await Assert.That(battlefield.RuleSet.PlayRoundCount).IsEqualTo(3);
        await Assert.That(battlefield.RuleSet.VictoryRoundWinCount).IsEqualTo(2);
        await Assert.That(battlefield.RuleSet.ResurrectionDelay).IsEqualTo(5);
        await Assert.That(battlefield.RuleSet.SoloDeathWaitMilliseconds(0)).IsEqualTo(425_000u);
        await Assert.That(battlefield.RuleSet.SoloDeathWaitMilliseconds(23_911)).IsEqualTo(401_089u);
        await Assert.That(battlefield.RuleSet.SoloDeathWaitMilliseconds(425_001)).IsEqualTo(0u);
        await Assert.That(battlefield.RuleSet.EndsSoloMatch(1, 1)).IsFalse();
        await Assert.That(battlefield.RuleSet.EndsSoloMatch(2, 1)).IsFalse();
        await Assert.That(battlefield.RuleSet.EndsSoloMatch(2, 2)).IsTrue();
        await Assert.That(battlefield.RuleSet.EndsSoloMatch(3, 2)).IsTrue();
        await Assert.That(battlefield.Spawns).IsNotNull();
        var first = battlefield.Spawns.Corps1Spawn;
        var second = battlefield.Spawns.Corps2Spawn;
        await Assert.That((first.ZoneId, first.X, first.Y, first.Z))
            .IsEqualTo((302u, 578.133728f, 610.751526f, 300.972992f));
        await Assert.That((second.ZoneId, second.X, second.Y, second.Z))
            .IsEqualTo((302u, 576.601135f, 402.121735f, 303.864990f));
    }
}
