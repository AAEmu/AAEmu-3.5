#nullable enable

using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj.Static;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.StaticValues;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Units;

public class SlaveCombatSideRulesTests
{
    private sealed class Victim : Slave
    {
        public override int MaxHp => 2900;
    }

    [Test]
    public async Task FriendlyWorldCannon_FightsAsItsDriver()
    {
        var gunner = new CharacterMock { ObjId = 2135 };
        var cannon = new Slave { ObjId = 984, Faction = new SystemFaction { Id = FactionsEnum.Friendly } };
        cannon.AttachedCharacters[AttachPointKind.Driver] = gunner;

        await Assert.That(cannon.CombatSide).IsSameReferenceAs(gunner);
        await Assert.That(SlaveCombatSideRules.DriverSide(false, 0, (uint)FactionsEnum.Friendly,
            cannon.AttachedCharacters)).IsSameReferenceAs(gunner);
    }

    [Test]
    public async Task OwnedOrSummonedOrHostileSlave_KeepsItsOwnSide()
    {
        var gunner = new CharacterMock { ObjId = 2135 };
        var seats = new Dictionary<AttachPointKind, Character> { [AttachPointKind.Driver] = gunner };

        await Assert.That(SlaveCombatSideRules.DriverSide(false, 42, (uint)FactionsEnum.Friendly, seats)).IsNull();
        await Assert.That(SlaveCombatSideRules.DriverSide(true, 0, (uint)FactionsEnum.Friendly, seats)).IsNull();
        await Assert.That(SlaveCombatSideRules.DriverSide(false, 0, (uint)FactionsEnum.Monstrosity, seats)).IsNull();
        await Assert.That(SlaveCombatSideRules.DriverSide(false, 0, (uint)FactionsEnum.Friendly, null)).IsNull();
    }

    [Test]
    public async Task EmptyCannon_TagsNobody()
    {
        var victim = new Victim { ObjId = 3407 };
        var tagging = new Tagging(victim);
        var cannon = new Slave { ObjId = 984, Faction = new SystemFaction { Id = FactionsEnum.Friendly } };

        tagging.AddTagger(cannon, 100);

        await Assert.That(tagging.Tagger).IsNull();
    }

    [Test]
    public async Task OneShotCannonKill_TagsTheGunner()
    {
        var victim = new Victim { ObjId = 3407 };
        var tagging = new Tagging(victim);
        var gunner = new CharacterMock { ObjId = 2135 };
        var cannon = new Slave { ObjId = 984, Faction = new SystemFaction { Id = FactionsEnum.Friendly } };
        cannon.AttachedCharacters[AttachPointKind.Driver] = gunner;

        await Assert.That(Tagging.KillingBlowTags(false, 0, cannon, victim, 100, 0, KillReason.Damage)).IsTrue();
        tagging.AddTagger(cannon, 100);

        await Assert.That(tagging.Tagger).IsSameReferenceAs(gunner);
    }

    [Test]
    public async Task KillingBlowTags_RequiresDamageAndAnUntaggedVictim()
    {
        var victim = new Victim { ObjId = 3407 };
        var attacker = new CharacterMock { ObjId = 11 };

        await Assert.That(Tagging.KillingBlowTags(false, 0, attacker, victim, 100, 0, KillReason.Damage)).IsTrue();
        await Assert.That(Tagging.KillingBlowTags(true, 0, attacker, victim, 100, 0, KillReason.Damage)).IsFalse();
        await Assert.That(Tagging.KillingBlowTags(false, 7, attacker, victim, 100, 0, KillReason.Damage)).IsFalse();
        await Assert.That(Tagging.KillingBlowTags(false, 0, attacker, victim, 100, 1, KillReason.Damage)).IsFalse();
        await Assert.That(Tagging.KillingBlowTags(false, 0, victim, victim, 100, 0, KillReason.Damage)).IsFalse();
        await Assert.That(Tagging.KillingBlowTags(false, 0, attacker, victim, 100, 0, KillReason.Gm)).IsFalse();
    }
}
