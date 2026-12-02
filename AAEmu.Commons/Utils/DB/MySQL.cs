using AAEmu.Commons.Models;
using AAEmu.Commons.Utils.Updater;
using MySql.Data.MySqlClient;
using NLog;

namespace AAEmu.Commons.Utils.DB;

public static class MySQL
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private static string s_connectionString;

    static MySQL()
    {
        SetConfiguration(null);
    }

    public static MySqlConnection CreateConnection()
    {
        return CreateConnection(allowUserVariables: false);
    }

    public static void InitializeStartupDatabase(string moduleName, bool autoApply)
    {
        MySqlSchemaBootstrap.Initialize(s_connectionString, moduleName, autoApply);
    }

    public static MySqlConnection CreateConnection(bool allowUserVariables)
    {
        var connectionString = s_connectionString;
        if (allowUserVariables)
            connectionString = new MySqlConnectionStringBuilder(connectionString) { AllowUserVariables = true }.ConnectionString;
        var connection = new MySqlConnection(connectionString);
        try
        {
            connection.Open();
        }
        catch (Exception ex)
        {
            Logger.Fatal(ex, "Error on DB connect");
            connection.Dispose();
            throw;
        }

        return connection;
    }

    public static void Close(MySqlConnection connection)
    {
        connection.Close();
    }

    public static void SetConfiguration(MySqlConnectionSettings mySqlConnectionSettings)
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = mySqlConnectionSettings?.Host ?? "localhost",
            Port = mySqlConnectionSettings?.Port ?? 3306,
            UserID = mySqlConnectionSettings?.User ?? "root",
            Password = mySqlConnectionSettings?.Password ?? "",
            Database = mySqlConnectionSettings?.Database ?? "",
            Pooling = true,
            MinimumPoolSize = 0,
            MaximumPoolSize = 10,
            ConnectionLifeTime = 600,
            CharacterSet = "utf8",
            AllowZeroDateTime = true,
            ConvertZeroDateTime = true,
            DefaultCommandTimeout = 180,
            SslMode = MySqlSslMode.Preferred
        };
        s_connectionString = builder.ConnectionString;
    }
}
