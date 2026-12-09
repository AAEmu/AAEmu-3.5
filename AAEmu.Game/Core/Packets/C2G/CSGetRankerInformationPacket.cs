using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 0x081: the client asks for one character's ranking details. The 3.5 reader
/// (<c>0x39931480</c>) reads <c>worldid</c> and <c>charID</c> as two 32-bit fields.
/// </summary>
public class CSGetRankerInformationPacket() : GamePacket(CSOffsets.CSGetRankerInformationPacket, 5)
{
    public uint WorldId { get; private set; }
    public uint CharacterId { get; private set; }

    public override void Read(PacketStream stream)
    {
        WorldId = stream.ReadUInt32();
        CharacterId = stream.ReadUInt32();
        Logger.Debug("GetRankerInformation, WorldId: {0}, CharacterId: {1}", WorldId, CharacterId);
    }
}
