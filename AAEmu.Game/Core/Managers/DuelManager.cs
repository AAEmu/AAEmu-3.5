using System.Collections.Concurrent;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Duels;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Models.Tasks.Duels;
using AAEmu.Game.Utils;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Управляет дуэлями между персонажами: вызов, начало, отслеживание расстояния/здоровья и завершение.
/// Шаблоны эффектов победы и поражения получаются из каталога навыков.
/// Обрабатываемые пакеты (x2game 3.5.0.3):
/// CSChallengeDuel_0x02B, CSStartDuel_0x00E, SCDuelChallenged_0x0BD, SCDuelStartCountdown_0x184,
/// SCDuelStarted_0x100, SCDuelEnded_0x22A, SCDuelState_0x193.
/// </summary>
public class DuelManager : Singleton<DuelManager>, IDuelManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    private const double Delay = 1000; // 1 sec
    private const float DistanceForSurrender = 75; // square 75 meters
    private const double DuelDurationTime = 5;    // 5 min

    // there can be several duels at the same time
    private readonly ConcurrentDictionary<uint, Duel> _duels = new();
    private readonly Func<Duel, Doodad> _spawnFlag;
    private readonly Lock _factionLock = new();
    public Dictionary<uint, FactionsEnum> SaveFactions { get; set; } = [];

    public DuelManager() : this(SpawnFlag)
    {
    }

    internal DuelManager(Func<Duel, Doodad> spawnFlag)
    {
        _spawnFlag = spawnFlag;
    }

    public void Initialize()
    {
        Logger.Info("Initialising Duel Manager...");
    }

    private void DuelAdd(Duel duel)
    {
        if (!_duels.ContainsKey(duel.Challenger.Id))
            _duels.TryAdd(duel.Challenger.Id, duel);
        if (!_duels.ContainsKey(duel.Challenged.Id))
            _duels.TryAdd(duel.Challenged.Id, duel);
    }

    private void DuelRemove(Duel duel)
    {
        _duels.TryRemove(duel.Challenger.Id, out _);
        _duels.TryRemove(duel.Challenged.Id, out _);
    }

    public void DuelRequest(Character challenger, uint challengedId)
    {
        if (challenger == null)
            return;

        // приходит ID того, кого вызвали на дуэль
        var challenged = WorldManager.Instance.GetCharacterById(challengedId);
        if (challenged == null)
        {
            Logger.Warn($"DuelRequest: character {challengedId} not found");
            return;
        }

        // Self, an existing duel, another world or a target already out of range cannot start
        // a duel (the old code dereferenced a missing target and accepted any distance).
        var distance = challenger.GetDistanceTo(challenged);
        if (!DuelRules.CanRequest(
                ReferenceEquals(challenger, challenged),
                challenger.IsInDuel || _duels.ContainsKey(challenger.Id),
                challenged.IsInDuel || _duels.ContainsKey(challenged.Id),
                challenger.ParentWorld != null && challenged.ParentWorld == challenger.ParentWorld,
                distance))
        {
            Logger.Warn($"DuelRequest refused: challenger={challenger.Id}, challenged={challengedId}, distance={distance:F1}");
            return;
        }

        var duel = new Duel(challenger, challenged);
        DuelAdd(duel);
        challenged.SendPacket(new SCDuelChallengedPacket(challenger.Id)); // we send only to the enemy
        Logger.Warn($"DuelRequest: challenger={challenger.Id}:{challenger.ObjId}, challenged={challengedId}:{challenged.Id}:{challenged.ObjId}");
    }

    public void DuelAccepted(Character challenged, uint challengerId)
    {
        ArgumentNullException.ThrowIfNull(challenged);

        if (!_duels.TryGetValue(challengerId, out var duel) ||
            duel.Challenger.Id != challengerId || duel.Challenged != challenged)
            return;

        // Re-check the distance on accept (the pair may have split up since the challenge).
        if (duel.Challenger.ParentWorld == null ||
            duel.Challenged.ParentWorld != duel.Challenger.ParentWorld ||
            duel.Challenger.GetDistanceTo(duel.Challenged) > DuelRules.RequestRange)
        {
            DuelCancel(challenged, challengerId, ErrorMessageType.BadDuelTarget);
            return;
        }

        lock (duel)
        {
            if (duel.DuelStarted || !_duels.TryGetValue(challengerId, out var currentDuel) || currentDuel != duel)
                return;

            duel.DuelStarted = true;
            try
            {
                duel.SendPacketsBoth(new SCDuelStartCountdownPacket());
                duel.DuelFlag = _spawnFlag(duel);
                if (duel.DuelFlag != null)
                {
                    duel.DuelStartTask = new DuelStartTask(duel);
                    if (TaskManager.Instance.Schedule(duel.DuelStartTask, TimeSpan.FromSeconds(3)))
                        return;
                }
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Could not start the countdown for duel {0}", challengerId);
            }

            duel.DuelFlag?.Delete();
            DuelCleanUp(challengerId);
        }
    }

    private static Doodad SpawnFlag(Duel duel)
    {
        var world = duel.Challenger.ParentWorld;
        if (world == null || duel.Challenged.ParentWorld != world)
            return null;

        var challengerPosition = duel.Challenger.Transform.World.Position;
        var challengedPosition = duel.Challenged.Transform.World.Position;
        var flag = new DoodadSpawner
        {
            ParentWorld = world, Id = 0, UnitId = 5014,
            Position = duel.Challenger.Transform.CloneAsSpawnPosition()
        };
        flag.Position.X = (challengerPosition.X + challengedPosition.X) / 2f;
        flag.Position.Y = (challengerPosition.Y + challengedPosition.Y) / 2f;
        flag.Position.Z = world.Template.GeoData.GetHeight(flag.Position.AsPositionVector());
        return flag.Spawn(0);
    }

    private void SetFaction(Unit unit, FactionsEnum factionId)
    {
        if (unit?.Faction == null)
            return;
        lock (_factionLock)
        {
            // Keep the original: dependents are synced again after the owner is restored.
            if (!SaveFactions.ContainsKey(unit.ObjId))
                SaveFactions[unit.ObjId] = unit.Faction.Id;
        }
        unit.SetFaction(factionId);
    }

    private void RestoreFaction(Unit owner)
    {
        if (owner?.Faction == null)
            return;

        FactionsEnum originalFaction;
        lock (_factionLock)
        {
            if (!SaveFactions.Remove(owner.ObjId, out originalFaction))
                return;
        }
        owner.SetFaction(originalFaction);
    }

    /// <summary>Gives the owner's active mates and summoned slaves the owner's duel faction.</summary>
    private void SyncDependentsFaction(Character owner, FactionsEnum factionId)
    {
        var world = owner.ParentWorld;
        if (world == null)
            return;

        foreach (var mate in world.GetAllMates())
        {
            if (mate.OwnerObjId == owner.ObjId)
                ApplyFaction(mate, factionId);
        }

        foreach (var slave in world.GetAllSlaves())
        {
            if (slave.OwnerObjId == owner.ObjId)
                ApplyFaction(slave, factionId);
        }
    }

    /// <summary>
    /// Restores the owner's dependents to the owner's real faction. A pet summoned during the
    /// duel spawned with the team faction and is covered too.
    /// </summary>
    private void RestoreDependentsFaction(Character owner)
    {
        var world = owner.ParentWorld;
        if (world == null || owner.Faction == null)
            return;

        foreach (var mate in world.GetAllMates())
        {
            if (mate.OwnerObjId == owner.ObjId)
                ApplyFaction(mate, owner.Faction.Id);
        }

        foreach (var slave in world.GetAllSlaves())
        {
            if (slave.OwnerObjId == owner.ObjId)
                ApplyFaction(slave, owner.Faction.Id);
        }
    }

    /// <summary>
    /// Sets a dependent's faction without saving an original: pets, mates and vehicles copy the
    /// owner's faction when they spawn, so the owner's saved faction is their original.
    /// </summary>
    private static void ApplyFaction(Unit unit, FactionsEnum factionId)
    {
        if (unit?.Faction == null || unit.Faction.Id == factionId)
            return;
        unit.SetFaction(factionId);
    }

    public void DuelStart(Duel duel)
    {
        var id = duel.Challenger.Id;
        try
        {
            lock (duel)
            {
                if (duel.DuelStartTask == null || !_duels.TryGetValue(id, out var currentDuel) || currentDuel != duel)
                    return;

                duel.DuelStartTask = null;
                var world = duel.Challenger.ParentWorld;
                if (world == null || duel.Challenged.ParentWorld != world || duel.DuelFlag.ParentWorld != world)
                {
                    duel.DuelFlag.Delete();
                    DuelCleanUp(id);
                    return;
                }

                duel.Challenger.IsInDuel = true;
                duel.Challenged.IsInDuel = true;
                SetFaction(duel.Challenger, FactionsEnum.RedTeam);
                SyncDependentsFaction(duel.Challenger, FactionsEnum.RedTeam);
                SetFaction(duel.Challenged, FactionsEnum.BlueTeam);
                SyncDependentsFaction(duel.Challenged, FactionsEnum.BlueTeam);

                duel.SendPacketsBoth(new SCDuelStatePacket(duel.Challenger.ObjId, duel.DuelFlag.ObjId));
                duel.SendPacketsBoth(new SCDuelStatePacket(duel.Challenged.ObjId, duel.DuelFlag.ObjId));
                duel.SendPacketsBoth(new SCDuelStartedPacket(duel.Challenger.ObjId, duel.Challenged.ObjId));
                duel.SendPacketsBoth(new SCAreaChatBubblePacket(true, duel.Challenger.ObjId, 543));
                duel.SendPacketsBoth(new SCCombatEngagedPacket(duel.Challenger.ObjId));
                duel.SendPacketsBoth(new SCCombatEngagedPacket(duel.Challenged.ObjId));

                duel.DuelEndTimerTask = new DuelEndTimerTask(duel, duel.Challenger.Id);
                TaskManager.Instance.Schedule(duel.DuelEndTimerTask, TimeSpan.FromMinutes(DuelDurationTime));
                _ = DuelDistanceСheck(duel.Challenger.Id);
                CheckDuelResult(duel);
            }
        }
        catch (Exception e)
        {
            // id is missing in the database
            Logger.Warn($"DuelStart: Id = {id} not found in duels[], error code: {e}");
        }
    }

    public void DuelCancel(Character challenged, uint challengerId, ErrorMessageType errorMessage)
    {
        if (!_duels.TryGetValue(challengerId, out var duel) ||
            duel.Challenger.Id != challengerId || duel.Challenged != challenged)
            return;

        try
        {
            lock (duel)
            {
                if (duel.DuelStarted || !_duels.TryGetValue(challengerId, out var currentDuel) || currentDuel != duel)
                    return;

                duel.DuelAllowed = false;
                if (errorMessage != 0)
                    duel.Challenger.SendErrorMessage(errorMessage);
                Logger.Warn($"DuelCancel: Duel with challengerId={challengerId} canceled, error={errorMessage}");
                DuelCleanUp(challengerId);
            }
        }
        catch (Exception e)
        {
            // id is missing in the database
            Logger.Warn($"DuelCancel: Id={challengerId} not found in duels[], error code: {e}");
        }
    }

    private void DuelCleanUp(uint id)
    {
        try
        {
            var duel = _duels[id];

            duel.Challenger.IsInDuel = false;
            duel.Challenged.IsInDuel = false;

            if (duel.DuelStartTask != null)
            {
                _ = duel.DuelStartTask.Cancel();
                duel.DuelStartTask = null;
            }

            if (duel.DuelEndTimerTask != null)
            {
                _ = duel.DuelEndTimerTask.Cancel();
                duel.DuelEndTimerTask = null;
            }

            DuelRemove(duel);
        }
        catch (Exception e)
        {
            // id is missing in the database
            Logger.Warn($"CleanUpDuel: Id={id} not found in duels[], error code: {e}");
        }
    }

    public void DuelStop(uint id, DuelDetType det, uint loseId = 0)
    {
        if (!_duels.TryGetValue(id, out var duel))
            return;

        try
        {
            lock (duel)
            {
                if (!_duels.TryGetValue(id, out var currentDuel) || currentDuel != duel)
                    return;

                if (duel.DefeatedByHit is { } defeated)
                {
                    det = DuelDetType.Win;
                    loseId = defeated.Id;
                }

                Logger.Warn("DuelStop: Duel ended");
                duel.DuelAllowed = false;
                SendDuelResult(duel, det, loseId);
                if (duel.DuelFlag != null)
                {
                    duel.DuelFlag.Delete();
                    duel.SendPacketsBoth(new SCDoodadRemovedPacket(duel.DuelFlag.ObjId));
                }

                RestoreFaction(duel.Challenger);
                RestoreDependentsFaction(duel.Challenger);
                RestoreFaction(duel.Challenged);
                RestoreDependentsFaction(duel.Challenged);

                duel.Challenger.IsInBattle = false;
                duel.Challenged.IsInBattle = false;

                DuelCleanUp(id);
            }
        }
        catch (Exception e)
        {
            Logger.Warn(e, "Could not finish duel for character {0}", id);
        }
    }

    private static void SendDuelResult(Duel duel, DuelDetType result, uint loserId)
    {
        var challenger = duel.Challenger;
        var challenged = duel.Challenged;
        var loser = loserId == challenger.Id ? challenger : loserId == challenged.Id ? challenged : null;
        var winner = loser == challenger ? challenged : challenger;
        if (result == DuelDetType.Win && loser != null &&
            (loser == duel.DefeatedByHit || (loser.Hp == 1 && winner.Hp > 1)))
        {
            var packet = new SCDuelEndedPacket(winner.Id, loser.Id, winner.ObjId, loser.ObjId, result);

            winner.Buffs.AddBuff((uint)BuffConstants.DuelVictory, winner);
            AchievementManager.Instance.ReportDuelWon(winner);
            duel.SendPacketsBoth(new SCDuelStatePacket(winner.ObjId, 0));
            winner.SendPacket(packet);

            loser.Buffs.AddBuff((uint)BuffConstants.DuelDefeat, loser);
            duel.SendPacketsBoth(new SCDuelStatePacket(loser.ObjId, 0));
            loser.SendPacket(packet);

            Logger.Warn("DuelStop: Winner {0}, loser {1}", winner.Name, loser.Name);
            return;
        }

        duel.SendPacketsBoth(new SCDuelStatePacket(challenger.ObjId, 0));
        duel.SendPacketsBoth(new SCDuelStatePacket(challenged.ObjId, 0));
        if (result == DuelDetType.Draw)
        {
            duel.SendPacketChallenged(new SCDuelEndedPacket(challenger.Id, challenged.Id, challenger.ObjId, challenged.ObjId, result));
            duel.SendPacketChallenger(new SCDuelEndedPacket(challenged.Id, challenger.Id, challenged.ObjId, challenger.ObjId, result));
            Logger.Warn("DuelStop: Draw!");
        }
        else if (loser != null)
        {
            duel.SendPacketsBoth(new SCDuelEndedPacket(winner.Id, loser.Id, winner.ObjId, loser.ObjId, result));
            AchievementManager.Instance.ReportDuelWon(winner);
            Logger.Warn("DuelStop: Winner {0}, loser {1}", winner.Name, loser.Name);
        }
    }

    internal void RecordDecisiveHit(Character loser, Character opponent)
    {
        if (!_duels.TryGetValue(loser.Id, out var duel))
            return;

        lock (duel)
        {
            if (_duels.GetValueOrDefault(loser.Id) != duel || !loser.IsInDuel || !opponent.IsInDuel)
                return;

            if ((duel.Challenger == loser && duel.Challenged == opponent) ||
                (duel.Challenged == loser && duel.Challenger == opponent))
                duel.DefeatedByHit ??= loser;
        }
    }

    internal void CheckDuelResult(Duel duel, DuelResultСheckTask task = null)
    {
        var id = duel.Challenger.Id;
        lock (duel)
        {
            if (_duels.GetValueOrDefault(id) != duel || (task != null && duel.DuelResultСheckTask != task))
                return;

            var defeated = duel.DefeatedByHit ?? (duel.Challenger.Hp <= 1 ? duel.Challenger :
                duel.Challenged.Hp <= 1 ? duel.Challenged : null);
            if (defeated != null)
            {
                duel.DuelResultСheckTask?.Cancel();
                duel.DuelResultСheckTask = null;
                DuelStop(id, DuelDetType.Win, defeated.Id);
                return;
            }

            duel.DuelResultСheckTask = new DuelResultСheckTask(duel);
            TaskManager.Instance.Schedule(duel.DuelResultСheckTask, TimeSpan.FromMilliseconds(Delay));
        }
    }

    public DuelDistance DuelDistanceСheck(uint id)
    {
        try
        {
            var duel = _duels[id];
            // проверяем, сбежали от флага или нет
            var currentDistance = MathUtil.CalculateDistance(duel.DuelFlag.Transform.World.Position, duel.Challenger.Transform.World.Position, true);
            if (currentDistance >= DistanceForSurrender)
            {
                // отключаем таймер
                if (duel.DuelDistanceСheckTask == null)
                    return DuelDistance.ChallengerFar; // сдается тот, кто вызывал на дуэль, т.е. убежал от флага

                _ = duel.DuelDistanceСheckTask.Cancel();
                duel.DuelDistanceСheckTask = null;
                return DuelDistance.ChallengerFar; // сдается тот, кто вызывал на дуэль, т.е. убежал от флага
            }
            // проверяем, сбежали от флага или нет
            currentDistance = MathUtil.CalculateDistance(duel.DuelFlag.Transform.World.Position, duel.Challenged.Transform.World.Position, true);
            if (currentDistance >= DistanceForSurrender)
            {
                // отключаем таймер
                if (duel.DuelDistanceСheckTask == null)
                    return DuelDistance.ChallengedFar; // сдается тот, кого вызвали на дуэль, т.е. убежал от флага

                _ = duel.DuelDistanceСheckTask.Cancel();
                duel.DuelDistanceСheckTask = null;
                return DuelDistance.ChallengedFar; // сдается тот, кого вызвали на дуэль, т.е. убежал от флага
            }

            duel.DuelDistanceСheckTask = new DuelDistanceСheckTask(duel);
            TaskManager.Instance.Schedule(duel.DuelDistanceСheckTask, TimeSpan.FromMilliseconds(Delay));
        }
        catch (Exception e)
        {
            // id is missing in the database
            Logger.Warn($"DistanceСheck: Id={id} not found in duels[], error code: {e}");
            return DuelDistance.Error;  // рядом с флагом
        }
        return DuelDistance.Near;  // рядом с флагом
    }
}
