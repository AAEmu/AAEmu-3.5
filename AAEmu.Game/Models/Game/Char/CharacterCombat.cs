using System.Collections.Concurrent;

using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.DoodadObj.Static;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Team;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Models.Game.Char;

public partial class Character
{
    /// <summary>Time window in seconds for PvP assist credit</summary>
    private const int PvpAssistWindowSeconds = 30;

    /// <summary>War-zone death honor penalty (clamped to victim's current honor).</summary>
    private const int WarZoneHonorLoss = 10;

    /// <summary>Escalating death respawn wait times in seconds. Resets after 5 min without dying.</summary>
    private static readonly int[] DeathWaitTimesSeconds = [0, 10, 20, 30, 45, 60, 90, 120, 150, 180, 210, 240];
    private static readonly TimeSpan DeathCountResetInterval = TimeSpan.FromMinutes(5);
    private const uint AutoResurrectionWaitMs = 300_000;

    public uint HostileFactionKills { get; set; }
    public uint HonorGainedInCombat { get; set; }

    /// <summary>True if last death was a PvP kill in a War zone (Leech debuff on temple-revive).</summary>
    public bool DiedInPvpWarZone { get; set; }
    /// <summary>True if last death was a PvP kill (any zone — skips Weakened Body debuff on temple-revive).</summary>
    public bool DiedInPvp { get; set; }

    /// <summary>Char IDs that recently damaged us. Cleared on death.</summary>
    private readonly ConcurrentDictionary<uint, DateTime> _pvpDamageHistory = new();
    /// <summary>Char IDs that recently healed us. NOT cleared on death (so heal-assists carry across the healer's next kill).</summary>
    private readonly ConcurrentDictionary<uint, DateTime> _pvpHealHistory = new();

    /// <summary>Record that a player dealt damage to us (for assist tracking).</summary>
    public void RecordPvpDamageFrom(Character attacker)
    {
        _pvpDamageHistory[attacker.Id] = DateTime.UtcNow;
    }

    /// <summary>Record that a player healed us (for assist tracking on our kills).</summary>
    public void RecordPvpHealFrom(Character healer)
    {
        _pvpHealHistory[healer.Id] = DateTime.UtcNow;
    }

    public override void DoDie(BaseUnit killer, KillReason killReason)
    {
        // A dead character cannot keep trading.
        TradeManager.Instance.CancelTrade(ObjId, 0);

        lock (_resurrectionLock)
        {
            _deathInProgress = true;
            _resurrectionOffer = null;
        }

        try
        {
            HandleDeath(killer, killReason);
        }
        finally
        {
            lock (_resurrectionLock)
                _deathInProgress = false;
        }
    }

    private void HandleDeath(BaseUnit killer, KillReason killReason)
    {
        SCUnitDeathPacket death = null;
        if (killer is Character opponent)
            CurrentInstantGame?.TryHandleRoundDeath(this, opponent, out death);
        var arenaDeath = death != null;
        lock (_resurrectionLock)
        {
            _arenaAutoResurrection = arenaDeath;
            if (arenaDeath)
                _resurrectionOffer = null;
            else
                ComputeDeathWaitTime(DateTime.UtcNow);
        }

        byte durabilityRatio = 0;
        if (!arenaDeath)
        {
            var lostExp = ApplyDeathExperiencePenalty(killer, killReason);
            var isPvePenaltyDeath = IsPvePenaltyDeath(killer, killReason);
            durabilityRatio = isPvePenaltyDeath ? GetDeathDurabilityLossRatio() : (byte)0;
            var reportedKiller = isPvePenaltyDeath && killer is Npc ? null : (Unit)killer;
            death = new SCUnitDeathPacket(ObjId, killReason, reportedKiller,
                (uint)RezWaitDuration, AutoResurrectionWaitMs, lostExp, durabilityRatio);
        }

        DoDie(killer, death, broadcastFromVictim: arenaDeath);
        BroadcastPacket(new SCUnitPointsPacket(ObjId, 0, 0, HighAbilityRsc), true);

        // Death achievements: the record names the victim's zone group (0 = any zone).
        var deathZoneGroupId = ZoneManager.Instance.GetZoneByKey(Transform.ZoneId)?.GroupId ?? 0;
        if (killer is Character)
        {
            if (Buffs.CheckBuff((uint)BuffConstants.Wanted))
                AchievementManager.Instance.ReportKillWanted((Character)killer);
            AchievementManager.Instance.ReportDeathByPvp(this, deathZoneGroupId);
        }
        else if (killer is Npc)
        {
            AchievementManager.Instance.ReportDeathByNpc(this, deathZoneGroupId);
        }
        if (!arenaDeath)
        {
            ApplyDeathDurabilityLoss(durabilityRatio);
            ApplyWorldPvpDeath(killer);
        }

        DropTradePackToFloor();
        ClearAllAggro();

        // Clear damage history on death (heal history is intentionally kept)
        _pvpDamageHistory.Clear();
    }

