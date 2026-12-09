using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Faction;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x0AA: the authored nation list. Each entry is a system faction plus its title/content.</summary>
public class SCNationListPacket(IReadOnlyList<(SystemFaction Faction, string Title, string Content)> nations)
    : GamePacket(SCOffsets.SCNationListPacket, 5)
{
    public const int MaxEntries = 20;

    public override PacketStream Write(PacketStream stream)
    {
        var count = Math.Min(nations.Count, MaxEntries);
        stream.Write((byte)count);
        for (var index = 0; index < count; index++)
        {
            var (faction, title, content) = nations[index];
            stream.Write(faction);
            stream.Write(title ?? string.Empty);
            stream.Write(content ?? string.Empty);
        }

        return stream;
    }
}
