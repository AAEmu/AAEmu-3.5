namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Roster caps of one siege side, derived from the defending expedition's
/// <c>siege_settings</c> row.
/// </summary>
/// <remarks>
/// <para><see cref="Ni"/> is the defender cap before the reinforcement wave, <see cref="Nr"/>
/// after it. The client computes the wave arrival as the siege start plus the authored
/// <c>reinforce_defense_delay_mins</c>; <c>SCSiegeReinforce</c> then raises the defender limit
/// to <see cref="Nr"/>.</para>
/// <para>The attacker cap is not authored in the client data. The reference server reuses the
/// same evidenced total (<see cref="Nr"/>) for both teams; that choice is carried here.</para>
/// </remarks>
public readonly record struct SiegeRosterLimits(byte Ni, byte Nr)
{
    /// <summary>The native per-side capacity used when the data row is missing.</summary>
    public const int NativeCapacity = 100;

    public static SiegeRosterLimits Native { get; } =
        new(NativeCapacity, NativeCapacity);

    /// <summary>
    /// Builds the limits of one settings row. Both values are clamped to the native
    /// 100-character capacity, and <see cref="Nr"/> is never below <see cref="Ni"/>.
    /// </summary>
    public static SiegeRosterLimits FromSetting(SiegeSetting setting)
    {
        var ni = Clamp(setting.NumDefenders);
        var nr = Math.Max(Clamp(setting.NumDefenders + setting.NumReinforcements), ni);
        return new SiegeRosterLimits((byte)ni, (byte)nr);
    }

    /// <summary>True when the defender row schedules a reinforcement wave.</summary>
    public bool HasReinforcements => Nr > Ni;

    /// <summary>The defender cap before (<c>false</c>) or after (<c>true</c>) the wave.</summary>
    public int DefenderCap(bool waveArrived) => waveArrived ? Nr : Ni;

    /// <summary>The cap of the attacking expedition.</summary>
    public int AttackerCap => Nr;

    private static uint Clamp(uint value) => Math.Min(value, (uint)NativeCapacity);
}
