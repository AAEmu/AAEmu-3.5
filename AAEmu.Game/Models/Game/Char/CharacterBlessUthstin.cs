#nullable enable

using AAEmu.Game.Models.Game.Skills.DynamicEffects;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Char;

/// <summary>
/// Состояние Утстина персонажа. Сетевой путь пока не подключён: форматы 3.5 подтверждены
/// только именами полей клиента, но не побайтовыми записями.
/// </summary>
public sealed class CharacterBlessUthstin
{
    private readonly object _sync = new();
    private readonly int[] _applied = new int[BlessUthstinRules.StatCount];
    private readonly int[] _baseStats;

    public CharacterBlessUthstin(int[]? baseStats = null)
    {
        _baseStats = baseStats is { Length: BlessUthstinRules.StatCount }
            ? (int[])baseStats.Clone()
            : new int[BlessUthstinRules.StatCount];
    }

    public int[] Applied => (int[])_applied.Clone();
    public int NormalApplyCount { get; private set; }
    public int SpecialApplyCount { get; private set; }
    public int ExtendMaxStats { get; private set; }
    public int ApplyExtendCount { get; private set; }

    internal UnitAttribute PendingRise { get; private set; } = UnitAttribute.Fai;
    internal UnitAttribute PendingDrop { get; private set; } = UnitAttribute.Fai;
    internal int PendingRisePoints { get; private set; }
    internal int PendingDropPoints { get; private set; }

    public bool TryOffer(BlessUthstin descriptor, Func<int, int> next)
    {
        var rise = BlessUthstinRules.Pick(descriptor.RiseWeight, next);
        var drop = BlessUthstinRules.Pick(descriptor.DropWeight, next);
        if (!BlessUthstinRules.DistinctStats(rise, drop))
            return false;
        if (!BlessUthstinRules.FloorAllows(_baseStats[BlessUthstinRules.IndexOf(drop)],
                _applied[BlessUthstinRules.IndexOf(drop)], descriptor.Drop))
            return false;
        if (_applied.Sum(v => Math.Max(0, v)) + descriptor.Rise >
            BlessUthstinRules.BaseMaxStats + ExtendMaxStats)
            return false;

        lock (_sync)
        {
            PendingRise = rise;
            PendingDrop = drop;
            PendingRisePoints = descriptor.Rise;
            PendingDropPoints = descriptor.Drop;
        }
        return true;
    }

    public bool TryApply(bool apply)
    {
        UnitAttribute rise;
        UnitAttribute drop;
        int risePoints;
        int dropPoints;
        lock (_sync)
        {
            rise = PendingRise;
            drop = PendingDrop;
            risePoints = PendingRisePoints;
            dropPoints = PendingDropPoints;
            PendingRise = UnitAttribute.Fai;
            PendingDrop = UnitAttribute.Fai;
            PendingRisePoints = 0;
            PendingDropPoints = 0;
        }

        if (!apply || !BlessUthstinRules.DistinctStats(rise, drop))
            return false;

        lock (_sync)
        {
            _applied[BlessUthstinRules.IndexOf(rise)] += risePoints;
            _applied[BlessUthstinRules.IndexOf(drop)] -= dropPoints;
            NormalApplyCount++;
        }
        return true;
    }

    public bool TryExtend()
    {
        lock (_sync)
        {
            if (ExtendMaxStats >= BlessUthstinRules.MaxExtend)
                return false;
            ExtendMaxStats = BlessUthstinRules.ExtendMaxStats(ExtendMaxStats, 1);
            ApplyExtendCount++;
            return true;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            Array.Clear(_applied);
            NormalApplyCount = 0;
            SpecialApplyCount = 0;
            ExtendMaxStats = 0;
            ApplyExtendCount = 0;
            PendingRise = UnitAttribute.Fai;
            PendingDrop = UnitAttribute.Fai;
            PendingRisePoints = 0;
            PendingDropPoints = 0;
        }
    }

}
