using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Units;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Models.Game.Char;

internal static class CharacterSkillCooldownPersistence
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private const byte SkillCooldownType = 0;
    private const byte TagCooldownType = 1;

    internal static void Load(MySqlConnection connection, uint characterId, UnitCooldowns cooldowns, DateTime now)
    {
        LoadRunningCooldowns(connection, characterId, cooldowns, now);
        LoadLegacyEmberCooldowns(connection, characterId, cooldowns, now);
    }

    private static void LoadRunningCooldowns(MySqlConnection connection, uint characterId,
        UnitCooldowns cooldowns, DateTime now)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT cooldown_type, cooldown_id, expires_at_ms FROM character_cooldowns
                WHERE character_id = @characterId AND expires_at_ms > @nowMs
                """;
            command.Parameters.AddWithValue("@characterId", characterId);
            command.Parameters.AddWithValue("@nowMs",
                new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeMilliseconds());
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var type = reader.GetByte(0);
                var id = reader.GetUInt32(1);
                var endsAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(2)).UtcDateTime;
                switch (type)
                {
                    case SkillCooldownType:
                        RestoreSkill(cooldowns, id, endsAt, now);
                        break;
                    case TagCooldownType:
                        RestoreTag(cooldowns, (int)id, endsAt, now);
                        break;
                }
            }
        }
        catch (Exception exception)
        {
            // A database without the update keeps the legacy Memory Ember rows below.
            Logger.Warn(exception, "Character {0}: failed to load running cooldowns", characterId);
        }
    }

    private static void LoadLegacyEmberCooldowns(MySqlConnection connection, uint characterId,
        UnitCooldowns cooldowns, DateTime now)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT skill_id, ends_at FROM character_skill_cooldowns
            WHERE character_id = @characterId AND skill_id IN (@acquire, @return) AND ends_at > @now
            """;
        command.Parameters.AddWithValue("@characterId", characterId);
        command.Parameters.AddWithValue("@acquire", TerritoryMemoryEmber.AcquireSkillId);
        command.Parameters.AddWithValue("@return", TerritoryMemoryEmber.ReturnSkillId);
        command.Parameters.AddWithValue("@now", now);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            Restore(cooldowns, reader.GetUInt32(0), reader.GetDateTime(1), now);
    }

    /// <summary>Restores the two legacy Memory Ember cooldowns.</summary>
    internal static void Restore(UnitCooldowns cooldowns, uint skillId, DateTime endsAt, DateTime now)
    {
        if (skillId is not (TerritoryMemoryEmber.AcquireSkillId or TerritoryMemoryEmber.ReturnSkillId))
            return;

        RestoreSkill(cooldowns, skillId, endsAt, now);
    }

    /// <summary>Restores any individual skill cooldown, keeping an existing longer expiry.</summary>
    internal static void RestoreSkill(UnitCooldowns cooldowns, uint skillId, DateTime endsAt, DateTime now)
    {
        if (skillId == 0 || endsAt <= now)
            return;

        var end = DateTime.SpecifyKind(endsAt, DateTimeKind.Utc);
        cooldowns.Cooldowns.AddOrUpdate(skillId, end, (_, existing) => end > existing ? end : existing);
    }

    /// <summary>Restores a shared-tag cooldown, keeping an existing longer expiry.</summary>
    internal static void RestoreTag(UnitCooldowns cooldowns, int tagId, DateTime endsAt, DateTime now)
    {
        if (tagId <= 0 || endsAt <= now)
            return;

        cooldowns.RestoreTagCooldown(tagId, DateTime.SpecifyKind(endsAt, DateTimeKind.Utc));
    }

    internal static void Save(MySqlConnection connection, MySqlTransaction transaction, uint characterId,
        UnitCooldowns cooldowns, DateTime now)
    {
        SaveRunningCooldowns(connection, transaction, characterId, cooldowns, now);
        SaveLegacyEmberCooldowns(connection, transaction, characterId, cooldowns, now);
    }

    private static void SaveRunningCooldowns(MySqlConnection connection, MySqlTransaction transaction,
        uint characterId, UnitCooldowns cooldowns, DateTime now)
    {
        try
        {
            using (var delete = connection.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM character_cooldowns WHERE character_id = @characterId";
                delete.Parameters.AddWithValue("@characterId", characterId);
                delete.ExecuteNonQuery();
            }

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO character_cooldowns (character_id, cooldown_type, cooldown_id, expires_at_ms)
                VALUES (@characterId, @type, @id, @expires)
                """;
            insert.Parameters.AddWithValue("@characterId", characterId);
            var typeParameter = insert.Parameters.AddWithValue("@type", SkillCooldownType);
            var idParameter = insert.Parameters.Add("@id", MySqlDbType.UInt32);
            var expiresParameter = insert.Parameters.Add("@expires", MySqlDbType.Int64);

            foreach (var (skillId, endsAt) in cooldowns.Cooldowns)
                SaveOne(SkillCooldownType, skillId, endsAt);
            foreach (var (tagId, endsAt) in cooldowns.GetTagCooldowns())
                SaveOne(TagCooldownType, (uint)tagId, endsAt);

            void SaveOne(byte type, uint id, DateTime endsAt)
            {
                if (endsAt <= now)
                    return;

                typeParameter.Value = type;
                idParameter.Value = id;
                expiresParameter.Value =
                    new DateTimeOffset(DateTime.SpecifyKind(endsAt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                insert.ExecuteNonQuery();
            }
        }
        catch (Exception exception)
        {
            Logger.Warn(exception, "Character {0}: failed to save running cooldowns", characterId);
        }
    }

    private static void SaveLegacyEmberCooldowns(MySqlConnection connection, MySqlTransaction transaction,
        uint characterId, UnitCooldowns cooldowns, DateTime now)
    {
        cooldowns.Cooldowns.TryGetValue(TerritoryMemoryEmber.AcquireSkillId, out var acquisition);
        cooldowns.Cooldowns.TryGetValue(TerritoryMemoryEmber.ReturnSkillId, out var recall);
        if (acquisition <= now && recall <= now)
            return;

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO character_skill_cooldowns (character_id, skill_id, duration, ends_at)
            VALUES (@characterId, @skillId, @duration, @endsAt)
            ON DUPLICATE KEY UPDATE duration = IF(ends_at < @endsAt, @duration, duration),
                                    ends_at = GREATEST(ends_at, @endsAt)
            """;
        command.Parameters.AddWithValue("@characterId", characterId);
        var skillParameter = command.Parameters.Add("@skillId", MySqlDbType.UInt32);
        var durationParameter = command.Parameters.Add("@duration", MySqlDbType.UInt32);
        var endParameter = command.Parameters.Add("@endsAt", MySqlDbType.DateTime);
        SaveOne(TerritoryMemoryEmber.AcquireSkillId, acquisition);
        SaveOne(TerritoryMemoryEmber.ReturnSkillId, recall);

        void SaveOne(uint skillId, DateTime endsAt)
        {
            if (endsAt <= now || SkillManager.Instance.GetSkillTemplate(skillId) is not { CooldownTime: > 0 } template)
                return;

            skillParameter.Value = skillId;
            durationParameter.Value = (uint)template.CooldownTime;
            endParameter.Value = endsAt;
            command.ExecuteNonQuery();
        }
    }
}
