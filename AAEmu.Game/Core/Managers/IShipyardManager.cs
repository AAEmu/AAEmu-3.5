using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Shipyard;
using MySql.Data.MySqlClient;

namespace AAEmu.Game.Core.Managers;

public interface IShipyardManager : ILoadable, IInitializable
{
    Shipyard Create(Character owner, ShipyardData shipyardData);
    void ShipyardCompletedTask(Shipyard shipyard);
    int Save(MySqlConnection connection, MySqlTransaction transaction);
}
