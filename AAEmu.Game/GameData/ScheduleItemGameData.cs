using AAEmu.Commons.Utils;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

namespace AAEmu.Game.GameData;

/// <summary>
/// Loads the authored event timer rows (<c>schedule_items</c>) used by the bottom-bar event timer.
/// </summary>
[GameData]
public class ScheduleItemGameData : Singleton<ScheduleItemGameData>, IGameDataLoader
{
    private Dictionary<uint, ScheduleItemDefinition> _definitions = [];
    private List<ScheduleItemDefinition> _ordered = [];

    public IReadOnlyList<ScheduleItemDefinition> All => _ordered;

    public ScheduleItemDefinition Get(uint scheduleId) => _definitions.GetValueOrDefault(scheduleId);

    public void Load(SqliteConnection connection, SqliteConnection connection2)
    {
        _definitions = [];
        _ordered = [];

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT * FROM schedule_items";
            command.Prepare();
            using var sqliteReader = command.ExecuteReader();
            using var reader = new SQLiteWrapperReader(sqliteReader);
            while (reader.Read())
            {
                var definition = new ScheduleItemDefinition
                {
                    Id = reader.GetUInt32("id"),
                    KindId = reader.GetInt32("kind_id", 0),
                    KindValue = reader.GetInt32("kind_value", 0),
                    GiveTermMinutes = reader.GetInt32("give_term", 0),
                    GiveMax = reader.GetInt32("give_max", 0),
                    ItemId = reader.GetUInt32("item_id", 0),
                    ItemCount = reader.GetInt32("item_count", 0),
                    ActiveTake = reader.GetBoolean("active_take", true),
                    OnAir = reader.GetBoolean("on_air", true),
                    AutoTakeDelay = reader.GetUInt32("auto_take_delay", 0),
                    Name = reader.GetString("name", string.Empty),
                    MailTitle = reader.GetString("mail_title", string.Empty),
                    MailBody = reader.GetString("mail_body", string.Empty),
                    StartUtc = ReadWindow(reader, "st"),
                    EndUtc = ReadWindow(reader, "ed")
                };

                _definitions.TryAdd(definition.Id, definition);
            }
        }

        _ordered = _definitions.Values.OrderBy(definition => definition.Id).ToList();
    }

    public void PostLoad()
    {
    }

    /// <summary>
    /// Reads one authored UTC window side (<c>st_year/st_month/st_day/st_hour</c> or the
    /// <c>ed_*</c> equivalent). A zero year is an unbounded side; an impossible date disables the
    /// side instead of silently becoming unbounded.
    /// </summary>
    private static DateTime? ReadWindow(SQLiteWrapperReader reader, string prefix)
    {
        var year = reader.GetInt32($"{prefix}_year", 0);
        var month = reader.GetInt32($"{prefix}_month", 0);
        var day = reader.GetInt32($"{prefix}_day", 0);
        var hour = reader.GetInt32($"{prefix}_hour", 0);

        if (year <= 0)
            return null;

        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour is < 0 or > 23)
            return DateTime.MaxValue; // impossible authored date: the window never opens

        return new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Utc);
    }
}
