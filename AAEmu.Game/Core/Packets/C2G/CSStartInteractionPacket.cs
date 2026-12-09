using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSStartInteractionPacket() : GamePacket(CSOffsets.CSStartInteractionPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var npcObjId = stream.ReadBc();
        var objId = stream.ReadBc();
        var extraInfo = stream.ReadInt32();
        var pickId = stream.ReadInt32();
        var mouseButton = stream.ReadByte();
        var modifierKeys = stream.ReadInt32();

        Logger.Warn("StartInteraction, NpcObjId: {0}, objId: {1}, extraInfo: {2}, pickId: {3}, mouse: {4}, mods: {5}",
            npcObjId, objId, extraInfo, pickId, mouseButton, modifierKeys);

        var npc = Connection.ActiveChar?.ParentWorld?.GetNpc(npcObjId);
        if (npc != null)
        {
            // The client opens the window within 3 m of the target's shape but does not gate
            // the send; refuse a forged far interaction silently (native behaviour).
            var radius = ModelManager.Instance.GetActorModel(npc.ModelId)?.Radius ?? 0f;
            if (!InteractionReachRules.InReach(Connection.ActiveChar.GetDistanceTo(npc), radius))
            {
                Logger.Warn("StartInteraction refused: npc {0} is too far from {1}", npcObjId,
                    Connection.ActiveChar.Name);
                return;
            }

            // The returned skillsList is supposed to be a list of what actions you can take, and the client will
            // use the first one regardless of what you put in there.
            // Also noted is that even when you send a zero (0) skill list back (one skill of 0),
            // it will still use the first action that is prompted to the user. This effectively makes quest NPCS
            // right-clickable as intended
            // This could later be used to implement some of the anti-cheating
            // 0 is the intended default or else quests go wonky

            var option = SkillAuthority.GetNpcMenuSkill(npc.Template);
            var authored = SkillAuthorityGameData.Instance.GetNpcInteractionSkills(
                (uint)npc.Template.NpcInteractionSetId);

            Connection.ActiveChar.SendPacket(new SCNpcInteractionSkillListPacket(npcObjId, objId, extraInfo,
                pickId, mouseButton, modifierKeys, NpcInteractionRules.BuildSkillList(option, authored)));
        }

        var slave = Connection.ActiveChar?.ParentWorld?.GetUnit(npcObjId);
        if (slave is Mate mate)
        {
            Connection.ActiveChar.SendPacket(new SCNpcInteractionSkillListPacket(npcObjId, objId, extraInfo, pickId, mouseButton, modifierKeys, [SkillsEnum.SlaveMounting]));
        }
    }
}