    private void ApplyWorldPvpDeath(BaseUnit killer)
    {
        // Resolve the victim's zone-conflict state once for both PvP-honor award and War-zone honor-loss
        var victimZone = ZoneManager.Instance.GetZoneByKey(Transform.ZoneId);
        ZoneConflict conflictData = null;
        if (victimZone != null)
        {
            foreach (var conflict in ZoneManager.Instance.GetConflicts())
            {
                if (conflict.ZoneGroupId != victimZone.GroupId)
                    continue;

                conflictData = conflict;
                break;
            }
        }
        var zoneState = conflictData?.CurrentZoneState ?? ZoneConflictType.Peace;

        var relationState = killer.GetRelationStateTo(this);
        if (killer is Character enemy)
        {
            if (relationState != RelationState.Friendly)
            {
                enemy.HostileFactionKills++;
                AwardPvpHonor(enemy, victimZone, conflictData, zoneState);

                // Mark victim as PvP death (prevents Weakened Body debuff on temple-revive)
                DiedInPvp = true;
                if (zoneState == ZoneConflictType.War)
                    DiedInPvpWarZone = true;

                // Broadcast PvP stats: kind=0 → HonorGainedInCombat, kind=1 → HostileFactionKills
                enemy.BroadcastPacket(new SCUnitPvPPointsChangedPacket(enemy.ObjId, 0, (int)enemy.HonorGainedInCombat), true);
                enemy.BroadcastPacket(new SCUnitPvPPointsChangedPacket(enemy.ObjId, 1, (int)enemy.HostileFactionKills), true);

                // Victim loses honor in War zone (clamped >= 0)
                if (zoneState == ZoneConflictType.War && HonorPoint > 0)
                {
                    var loss = Math.Min(WarZoneHonorLoss, HonorPoint);
                    ChangeGamePoints(GamePointKind.Honor, -loss);
                    Logger.Debug($"PvP Death: {Name} lost {loss} honor (War zone death)");
                }
            }
            else
            {
                // Friendly-fire kill → generate crime evidence (unless retaliation)
                var killerOwner = killer.GetOwnerCharacter();
                if (killerOwner != null && !AssaultedBy.Contains(killerOwner.Id))
                    _ = CrimeManager.Instance.GenerateEvidenceFromKill(killer, this);
            }
        }

    }

    /// <summary>
    /// Computes the escalating death wait time and stores it in RezWaitDuration.
    /// After 5 minutes without dying, the counter resets.
    /// </summary>
    private void ComputeDeathWaitTime(DateTime now)
    {
        if (now - DeadTime >= DeathCountResetInterval)
            DeadCount = 0;

        var index = Math.Clamp(DeadCount, 0, DeathWaitTimesSeconds.Length - 1);
        RezWaitDuration = DeathWaitTimesSeconds[index] * 1000;
        DeadTime = now;
        DeadCount = (short)Math.Min(index + 1, DeathWaitTimesSeconds.Length);
    }

