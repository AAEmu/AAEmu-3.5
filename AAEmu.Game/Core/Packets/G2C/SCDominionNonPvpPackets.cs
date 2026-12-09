using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x09B: non-PvP window started (IDA reader sub_39929920).</summary>
public class SCDominionNonPvpStartedPacket(ushort zoneGroupId, DateTime start, ushort duration)
    : GamePacket(SCOffsets.SCDominionNonPvpStartedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(start);
        stream.Write(duration);
        return stream;
    }
}

/// <summary>0x2C4: non-PvP window ended (IDA reader sub_39929970).</summary>
public class SCDominionNonPvpStoppedPacket(ushort zoneGroupId)
    : GamePacket(SCOffsets.SCDominionNonPvpStoppedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        return stream;
    }
}
