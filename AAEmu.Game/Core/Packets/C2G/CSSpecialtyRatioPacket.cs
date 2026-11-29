using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSSpecialtyRatioPacket() : GamePacket(CSOffsets.CSSpecialtyRatioPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var bundleId = stream.ReadUInt16();
        var npcTemplateId = stream.ReadUInt32();
        var character = Connection.ActiveChar;
        var offers = SpecialtyManager.Instance.GetSpecialtySaleOffers(character, npcTemplateId);
        for (var offset = 0; ; offset += SCSpecialtyRatioPacket.MaxOffersPerPacket)
        {
            var count = Math.Min(SCSpecialtyRatioPacket.MaxOffersPerPacket, offers.Length - offset);
            var isLast = offset + count == offers.Length;
            character.SendPacket(new SCSpecialtyRatioPacket(bundleId, npcTemplateId, offers.AsMemory(offset, count), offset == 0, isLast));
            if (isLast)
                break;
        }
    }
}
