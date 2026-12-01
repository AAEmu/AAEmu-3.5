using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCItemEvolvingPacket : GamePacket
{
    private const ushort NoAttribute = 219;
    private readonly ulong _itemId;
    private readonly byte _beforeGrade;
    private readonly byte _afterGrade;
    private readonly List<(int Slot, ItemGameData.SynthesisAttribute Attribute)> _added;

    internal SCItemEvolvingPacket(ulong itemId, byte beforeGrade, byte afterGrade,
        List<(int Slot, ItemGameData.SynthesisAttribute Attribute)> added) : base(SCOffsets.SCItemEvolvingPacket, 5)
    {
        _itemId = itemId;
        _beforeGrade = beforeGrade;
        _afterGrade = afterGrade;
        _added = added;
    }

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(true);
        stream.Write(_itemId);
        stream.Write(_afterGrade);
        WriteAttribute(stream, NoAttribute, UnitModifierType.Value, 0);
        WriteAttribute(stream, NoAttribute, UnitModifierType.Value, 0);
        stream.Write(_beforeGrade);
        stream.Write(false);
        stream.Write((byte)_added.Count);
        foreach (var (_, attribute) in _added)
            WriteAttribute(stream, (ushort)attribute.Id, attribute.Type, attribute.Value);
        return stream;
    }

    private static void WriteAttribute(PacketStream stream, ushort attribute, UnitModifierType type, int value)
    {
        stream.Write(attribute);
        stream.Write((byte)type);
        stream.Write(value);
    }
}
