using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Expeditions;

namespace AAEmu.UnitTests.Game.Core.Managers;

public class ExpeditionManagerTests
{
    [Test]
    public async Task CharacterGamePointsWritesTheCurrentMembersContribution()
    {
        var expedition = new Expedition();
        var member = new ExpeditionMember { CharacterId = 91456, ContributionPoint = 10 };
        expedition.AddMember(member);
        var character = new Character(null) { Id = member.CharacterId, Expedition = expedition, HonorPoint = 40, VocationPoint = 55 };

        var payload = new SCCharacterGamePointsPacket(character).Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("28000000370000000A000000" + new string('0', 88));
    }

    [Test]
    public async Task ContributionAwardUsesTheCurrentGuildMember()
    {
        var expedition = new Expedition();
        var recipient = new ExpeditionMember { CharacterId = 91456 };
        var otherMember = new ExpeditionMember { CharacterId = 114289, ContributionPoint = 50 };
        expedition.AddMember(recipient);
        expedition.AddMember(otherMember);

        await Assert.That(expedition.AwardContributionPoint(recipient.CharacterId, 10)).IsEqualTo(recipient);
        await Assert.That(expedition.AwardContributionPoint(123, 10)).IsNull();
        await Assert.That(recipient.ContributionPoint).IsEqualTo(10);
        await Assert.That(otherMember.ContributionPoint).IsEqualTo(50);
    }

    [Test]
    public async Task QuestSaveStateKeepsCompletedFlagsAndContributionFromOneSnapshot()
    {
        var expedition = new Expedition();
        var member = new ExpeditionMember { CharacterId = 91456 };
        expedition.AddMember(member);
        var character = new Character(null) { Id = member.CharacterId, Expedition = expedition };
        var quests = new CharacterQuests(character);
        quests.SetCompletedQuestFlag(7662, false);

        var before = quests.CaptureCompletionSaveState();
        quests.SetCompletedQuestFlag(7662, true);
        expedition.AwardContributionPoint(member.CharacterId, 10);
        var after = quests.CaptureCompletionSaveState();

        await Assert.That(before.ContributionPoint).IsEqualTo(0);
        await Assert.That(before.Quests[0].Body[5]).IsEqualTo((byte)0);
        await Assert.That(after.ContributionPoint).IsEqualTo(10);
        await Assert.That(after.Quests[0].Body[5]).IsEqualTo((byte)0x40);
    }

    [Test]
    public async Task Constructor_DoesNotCallDeps()
    {
        var mockExpId = Mock.Of<IExpeditionIdManager>();
        var mockTeam = Mock.Of<ITeamManager>();
        var mockWorld = Mock.Of<IWorldManager>();
        var mockChat = Mock.Of<IChatManager>();
        var manager = new ExpeditionManager(mockExpId.Object, mockTeam.Object, mockWorld.Object, mockChat.Object);

        await Assert.That(manager).IsNotNull();
        Mock.VerifyNoOtherCalls(mockExpId);
        Mock.VerifyNoOtherCalls(mockTeam);
        Mock.VerifyNoOtherCalls(mockWorld);
        Mock.VerifyNoOtherCalls(mockChat);
    }

    [Test]
    public async Task Expedition_MapsExpeditionsColumns()
    {
        var type = typeof(Expedition);
        await Assert.That(type.GetProperty("Id")).IsNotNull();
        await Assert.That(type.GetProperty("MotherId")).IsNotNull();
        await Assert.That(type.GetProperty("Name")).IsNotNull();
        await Assert.That(type.GetProperty("OwnerId")).IsNotNull();
        await Assert.That(type.GetProperty("OwnerName")).IsNotNull();
        await Assert.That(type.GetProperty("Created")).IsNotNull();
        await Assert.That(type.GetProperty("Members")).IsNotNull();
        await Assert.That(type.GetProperty("Policies")).IsNotNull();
    }

    [Test]
    public async Task ExpeditionMember_MapsExpeditionMembersColumns()
    {
        var type = typeof(ExpeditionMember);
        await Assert.That(type.GetProperty("CharacterId")).IsNotNull();
        await Assert.That(type.GetProperty("ExpeditionId")).IsNotNull();
        await Assert.That(type.GetProperty("Name")).IsNotNull();
        await Assert.That(type.GetProperty("Level")).IsNotNull();
        await Assert.That(type.GetProperty("Role")).IsNotNull();
        await Assert.That(type.GetProperty("LastWorldLeaveTime")).IsNotNull();
        await Assert.That(type.GetProperty("Abilities")).IsNotNull();
        await Assert.That(type.GetProperty("Memo")).IsNotNull();
    }

    [Test]
    public async Task ExpeditionRolePolicy_MapsExpeditionRolePoliciesColumns()
    {
        var type = typeof(ExpeditionRolePolicy);
        await Assert.That(type.GetProperty("ExpeditionId")).IsNotNull();
        await Assert.That(type.GetProperty("Role")).IsNotNull();
        await Assert.That(type.GetProperty("Name")).IsNotNull();
        await Assert.That(type.GetProperty("DominionDeclare")).IsNotNull();
        await Assert.That(type.GetProperty("Invite")).IsNotNull();
        await Assert.That(type.GetProperty("Expel")).IsNotNull();
        await Assert.That(type.GetProperty("Promote")).IsNotNull();
        await Assert.That(type.GetProperty("Dismiss")).IsNotNull();
        await Assert.That(type.GetProperty("Chat")).IsNotNull();
        await Assert.That(type.GetProperty("ManagerChat")).IsNotNull();
        await Assert.That(type.GetProperty("SiegeMaster")).IsNotNull();
        await Assert.That(type.GetProperty("JoinSiege")).IsNotNull();
    }
}
