using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Models.Game;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Account-wide monthly attendance. The 3.5 client receives 31 i64 Unix timestamps in
/// <c>SCAccountAttendance</c> and one acknowledgement timestamp in <c>SCDbAttendanceTime</c>.
/// </summary>
public class AttendanceManager : Singleton<AttendanceManager>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public long[] LoadMonth(ulong accountId, DateTime now)
    {
        var days = AttendanceRules.EmptyMonth();
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT `day`, `attended_at` FROM `account_attendance`
                WHERE `account_id` = @account AND `year` = @year AND `month` = @month
                """;
            command.Parameters.AddWithValue("@account", accountId);
            command.Parameters.AddWithValue("@year", now.Year);
            command.Parameters.AddWithValue("@month", now.Month);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var day = reader.GetInt32("day");
                if (day is < 1 or > AttendanceRules.DaysInMonth)
                    continue;

                days[day - 1] = reader.GetInt64("attended_at");
            }
        }
        catch (Exception exception)
        {
            // A database without the update keeps the calendar empty for this run.
            Logger.Error(exception, "Attendance: failed to load account {0}", accountId);
        }

        return days;
    }

    /// <summary>Marks today's slot once and returns the refreshed 31-day calendar.</summary>
    public long[] MarkToday(ulong accountId, DateTime now)
    {
        var attendedAt = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeSeconds();
        var days = LoadMonth(accountId, now);
        var dayIndex = AttendanceRules.DayIndex(now);
        if (days[dayIndex] != 0)
            return days;

        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO `account_attendance` (`account_id`, `year`, `month`, `day`, `attended_at`)
                VALUES (@account, @year, @month, @day, @attendedAt)
                ON DUPLICATE KEY UPDATE `attended_at` = IF(`attended_at` = 0, VALUES(`attended_at`), `attended_at`)
                """;
            command.Parameters.AddWithValue("@account", accountId);
            command.Parameters.AddWithValue("@year", now.Year);
            command.Parameters.AddWithValue("@month", now.Month);
            command.Parameters.AddWithValue("@day", now.Day);
            command.Parameters.AddWithValue("@attendedAt", attendedAt);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Attendance: failed to mark account {0}", accountId);
            return days;
        }

        return AttendanceRules.ApplyDay(days, dayIndex, attendedAt);
    }
}
