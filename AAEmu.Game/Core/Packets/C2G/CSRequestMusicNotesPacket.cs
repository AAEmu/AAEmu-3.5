using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSRequestMusicNotesPacket() : GamePacket(CSOffsets.CSRequestMusicNotesPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var id64 = stream.ReadUInt64(); // songId
        // Two bool bytes on the wire (read as u16): bit 0 = tooltip/inspect, bit 8 = buff only.
        // Values observed: 1 (inspect), 256 (play from cache), 257 (both).
        var value2 = stream.ReadUInt16();
        var isTooltip = (value2 & 0x0001) != 0;
        var showBuffOnly = (value2 & 0x0100) != 0;

        Logger.Warn("Request Song, id: {0}, value2:{1}", id64, value2);
        if (showBuffOnly)
        {
            // Cached playback only needs the Score Memorized buff.
            Connection.ActiveChar.Buffs.AddBuff((uint)BuffConstants.ScoreMemorized, Connection.ActiveChar);
        }
        else
        {
            // Native 3.5 sends (isTooltip, false) on a cache miss and (false, true) for cached
            // playback; anything without the buff bit is a notes request.
            Connection.ActiveChar.SendPacket(new SCUserNotesLoadedPacket((uint)id64, isTooltip));
        }
    }
}
