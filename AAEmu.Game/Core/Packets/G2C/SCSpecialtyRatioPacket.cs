using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Trading;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCSpecialtyRatioPacket(
    ushort bundleId,
    uint npcTemplateId,
    ReadOnlyMemory<SpecialtySaleOffer> offers,
    bool isFirst,
    bool isLast) : GamePacket(SCOffsets.SCSpecialtyRatioPacket, 5)
{
    public const int MaxOffersPerPacket = 20;

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(bundleId);
        stream.Write(npcTemplateId);
        stream.Write(offers.Length);
        stream.Write(isFirst);
        stream.Write(isLast);
        foreach (var offer in offers.Span)
        {
            stream.Write(offer.ItemTemplateId);
            stream.Write(offer.Price);
            stream.Write(0); // no-event price
            stream.Write(offer.Ratio);
            stream.Write(0); // stock
            stream.Write(true); // can produce
            stream.Write((sbyte)0); // currency
            stream.Write((byte)0); // type
        }

        return stream;
    }
}
