namespace AAEmu.Game.Models.Game.Items;

public class ItemCapScale
{
    private readonly List<(ushort Value, long UpperBound)> _weightedValues = [];
    private long _totalWeight;

    public uint Id { get; set; }
    public uint SkillId { get; set; }
    public int ScaleMin { get; set; }
    public int ScaleMax { get; set; }

    internal void AddWeightedValue(int value, int weight)
    {
        if (weight <= 0 || value is < 0 or > ushort.MaxValue ||
            value < Math.Min(ScaleMin, ScaleMax) || value > Math.Max(ScaleMin, ScaleMax))
            return;

        _totalWeight += weight;
        _weightedValues.Add(((ushort)value, _totalWeight));
    }

    internal ushort Roll(Random random)
    {
        if (_weightedValues.Count == 0)
            return (ushort)random.Next(Math.Min(ScaleMin, ScaleMax), Math.Max(ScaleMin, ScaleMax));

        var ticket = random.NextInt64(_totalWeight);
        for (var i = 0; i < _weightedValues.Count - 1; i++)
        {
            var (value, upperBound) = _weightedValues[i];
            if (ticket < upperBound)
                return value;
        }

        return _weightedValues[^1].Value;
    }
}
