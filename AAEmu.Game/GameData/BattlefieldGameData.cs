using AAEmu.Commons.IO;
using AAEmu.Commons.Utils;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

namespace AAEmu.Game.GameData;

[GameData]
public class BattlefieldGameData : Singleton<BattlefieldGameData>, IGameDataLoader
{
    private Dictionary<uint, Battlefield> _battlefields;

    public Battlefield GetBattlefield(uint id)
    {
        return _battlefields.GetValueOrDefault(id);
    }

    public void Load(SqliteConnection connection, SqliteConnection connection2)
    {
        _battlefields = new Dictionary<uint, Battlefield>();

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT * FROM battle_fields";
            command.Prepare();
            using (var sqliteReader = command.ExecuteReader())
            using (var reader = new SQLiteWrapperReader(sqliteReader))
            {
                while (reader.Read())
                {
                    var bf = new Battlefield
                    {
                        Id = reader.GetUInt32("id"),
                        ZoneKey = reader.GetUInt32("zone_key")
                    };

                    _battlefields.Add(bf.Id, bf);
                }
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT rules.*, EXISTS(
                    SELECT 1
                    FROM game_rule_events events
                    WHERE events.rule_set_id = rules.id AND events.condition_id = 25 AND events.kind_id = 7
                ) AS reset_killstreak
                FROM game_rule_sets rules
                """;
            command.Prepare();
            using (var sqliteReader = command.ExecuteReader())
            using (var reader = new SQLiteWrapperReader(sqliteReader))
            {
                while (reader.Read())
                {
                    var gsr = new GameRuleSet
                    {
                        Id = reader.GetUInt32("id"),
                        BattlefieldId = reader.GetUInt32("battle_field_id"),
                        CorpsSize = reader.GetUInt32("corps_size"),
                        Corps1FactionId = reader.GetUInt32("corps1_id"),
                        Corps2FactionId = reader.GetUInt32("corps2_id"),
                        TimeOpening = reader.GetInt32("time_opening"),
                        TimeEnding = reader.GetInt32("time_ending"),
                        TimeUnearnedWin = reader.GetInt32("time_unearned_win"),
                        TimePlaying = reader.GetInt32("time_playing"),
                        VictoryScore = reader.GetInt32("victory_score"),
                        Mode = reader.GetInt32("game_rule_mode_id"),
                        PlayRoundCount = reader.GetInt32("play_round_count"),
                        RoundWinAllKillCorps = reader.GetBoolean("round_win_all_kill_corps"),
                        VictoryRoundWinCount = reader.GetInt32("victory_round_win_count"),
                        ResurrectionDelay = reader.GetInt32("time_resurrection_delay"),
                        BonusWinner = reader.GetUInt32("bonus_winner"),
                        BonusLoser = reader.GetUInt32("bonus_loser"),
                        BonusNoDeath = reader.GetUInt32("bonus_no_death"),
                        RankWinPoint = reader.GetInt32("rank_win_point", 0),
                        RankLosePoint = reader.GetInt32("rank_lose_point", 0),
                        RankDrawPoint = reader.GetInt32("rank_draw_point", 0),
                        RankInvalidPoint = reader.GetInt32("rank_invalid_point", 0),
                        OpeningKillstreakSkillId = reader.GetUInt32("killstreak0_id"),
                        ResetKillstreakAfterRound = reader.GetBoolean("reset_killstreak")
                    };

                    if (_battlefields.TryGetValue(gsr.BattlefieldId, out var battlefield))
                        battlefield.RuleSet = gsr;
                }
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT rules.battle_field_id, events.param1 AS doodad_id, events.param2 AS phase_id
                FROM game_rule_events events
                JOIN game_rule_sets rules ON rules.id = events.rule_set_id
                JOIN doodad_func_groups phases ON phases.id = events.param2 AND phases.doodad_almighty_id = events.param1
                WHERE events.condition_id = 1 AND events.kind_id = 1
                ORDER BY events.id
                """;
            using var sqliteReader = command.ExecuteReader();
            using var reader = new SQLiteWrapperReader(sqliteReader);
            while (reader.Read())
                if (_battlefields.TryGetValue(reader.GetUInt32("battle_field_id"), out var battlefield) &&
                    battlefield.RuleSet is { UsesSoloRounds: true } rules)
                    rules.OpeningDoodadPhases.TryAdd(reader.GetUInt32("doodad_id"), reader.GetInt32("phase_id"));
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT battle_field_id, buff_id FROM battle_field_pick_buffs";
            command.Prepare();
            using var sqliteReader = command.ExecuteReader();
            using var reader = new SQLiteWrapperReader(sqliteReader);
            while (reader.Read())
                if (_battlefields.TryGetValue(reader.GetUInt32("battle_field_id"), out var battlefield))
                    battlefield.PickBuffIds.Add(reader.GetUInt32("buff_id"));
        }

        using (var command = connection.CreateCommand())
        {
            // Both authored reward kinds must grant the same item to the single member of a solo team.
            command.CommandText = """
                SELECT battle_field_id, MIN(item_id) AS item_id
                FROM battle_field_rewards
                WHERE rank_start <= 1 AND rank_end >= 1 AND kind_id IN (1, 2)
                GROUP BY battle_field_id
                HAVING COUNT(DISTINCT kind_id) = 2 AND COUNT(DISTINCT item_id) = 1
                """;
            using var sqliteReader = command.ExecuteReader();
            using var reader = new SQLiteWrapperReader(sqliteReader);
            while (reader.Read())
                if (_battlefields.TryGetValue(reader.GetUInt32("battle_field_id"), out var battlefield) &&
                    battlefield.RuleSet is { UsesSoloRounds: true })
                    battlefield.ParticipationRewardItemId = reader.GetUInt32("item_id");
        }

        var pathFile = Path.Combine(FileManager.AppPath, "Data", "battlefields.json");
        var contents = FileManager.GetFileContents(pathFile);
        if (string.IsNullOrWhiteSpace(contents))
            throw new IOException($"File {pathFile} doesn't exists or is empty.");

        if (JsonHelper.TryDeserializeObject(contents, out List<BattlefieldSpawns> bfSpawns, out _))
        {
            foreach (var bfSpawn in bfSpawns)
            {
                if (!_battlefields.TryGetValue(bfSpawn.BattlefieldId, out var battlefield))
                    return;

                battlefield.Spawns = bfSpawn;
            }
        }
    }

    public void PostLoad()
    {
    }
}
