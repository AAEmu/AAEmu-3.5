using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 0x0EF: the client's hero-ranking request. The 3.5 reader (<c>0x39931440</c>) reads
/// <c>type</c> and <c>division</c> as two 32-bit fields.
/// </summary>
public class CSHeroRequestRankDataPacket() : GamePacket(CSOffsets.CSHeroRequestRankDataPacket, 5)
{
    public uint Type { get; private set; }
    public uint Division { get; private set; }

    public override void Read(PacketStream stream)
    {
        Type = stream.ReadUInt32();
        Division = stream.ReadUInt32();
        Logger.Debug("HeroRequestRankData, Type: {0}, Division: {1}", Type, Division);
    }
}
