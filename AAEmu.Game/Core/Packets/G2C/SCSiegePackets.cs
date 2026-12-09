using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x164: territory + siege timers snapshot (IDA reader sub_39925DB0).</summary>
/// <remarks>
/// The trailing u32 is the new owner expedition and the optional timestamp is the reign
/// start; both are absent while the territory has no owner.
/// </remarks>
public class SCSiegeStatePacket(
    ushort zoneGroupId,
    DominionTerritoryData territory,
    DominionSiegeTimers timers,
    uint newOwner,
    DateTime reignStart)
    : GamePacket(SCOffsets.SCSiegeStatePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(territory);
        stream.Write(timers);
        stream.Write(newOwner);
        if (newOwner != 0)
            stream.Write(reignStart);
        return stream;
    }
}

/// <summary>0x1A4: a siege was declared (IDA reader sub_39925E30).</summary>
public class SCSiegeDeclaredPacket(ushort zoneGroupId, DominionUnkData data)
    : GamePacket(SCOffsets.SCSiegeDeclaredPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(data);
        return stream;
    }
}

/// <summary>0x0C5: siege sub-headquarters (IDA reader sub_39925FD0).</summary>
public class SCSiegeSubHqPacket(ushort zoneGroupId, DominionUnkData data)
    : GamePacket(SCOffsets.SCSiegeSubHqPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(data);
        return stream;
    }
}

/// <summary>0x026: reinforcements (IDA reader sub_39925E60).</summary>
public class SCSiegeReinforcePacket(ushort zoneGroupId)
    : GamePacket(SCOffsets.SCSiegeReinforcePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        return stream;
    }
}

/// <summary>0x22F: siege participant roster (IDA reader sub_39925E80).</summary>
public class SCSiegeMemberPacket(ushort zoneGroupId, uint expeditionId, uint characterId, bool added)
    : GamePacket(SCOffsets.SCSiegeMemberPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(expeditionId);
        stream.Write(characterId);
        stream.Write(added);
        return stream;
    }
}

/// <summary>0x26B: siege alert with an optional name (IDA reader sub_39925EE0).</summary>
public class SCSiegeAlertPacket(ushort zoneGroupId, byte alert, uint id, string name)
    : GamePacket(SCOffsets.SCSiegeAlertPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(zoneGroupId);
        stream.Write(alert);
        stream.Write(id);
        stream.Write(name ?? string.Empty);
        return stream;
    }
}
