using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;

using NLog;

namespace AAEmu.Game.Core.Managers;

public class InstantGameManager : Singleton<InstantGameManager>, IInstantGameManager
{
    private static readonly Logger _log = LogManager.GetCurrentClassLogger();

    private readonly Dictionary<uint, List<Character>> _matchmakingQueue = [];

    private readonly List<InstantGame> _instantGames = [];

    private readonly Lock _lock = new();

    public void Initialize()
    {
        // 15 seconds between each matchmaking query
        TickManager.Instance.OnTick.Subscribe(BattlefieldTick, TimeSpan.FromSeconds(15));
    }

    public void ApplyToBattlefield(uint battlefieldId, InstantCorps corps, Character character)
    {
        lock (_lock)
        {
            if (character is not { IsOnline: true, CurrentInstantGame: null })
                return;

            if (!_matchmakingQueue.TryGetValue(battlefieldId, out var applicants))
            {
                if (BattlefieldGameData.Instance.GetBattlefield(battlefieldId) == null)
                {
                    _log.Warn(
                        "[Matchmaking] Failed to add player {0} to matchmaking queue for battlefield {1}; battlefield does not exist",
                        character.Name, battlefieldId);
                    return;
                }
                applicants = [];
                _matchmakingQueue.Add(battlefieldId, applicants);
            }

            if (applicants.Contains(character))
                return;

            // A new session replaces any stale application for the same character.
            var previousSession = applicants.Find(applicant => applicant.Id == character.Id);
            if (previousSession != null)
                RemoveApplications(previousSession);

            character.Events.OnDisconnect -= OnApplicantDisconnect;
            character.Events.OnDisconnect += OnApplicantDisconnect;
            applicants.Add(character);
            if (!character.IsOnline)
            {
                RemoveApplications(character);
                return;
            }
        }

        _log.Trace("[Matchmaking] Added player {0} to battlefield {1}", character.Name, battlefieldId);
        character.SendPacket(new SCAppliedToInstantGamePacket(battlefieldId, corps));
    }

    public void WithdrawFromBattlefield(Character character)
    {
        if (character == null)
            return;

        lock (_lock)
        {
            RemoveApplications(character);
            character.CurrentInstantGame?.RemovePlayer(character);
        }
    }

    private void OnApplicantDisconnect(object sender, OnDisconnectArgs args)
    {
        lock (_lock)
            RemoveApplications(args.Player);
    }

    private void RemoveApplications(Character character)
    {
        foreach (var applicants in _matchmakingQueue.Values)
            applicants.Remove(character);

        character.Events.OnDisconnect -= OnApplicantDisconnect;
    }

    private void CheckMatchmakingQueue(uint battlefieldId, List<Character> applicants)
    {
        for (var index = applicants.Count - 1; index >= 0; index--)
        {
            var applicant = applicants[index];
            if (!applicant.IsOnline || applicant.CurrentInstantGame != null)
                RemoveApplications(applicant);
        }

        if (applicants.Count == 0)
            return;

        var game = _instantGames.Find(candidate =>
            candidate.BattlefieldId == battlefieldId && !candidate.HasStarted && !candidate.IsFull);
        if (game == null)
        {
            var battlefield = BattlefieldGameData.Instance.GetBattlefield(battlefieldId);
            if (battlefieldId != (uint)InstantGameType.DrillCamp && applicants.Count < battlefield.RuleSet.CorpsSize * 2)
                return;

            game = new InstantGame(battlefield);
            _instantGames.Add(game);
        }

        while (applicants.Count > 0 && !game.IsFull && !game.HasStarted)
        {
            var applicant = applicants[0];
            RemoveApplications(applicant);
            if (!applicant.IsOnline || applicant.CurrentInstantGame != null)
                continue;

            game.AddPlayer(applicant, game.GetCorps());
            // The session could have disconnected between leaving the queue and enrolling.
            if (!applicant.IsOnline)
                game.RemovePlayer(applicant);
        }
    }

    public bool PlayerCanEnter(Character character)
    {
        if (character != null)
        {
            // TODO: Not in jury, not in duel, not in jail conditions
            if (character.IsInBattle)
                return false; // In Combat
            else if (character.Transform.InstanceId != WorldManager.DefaultInstanceId)
                return false; // In an instanced world (Dungeon or Mirage)
            else if (character.IsDead)
                return false; // Is dead
            else if (character.Inventory.Equipment.GetItemBySlot(26) != null)
                return false; // Tradepack equipped
            else if (character.Buffs.CheckBuff(2385))
                return false; // Rebirth trauma is active
            else if (WorldManager.Instance.GetWorld(character.Transform.InstanceId)?.SlaveManager.GetActiveSlaveByOwnerObjId(character.ObjId) != null)
                return false; // Vehicle or boat is summoned
            else
                return true;
        }
        return false; // Character is null
    }

    public void BattlefieldTick(TimeSpan delta)
    {
        lock (_lock)
        {
            foreach (var (bfId, players) in _matchmakingQueue)
            {
                CheckMatchmakingQueue(bfId, players);
            }
        }
    }

    public void RemoveGame(InstantGame game)
    {
        lock (_lock)
        {
            _instantGames.Remove(game);
        }
    }
}