    private byte GetDeathDurabilityLossRatio()
    {
        if (!ItemManager.TryGetInstance(out var items))
            return 0;

        var multiplier = CalculateWithBonuses(100d, UnitAttribute.DeathDurabilityLossRatioMul);
        var ratio = items.DeathDurabilityLossRatio * multiplier / 100d;
        return (byte)Math.Clamp(Math.Round(ratio), 0, 100);
    }

    private void ApplyDeathDurabilityLoss(byte ratio)
    {
        if (ratio == 0 || Inventory?.Equipment is not { } equipment)
            return;

        lock (Inventory.Bag?.InventoryMutationGate ?? equipment.InventoryMutationGate)
        {
            List<ItemTask> tasks = [];
            foreach (var item in equipment.Items)
            {
                if (item is not EquipItem { Durability: > 0 } equipped)
                    continue;

                var loss = (equipped.MaxDurability * ratio + 99) / 100;
                if (loss == 0)
                    continue;

                equipped.Durability = (byte)Math.Max(0, equipped.Durability - loss);
                tasks.Add(new ItemUpdate(equipped));
            }

            if (tasks.Count > 0)
                SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.DurabilityLoss, tasks, []));
        }
    }

    /// <summary>
    /// Awards PvP honor to the killer (and assists) based on zone conflict state.
    /// Conflict: 10 solo (6 killer + 4 each assist). War: 20 solo (16 killer + 4 each assist).
    /// Also registers the kill in the zone conflict system.
    /// </summary>
    private void AwardPvpHonor(Character killer, Zone victimZone, ZoneConflict conflictData, ZoneConflictType zoneState)
    {
        int soloHonor, killerShareHonor, assistShareHonor;
        switch (zoneState)
        {
            case ZoneConflictType.Conflict:
                soloHonor = 10;
                killerShareHonor = 6;
                assistShareHonor = 4;
                break;
            case ZoneConflictType.War:
                soloHonor = 20;
                killerShareHonor = 16;
                assistShareHonor = 4;
                break;
            default:
                // No honor outside Conflict/War zones
                return;
        }

        // Register zone kill (drives zone state escalation)
        conflictData?.AddZoneKill();

        var pvpRate = AppConfiguration.Instance.World.PvpHonorRate;
        var assistIds = CollectAssists(killer);

        // Resolve to online assistants *before* choosing the kill path. The recorded
        // assist IDs are from the rolling damage/heal/CC window and may all be offline
        // by the time the victim dies. If none of them are reachable, fall back to
        // the solo award — otherwise the killer would only get killerShareHonor and
        // the unawarded assist share would be silently discarded (e.g. War solo with
        // one offline assist: 20 solo − 16 killer-share = 14 honor lost).
        var onlineAssists = new List<Character>(assistIds.Count);
        foreach (var assistId in assistIds)
        {
            var assistant = WorldManager.Instance.GetCharacterById(assistId);
            if (assistant is { IsOnline: true })
                onlineAssists.Add(assistant);
        }

        if (onlineAssists.Count > 0)
        {
            var killerHonor = (int)Math.Round(killerShareHonor * pvpRate);
            if (killerHonor > 0)
            {
                killer.ChangeGamePoints(GamePointKind.Honor, killerHonor);
                AchievementManager.Instance.ReportHonorGained(killer, killerHonor, victimZone?.GroupId ?? 0);
                killer.HonorGainedInCombat += (uint)killerHonor;
                Logger.Debug($"PvP Kill: {killer.Name} killed {Name} in {zoneState} zone — {killerHonor} honor (killer share)");
            }

            var assistHonor = (int)Math.Round(assistShareHonor * pvpRate);
            if (assistHonor > 0)
            {
                foreach (var assistant in onlineAssists)
                {
                    assistant.ChangeGamePoints(GamePointKind.Honor, assistHonor);
                    AchievementManager.Instance.ReportHonorGained(assistant, assistHonor, victimZone?.GroupId ?? 0);
                    assistant.HonorGainedInCombat += (uint)assistHonor;
                    Logger.Debug($"PvP Assist: {assistant.Name} assisted {killer.Name} killing {Name} — {assistHonor} honor");
                    assistant.BroadcastPacket(new SCUnitPvPPointsChangedPacket(assistant.ObjId, 0, (int)assistant.HonorGainedInCombat), true);
                }
            }
        }
        else
        {
            var honor = (int)Math.Round(soloHonor * pvpRate);
            if (honor > 0)
            {
                killer.ChangeGamePoints(GamePointKind.Honor, honor);
                AchievementManager.Instance.ReportHonorGained(killer, honor, victimZone?.GroupId ?? 0);
                killer.HonorGainedInCombat += (uint)honor;
                Logger.Debug($"PvP Solo Kill: {killer.Name} killed {Name} in {zoneState} zone — {honor} honor");
            }
        }

        if (victimZone != null)
        {
            // The conflict-zone honor UI keys on ZoneGroupId (same identifier the
            // sister SCConflictZoneStatePacket carries), not on the per-cell ZoneKey.
            // Sending ZoneKey here makes the client unable to match the packet to
            // any conflict zone, so the displayed honor never updates after a kill.
            killer.SendPacket(new SCConflictZoneHonorPointSumPacket((ushort)victimZone.GroupId, (int)killer.HonorGainedInCombat));
        }
    }

    /// <summary>
    /// Collect assist contributors: recent damage on victim + recent heals on killer + active CC casters on victim.
    /// </summary>
    public HashSet<uint> CollectAssists(Character killer)
    {
        var assists = new HashSet<uint>();
        var cutoff = DateTime.UtcNow.AddSeconds(-PvpAssistWindowSeconds);

        // 1) Players who damaged the victim recently (excluding the killer)
        foreach (var (charId, time) in _pvpDamageHistory)
        {
            if (charId != killer.Id && time >= cutoff)
                assists.Add(charId);
        }

        // 2) Players who healed the killer recently (excluding the killer themselves)
        foreach (var (charId, time) in killer._pvpHealHistory)
        {
            if (charId != killer.Id && time >= cutoff)
                assists.Add(charId);
        }

        // 3) Active CC-debuff casters on the victim
        var goodBuffs = new List<Buff>();
        var badBuffs = new List<Buff>();
        var hiddenBuffs = new List<Buff>();
        Buffs.GetAllBuffs(goodBuffs, badBuffs, hiddenBuffs, false);

        foreach (var buff in badBuffs)
        {
            if (buff.Caster is not Character ccCaster || ccCaster.Id == killer.Id)
                continue;

            var template = buff.Template;
            if (template.Stun || template.Root || template.Sleep || template.Silence || template.Crippled)
                assists.Add(ccCaster.Id);
        }

        return assists;
    }

    /// <summary>
    /// Force drop player's trade-pack (if any) to the floor
    /// </summary>
    private void DropTradePackToFloor()
    {
        // check trade packs to drop
        var item = Inventory.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        if (item?.Template is BackpackTemplate { BackpackType: BackpackType.TradePack } backpackTemplate)
        {
            // Find the linked doodad of this item's put down effect
            var backpackDoodadId = 0u;
            var itemSkill = SkillManager.Instance.GetSkillTemplate(backpackTemplate.UseSkillId);
            if (itemSkill == null)
            {
                Logger.Warn($"DropTradePackToFloor: skill {backpackTemplate.UseSkillId} for backpack item {item.TemplateId} not found; skipping floor drop");
                return;
            }
            foreach (var skillEffect in itemSkill.Effects)
            {
                if (skillEffect.Template is PutDownBackpackEffect putDownEffect)
                {
                    backpackDoodadId = putDownEffect.BackpackDoodadId;
                    break;
                }
            }

            if (backpackDoodadId > 0 && Inventory.SystemContainer.AddOrMoveExistingItem(Items.Actions.ItemTaskType.DropBackpack, item))
            {
                // Spawn doodad
                Logger.Trace("Spawn tradepack on floor on death");

                var doodad = DoodadManager.Instance.Create(ParentWorld, 0, backpackDoodadId, this, true);
                if (doodad == null)
                {
                    Logger.Warn($"Doodad {backpackDoodadId}, from BackpackDoodadId could not be created");
                    return;
                }

                doodad.IsPersistent = true;
                doodad.Transform = Transform.CloneDetached(doodad);
                doodad.Transform.Local.SetHeight(doodad.ParentWorld.Template.GeoData.GetHeight(doodad.Transform.World.Position));
                doodad.AttachPoint = AttachPointKind.None;
                doodad.ItemId = item.Id;
                doodad.ItemTemplateId = item.Template.Id;
                doodad.UccId = item.UccId;
                doodad.SetScale(1f);
                doodad.PlantTime = DateTime.UtcNow;
                doodad.InitDoodad();
                doodad.Spawn();
                doodad.Save();

                BroadcastPacket(new SCUnitEquipmentsChangedPacket(ObjId, (byte)EquipmentItemSlot.Backpack, null), false);
            }

        }
    }

    public override void ClearAllAggro()
    {
        base.ClearAllAggro();
        AggroTable.Clear();
        ClearAssaultList();
    }

    public void ClearAssaultList()
    {
        foreach (var criminalPlayerId in AssaultedBy)
        {
            var criminal = WorldManager.Instance.GetCharacterById(criminalPlayerId);
            if (criminal == null)
                continue;
            criminal.AssaultOn.Remove(this.Id);
        }
        foreach (var victimPlayerId in AssaultOn)
        {
            var victim = WorldManager.Instance.GetCharacterById(victimPlayerId);
            if (victim == null)
                continue;
            victim.AssaultedBy.Remove(this.Id);
        }
        AssaultedBy.Clear();
        AssaultOn.Clear();
    }

    /// <summary>
    /// Checks if Wanted and/or pirate buffs need to be applied.
    /// </summary>
    public void CheckWantedThreshold()
    {
        // Check wanted status
        if (CrimeRecord >= CrimeManager.PirateCrimePointThreshold)
        {
            // Add wanted
            if (!Buffs.CheckBuff((uint)BuffConstants.Wanted))
            {
                Buffs.AddBuff((uint)BuffConstants.Wanted, this);
            }
            if (!Buffs.CheckBuff((uint)BuffConstants.Contemptuous))
            {
                Buffs.AddBuff((uint)BuffConstants.Contemptuous, this);
            }
            // Set pirate faction
            if (Faction.Id != FactionsEnum.Pirate)
            {
                SetFaction(FactionsEnum.Pirate);
                if (Expedition != null && Expedition.MotherId != FactionsEnum.Pirate)
                {
                    ExpeditionManager.Instance.Kick(this.Connection, this.Id);
                }
                if (InParty)
                {
                    TeamManager.Instance.MemberRemoveFromTeam(this, this, RiskyAction.Kick);
                }
            }
        }
        else
        if (CrimePoint >= CrimeManager.WantedCrimePointThreshold)
        {
            if (!Buffs.CheckBuff((uint)BuffConstants.Wanted))
            {
                Buffs.AddBuff((uint)BuffConstants.Wanted, this);
            }
        }
        else
        {
            if (Buffs.CheckBuff((uint)BuffConstants.Wanted))
            {
                Buffs.RemoveBuff((uint)BuffConstants.Wanted);
            }
        }
    }
}
