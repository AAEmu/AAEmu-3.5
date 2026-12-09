using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.DoodadObj.Funcs;

public class DoodadFuncDeclareSiege : DoodadPhaseFuncTemplate
{
    public override bool Use(BaseUnit caster, Doodad owner)
    {
        Logger.Trace("DoodadFuncDeclareSiege");
        if (caster is not Character character || owner?.Transform == null)
            return false;

        var zone = ZoneManager.Instance.GetZoneByKey(owner.Transform.ZoneId);
        if (zone == null)
            return false;

        var joined = DominionManager.Instance.JoinSiege(character, zone.GroupId, false);
        if (joined)
            DominionManager.Instance.BindOffenseHeadquarters(character, zone.GroupId, owner);
        return joined;
    }
}
