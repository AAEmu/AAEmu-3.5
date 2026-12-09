using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 0x1DF: still-running individual and shared-tag cooldowns, sent when the client loads the
/// instance. Each list is <c>i32 count</c> followed by <c>(u32 id, u32 total, u32 remaining)</c>
/// entries; the native record keeps at most 150 entries per list.
/// </summary>
public class SCCooldownsPacket : GamePacket
{
    private const int MaxEntries = 150;

    private readonly UnitCooldowns _cooldowns;

    public SCCooldownsPacket() : base(SCOffsets.SCCooldownsPacket, 5)
    {
    }

    public SCCooldownsPacket(Character character) : this(character?.Cooldowns)
    {
    }

    internal SCCooldownsPacket(UnitCooldowns cooldowns) : base(SCOffsets.SCCooldownsPacket, 5)
    {
        _cooldowns = cooldowns;
    }

    public override PacketStream Write(PacketStream stream)
    {
        var now = DateTime.UtcNow;

        var skills = _cooldowns?.Cooldowns
            .Where(entry => entry.Value > now)
            .OrderBy(entry => entry.Key)
            .Take(MaxEntries)
            .ToList() ?? [];
        stream.Write(skills.Count);
        foreach (var (skillId, endsAt) in skills)
            WriteEntry(stream, skillId, endsAt, now);

        var tags = _cooldowns?.GetTagCooldowns()
            .Where(entry => entry.Value > now)
            .OrderBy(entry => entry.Key)
            .Take(MaxEntries)
            .ToList() ?? [];
        stream.Write(tags.Count);
        foreach (var (tagId, endsAt) in tags)
            WriteEntry(stream, (uint)tagId, endsAt, now);

        return stream;
    }

    private static void WriteEntry(PacketStream stream, uint id, DateTime endsAt, DateTime now)
    {
        var remaining = (uint)Math.Clamp((endsAt - now).TotalMilliseconds, 0, uint.MaxValue);
        stream.Write(id);
        // The native sync has no separate authored duration; the client starts its sweep from
        // the remaining time, so both fields carry it.
        stream.Write(remaining);
        stream.Write(remaining);
    }
}
