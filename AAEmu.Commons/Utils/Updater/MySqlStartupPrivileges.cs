using System.Text;
using System.Text.RegularExpressions;

using MySql.Data.MySqlClient;

namespace AAEmu.Commons.Utils.Updater;

internal static partial class MySqlStartupPrivileges
{
    // Schema-level grants cover tables that do not exist yet. SHOW GRANTS also works for
    // accounts that cannot read the mysql system schema. Include only enabled roles.
    internal static void CheckBootstrap(MySqlConnection connection, string database, string moduleName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT CURRENT_ROLE(), @@global.partial_revokes, @@global.lower_case_table_names, @@global.log_bin AND NOT @@global.log_bin_trust_function_creators";
        string roles;
        bool partialRevokes;
        bool ignoreCase;
        bool restrictedTriggerCreation;
        using (var settings = command.ExecuteReader())
        {
            settings.Read();
            roles = settings.GetString(0);
            partialRevokes = settings.GetBoolean(1);
            ignoreCase = settings.GetInt32(2) != 0;
            restrictedTriggerCreation = settings.GetBoolean(3);
        }

        command.CommandText = roles.Equals("NONE", StringComparison.OrdinalIgnoreCase)
            ? "SHOW GRANTS"
            : $"SHOW GRANTS FOR CURRENT_USER USING {roles}";
        using var grants = command.ExecuteReader();
        var global = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> schema = null;
        var revoked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (grants.Read())
        {
            var grant = SchemaGrant().Match(grants.GetString(0));
            if (!grant.Success)
                continue;

            var target = grant.Groups["database"].Value;
            var isRevoke = grant.Groups["verb"].Value == "REVOKE";
            var privileges = grant.Groups["privileges"].Value.Split(',', StringSplitOptions.TrimEntries);
            if (target == "*")
                global.UnionWith(privileges);
            else if (MatchesDatabase(target[1..^1].Replace("``", "`", StringComparison.Ordinal), database, partialRevokes || isRevoke, ignoreCase))
            {
                if (isRevoke)
                    revoked.UnionWith(privileges);
                // MySQL can use just one matching database wildcard grant. SHOW GRANTS
                // does not expose its priority, so count rights shared by all candidates.
                else if (schema == null || schema.Contains("ALL PRIVILEGES"))
                    schema = new HashSet<string>(privileges, StringComparer.OrdinalIgnoreCase);
                else if (Array.IndexOf(privileges, "ALL PRIVILEGES") < 0)
                    schema.IntersectWith(privileges);
            }
        }

        var required = new List<string> { "CREATE", "SELECT", "INSERT", "DELETE" };
        if (moduleName == "aaemu_login")
            required.Add("REFERENCES");
        else
        {
            required.Add("TRIGGER");
            required.Add("ALTER"); // Game schema updates outside the bootstrap baseline.
        }

        var missing = new List<string>();
        foreach (var privilege in required)
        {
            if (schema?.Contains("ALL PRIVILEGES") != true && schema?.Contains(privilege) != true &&
                (revoked.Contains(privilege) || (!global.Contains("ALL PRIVILEGES") && !global.Contains(privilege))))
                missing.Add(privilege);
        }

        if (moduleName == "aaemu_game" && restrictedTriggerCreation &&
            !global.Contains("ALL PRIVILEGES") && !global.Contains("SUPER"))
            missing.Add("SUPER (trigger creation with binary logging and log_bin_trust_function_creators=OFF)");

        if (missing.Count > 0)
            throw new InvalidOperationException($"Cannot initialize MySQL database '{database}'. The startup account is missing: {string.Join(", ", missing)}.");
    }

    private static bool MatchesDatabase(string grant, string database, bool literal, bool ignoreCase)
    {
        if (literal)
            return grant.Equals(database, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        var pattern = new StringBuilder(@"\A");
        for (var index = 0; index < grant.Length; index++)
        {
            var character = grant[index];
            if (character == '\\' && index + 1 < grant.Length)
                pattern.Append(Regex.Escape(grant[++index].ToString()));
            else if (character == '%')
                pattern.Append(".*");
            else if (character == '_')
                pattern.Append('.');
            else
                pattern.Append(Regex.Escape(character.ToString()));
        }

        var options = RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking;
        if (ignoreCase)
            options |= RegexOptions.IgnoreCase;
        return Regex.IsMatch(database, pattern.Append(@"\z").ToString(), options);
    }

    [GeneratedRegex(@"\A(?<verb>GRANT|REVOKE) (?<privileges>.+?) ON (?<database>\*|`(?:[^`]|``)+`)\.\* (?:TO|FROM) ", RegexOptions.CultureInvariant)]
    private static partial Regex SchemaGrant();
}
