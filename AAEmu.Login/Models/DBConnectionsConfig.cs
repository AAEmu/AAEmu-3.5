using System.ComponentModel.DataAnnotations;
using AAEmu.Commons.Models;

namespace AAEmu.Login.Models;

/// <summary>
/// Contains database connection configuration settings.
/// </summary>
public class DBConnectionsConfig
{
    public const string ConfigurationSectionName = "Connections";

    /// <summary>
    /// Gets or sets the MySQL database connection settings.
    /// </summary>
    [Required]
    public required MySqlConnectionSettings MySQLProvider { get; set; }

    /// <summary>
    /// Gets or sets whether to apply database schema updates automatically without an interactive prompt.
    /// Defaults to true so the bundled patches are applied on startup; set it to false to require an
    /// explicit YES/SKIP answer. Unattended environments such as Aspire or CI should keep it enabled.
    /// </summary>
    public bool AutoApplyUpdates { get; set; } = true;
}
