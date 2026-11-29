using AAEmu.Game.Models;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Char.Templates;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Core.Managers.World;

public class SpecialtySaleTests
{
    [Test]
    public async Task PaymentMail_SetsTheDeliveryDelayFromItsSendTime()
    {
        var seller = new Character(null) { Id = 1, Name = "Seller" };
        var before = DateTime.UtcNow;
        var mail = new MailForSpeciality(seller, 0, 31869, 130, (uint)ItemConstants.Coins, 116008, 0, 158352, 0, 5);
        var after = DateTime.UtcNow;

        await Assert.That(mail.Body.SendDate >= before).IsTrue();
        await Assert.That(mail.Body.SendDate <= after).IsTrue();
        await Assert.That(mail.Body.RecvDate - mail.Body.SendDate)
            .IsEqualTo(TimeSpan.FromMinutes(AppConfiguration.Instance.Specialty.TradePackMailDelayInMinutes));
    }

    [Test]
    [Arguments(0, 0, 24, 110)]
    [Arguments(5, 0, 24, 88)]
    [Arguments(5, 1, 24, 60)]
    [Arguments(5, 0, 0, 60)]
    public async Task SaleLabor_UsesTheCommerceRankForRegionalGoldPacks(int rank, int currency, int packZone, int expected)
    {
        var actability = CommerceAtRank((byte)rank);
        var trader = new NpcTemplate { Specialty = true, SpecialtyCoinId = (uint)currency };
        var pack = new ItemTemplate { SpecialtyZoneId = (uint)packZone };

        await Assert.That(SpecialtyManager.GetSaleLaborCost(actability, trader, pack)).IsEqualTo(expected);
    }

    [Test]
    public async Task CraftLabor_UsesTheCapturedCommerceCostWithTheSameRankRule()
    {
        var actability = CommerceAtRank(5);

        await Assert.That(actability.GetLaborCost(125, (int)ActabilityType.Commerce)).IsEqualTo(100);
    }

    private static CharacterActability CommerceAtRank(byte rank)
    {
        const uint commerce = (uint)ActabilityType.Commerce;
        var actability = new CharacterActability(null);
        actability.Actabilities.Add(commerce, new Actability(new ActabilityTemplate { Id = commerce }) { Step = rank });
        return actability;
    }
}
