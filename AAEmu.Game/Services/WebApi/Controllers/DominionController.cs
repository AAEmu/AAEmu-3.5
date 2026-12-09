using AAEmu.Game.Core.Managers;
using NetCoreServer;

namespace AAEmu.Game.Services.WebApi.Controllers;

/// <summary>Read-only view of the persisted dominion territories.</summary>
internal class DominionController : BaseController
{
    [WebApiGet("/dominions")]
    public HttpResponse GetDominions(HttpRequest request) => BuildResponse();

    [WebApiGet("/api/dominions")]
    public HttpResponse GetDominionsApi(HttpRequest request) => BuildResponse();

    private static HttpResponse BuildResponse()
    {
        var rows = DominionManager.Instance.Snapshot()
            .Select(row => new
            {
                zoneGroupId = row.ZoneGroupId,
                ownerExpeditionId = row.OwnerExpeditionId,
                towerHouseId = row.TowerHouseId,
                taxRate = row.TaxRate,
                nationalTaxRate = row.NationalTaxRate,
                houseTaxMoney = row.HouseTaxMoney,
                huntTaxMoney = row.HuntTaxMoney,
                peaceTaxMoney = row.PeaceTaxMoney,
                houseTaxAaPoint = row.HouseTaxAaPoint,
                peaceTaxAaPoint = row.PeaceTaxAaPoint
            });
        return OkJson(rows);
    }
}
