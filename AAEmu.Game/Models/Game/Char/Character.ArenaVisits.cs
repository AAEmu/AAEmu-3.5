using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.InstantGame;

using MySql.Data.MySqlClient;

namespace AAEmu.Game.Models.Game.Char;

public partial class Character
{
    private readonly Lock _arenaVisitsLock = new();
    private readonly Dictionary<(int Zone, uint Field), int> _arenaVisits = [];
    private DateTime _arenaVisitDay;

    internal void RecordArenaVisit(int zone, uint field, DateTime utcNow)
    {
        lock (_arenaVisitsLock)
        {
            var day = utcNow.Date;
            if (day < _arenaVisitDay)
                return;

            int count;
            try
            {
                count = IncrementStoredArenaVisit(zone, field, day);
            }
            catch (MySqlException exception)
            {
                Logger.Error(exception, "Cannot record a visit to battlefield {0} for character {1}", field, Id);
                return;
            }
            if (count == 0)
                return;

            if (AdvanceArenaVisitDay(day))
                SendPacket(new SCDailyResetInstanceVisitsPacket());
            _arenaVisits[(zone, field)] = count;
            SendPacket(new SCInstanceVisitCountChangePacket(new VisitCountItem { ZoneId = zone, Data = field, Count = count }));
        }
    }

    internal void SendArenaVisitCounts()
    {
        lock (_arenaVisitsLock)
            SendPacket(new SCInstanceVisitCountsPacket(GetArenaVisitCounts(DateTime.UtcNow)));
    }

    internal VisitCountItem[] GetArenaVisitCounts(DateTime utcNow)
    {
        lock (_arenaVisitsLock)
            return _arenaVisitDay == utcNow.Date ? CopyArenaVisitCounts() : [];
    }

    internal void ResetArenaVisits(DateTime utcNow)
    {
        lock (_arenaVisitsLock)
            if (AdvanceArenaVisitDay(utcNow.Date))
                SendPacket(new SCDailyResetInstanceVisitsPacket());
    }

    private bool AdvanceArenaVisitDay(DateTime utcDay)
    {
        if (utcDay <= _arenaVisitDay)
            return false;

        var hadVisits = _arenaVisits.Count > 0;
        _arenaVisits.Clear();
        _arenaVisitDay = utcDay;
        return hadVisits;
    }

    private VisitCountItem[] CopyArenaVisitCounts()
    {
        var visits = new VisitCountItem[_arenaVisits.Count];
        var index = 0;
        foreach (var ((zone, field), count) in _arenaVisits)
            visits[index++] = new VisitCountItem { ZoneId = zone, Data = field, Count = count };
        return visits;
    }

    private void LoadArenaVisits(MySqlConnection connection)
    {
        var today = DateTime.UtcNow.Date;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT zone_id, battlefield_id, visit_count FROM character_arena_visits
            WHERE character_id = @character AND visit_day = @day
            ORDER BY zone_id, battlefield_id
            """;
        command.Parameters.AddWithValue("@character", Id);
        command.Parameters.AddWithValue("@day", today);
        using var reader = command.ExecuteReader();
        var counts = new List<VisitCountItem>();
        while (reader.Read())
        {
            counts.Add(new VisitCountItem { ZoneId = reader.GetInt32(0), Data = reader.GetUInt32(1), Count = reader.GetInt32(2) });
        }
        LoadArenaVisitSnapshot(today, counts);
    }

    internal void LoadArenaVisitSnapshot(DateTime day, List<VisitCountItem> counts)
    {
        lock (_arenaVisitsLock)
        {
            _arenaVisits.Clear();
            _arenaVisitDay = day;
            foreach (var visit in counts)
                _arenaVisits.Add((visit.ZoneId, visit.Data), visit.Count);
        }
    }

    private int IncrementStoredArenaVisit(int zone, uint field, DateTime day)
    {
        using var connection = MySQL.CreateConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO character_arena_visits (character_id, zone_id, battlefield_id, visit_day, visit_count)
            VALUES (@character, @zone, @field, @day, 1)
            ON DUPLICATE KEY UPDATE
                visit_count = CASE WHEN visit_day < @day THEN 1
                                   WHEN visit_day = @day THEN visit_count + 1
                                   ELSE visit_count END,
                visit_day = GREATEST(visit_day, @day)
            """;
        command.Parameters.AddWithValue("@character", Id);
        command.Parameters.AddWithValue("@day", day);
        command.Parameters.AddWithValue("@zone", zone);
        command.Parameters.AddWithValue("@field", field);
        command.ExecuteNonQuery();

        command.CommandText = """
            SELECT visit_count FROM character_arena_visits
            WHERE character_id = @character AND zone_id = @zone AND battlefield_id = @field AND visit_day = @day
            """;
        var count = Convert.ToInt32(command.ExecuteScalar());
        transaction.Commit();
        return count;
    }
}
