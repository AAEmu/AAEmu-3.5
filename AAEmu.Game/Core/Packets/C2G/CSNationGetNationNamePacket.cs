using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>0x0E2: asks for the nation list (empty body).</summary>
public class CSNationGetNationNamePacket() : GamePacket(CSOffsets.CSNationGetNationNamePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var entries = NationManager.Instance.All
            .Select(nation =>
            {
                var faction = FactionManager.Instance.GetFaction((FactionsEnum)nation.Id);
                return (faction, nation.Title, nation.Content);
            })
            .Where(entry => entry.faction != null)
            .Select(entry => (entry.faction!, entry.Title, entry.Content))
            .ToList();

        Connection.ActiveChar?.SendPacket(new SCNationListPacket(entries));
    }
}
