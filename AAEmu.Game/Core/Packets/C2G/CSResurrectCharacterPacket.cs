using System.Numerics;

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Teleport;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Utils;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSResurrectCharacterPacket() : GamePacket(CSOffsets.CSResurrectCharacterPacket, 5)
{
    /// <summary>Duration of the post-revive Respawn-Cooldown debuff in milliseconds (5 min).</summary>
    private const int RespawnCooldownDurationMs = 300_000;

    public override void Read(PacketStream stream)
    {
        var inPlace = stream.ReadBoolean();
        var character = Connection?.ActiveChar;
        if (character == null || !character.TryBeginResurrection(inPlace, out var recovery))
            return;

        var restoredVitals = false;
        try
        {
            var returnPoint = inPlace ? null : FindReturnPoint(character);
            if (returnPoint is { } landing)
            {
                character.ForceDismount();
                character.DisabledSetPosition = true;
                character.Transform.Local.SetPosition(landing.Position, new Vector3(0f, 0f, landing.Yaw));
                character.SendPacket(new SCTeleportUnitPacket(TeleportReason.Resurrect, 0,
                    landing.Position.X, landing.Position.Y, landing.Position.Z, landing.Yaw));
            }

            var (position, yaw) = returnPoint is { } point
                ? (point.Position, point.Yaw)
                : (character.Transform.World.Position, 0f);
            character.BroadcastPacket(new SCCharacterResurrectedPacket(character.ObjId, position.X, position.Y, position.Z, yaw), true);
            var weakened = ApplyRevivalBuffs(character, inPlace, returnPoint.HasValue);
            var hpPercent = weakened ? 100 : recovery.Hp;
            var mpPercent = weakened ? 100 : recovery.Mp;
            var hp = Math.Max(1, (int)((long)character.MaxHp * hpPercent / 100));
            var mp = Math.Max(0, (int)((long)character.MaxMp * mpPercent / 100));
            character.Hp = hp;
            character.Mp = mp;
            restoredVitals = true;
            character.PostUpdateCurrentHp(character, 0, hp, KillReason.Unknown);

            if (returnPoint is { } arrived)
            {
                character.Transform.ZoneId = arrived.ZoneId;
                WorldManager.Instance.AddVisibleObject(character);
            }

            character.BroadcastPacket(new SCUnitPointsPacket(character.ObjId, character.Hp,
                character.Mp, character.HighAbilityRsc), true);

            character.IsUnderWater = false;
            character.Breath = character.LungCapacity;
        }
        finally
        {
            character.EndResurrection(restoredVitals);
        }
    }

    private static (Vector3 Position, uint ZoneId, float Yaw)? FindReturnPoint(Character character)
    {
        if (character.Transform.InstanceId != WorldManager.DefaultInstanceId)
        {
            foreach (var npc in character.ParentWorld.GetAllNpcs())
            {
                if (npc.TemplateId != 502)
                    continue;

                var location = npc.Transform.World;
                var position = location.Position + new Vector3(Random.Shared.Next(1, 3), Random.Shared.Next(1, 3), 0);
                return (position, npc.Transform.ZoneId, location.Rotation.Z);
            }

            return null;
        }

        var usePortalId = 0u;
        var currentZone = ZoneManager.Instance.GetZoneByKey(character.Transform.ZoneId);
        if (currentZone != null)
        {
            foreach (var conflict in ZoneManager.Instance.GetConflicts())
            {
                if (conflict.ZoneGroupId != currentZone.GroupId)
                    continue;

                if (conflict.CurrentZoneState == ZoneConflictType.War)
                {
                    usePortalId = character.Faction.MotherId switch
                    {
                        FactionsEnum.NuiaAlliance => conflict.NuiaReturnPointId,
                        FactionsEnum.HaranyaAlliance => conflict.HariharaReturnPointId,
                        _ => 0u
                    };
                }
                break;
            }
        }

        var portal = (usePortalId > 0 ? PortalManager.Instance.GetRespawnById(usePortalId) : null)
                     ?? PortalManager.Instance.GetClosestReturnPortal(character);
        return portal is { Id: > 0 }
            ? (new Vector3(portal.X, portal.Y, portal.Z), portal.ZoneId, portal.ZRot.DegToRad())
            : null;
    }

    private static bool ApplyRevivalBuffs(Character character, bool inPlace, bool arrivedAtTemple)
    {
        var pvpWarDeath = character.DiedInPvpWarZone;
        var pvpDeath = character.DiedInPvp;
        character.DiedInPvpWarZone = false;
        character.DiedInPvp = false;
        if (inPlace)
            return false;

        var caster = new SkillCasterUnit(character.ObjId);
        if (pvpWarDeath)
            ApplyBuff(character, caster, BuffConstants.WarZoneLeech);
        else if (!pvpDeath)
            ApplyBuff(character, caster, BuffConstants.WeakenedBody);

        ApplyBuff(character, caster, BuffConstants.RespawnCooldown, RespawnCooldownDurationMs);
        if (arrivedAtTemple && !pvpDeath && !pvpWarDeath)
        {
            ApplyBuff(character, caster, BuffConstants.TempleRevival);
            ApplyBuff(character, caster, BuffConstants.TeleportProtection);
        }

        // The temple fills the reduced vitals while Weakened Body is active.
        return !pvpDeath && !pvpWarDeath && character.Buffs.CheckBuff((uint)BuffConstants.WeakenedBody);
    }

    private static void ApplyBuff(Character character, SkillCasterUnit caster, BuffConstants buffId, int duration = 0)
    {
        var template = SkillManager.Instance.GetBuffTemplate((uint)buffId);
        if (template == null)
            return;

        var buff = new Buff(character, character, caster, template, null, DateTime.UtcNow);
        character.Buffs.AddBuff(buff, forcedDuration: duration);
    }
}
