#nullable enable

using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

public class CharacterAbilitySetsTests
{
    [Test]
    public async Task PendingSlot_RestoresTheSavedTriad()
    {
        var character = new CharacterMock();
        character.Abilities = new CharacterAbilities(character);
        var slot = new AbilitySetInfo();
        slot.SavedAbilitySets[0] = (byte)AbilityType.Fight;
        slot.SavedAbilitySets[1] = (byte)AbilityType.Illusion;
        slot.SavedAbilitySets[2] = (byte)AbilityType.Magic;
        slot.SavedHighAbilitySets[0] = (byte)AbilityType.None;
        slot.SavedHighAbilitySets[1] = (byte)AbilityType.None;
        slot.SavedHighAbilitySets[2] = (byte)AbilityType.None;
        character.AbilitySetsState.SeedSlotForTests(0, slot);
        character.AbilitySetsState.BypassActivationChargeForTests = true;
        character.AbilitySetsState.SetPendingActivationSlot(0);

        var activated = character.AbilitySetsState.TryActivatePending();

        await Assert.That(activated).IsTrue();
        await Assert.That(character.Ability1).IsEqualTo(AbilityType.Fight);
        await Assert.That(character.Ability2).IsEqualTo(AbilityType.Illusion);
        await Assert.That(character.Ability3).IsEqualTo(AbilityType.Magic);
        await Assert.That(character.AbilitySetsState.PendingActivationSlot).IsEqualTo(-1);
    }

    [Test]
    public async Task UnusableSlot_IsRefused()
    {
        var character = new CharacterMock();
        character.AbilitySetsState.BypassActivationChargeForTests = true;

        await Assert.That(character.AbilitySetsState.TryActivate(1)).IsFalse();
    }

    [Test]
    public async Task WireMirror_AlwaysHasThreeSlots()
    {
        var character = new CharacterMock();
        character.AbilitySetsState.RefreshWireMirror();

        await Assert.That(character.AbilitySets.Count).IsEqualTo(CharacterAbilitySets.MaxSlots);
        await Assert.That(character.AbilitySetFreeActivationCount).IsEqualTo((byte)0);
    }
}
