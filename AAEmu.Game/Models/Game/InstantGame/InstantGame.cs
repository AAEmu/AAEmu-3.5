using System.Numerics;

using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Utils;

using NLog;

namespace AAEmu.Game.Models.Game.InstantGame;

public partial class InstantGame
{
    private const int OpeningCountdownMs = 20_000;
    private const int ArenaRegionNeighborhoodSize = 3;
    private static readonly Logger _log = LogManager.GetCurrentClassLogger();

    private readonly List<Character> _players;
    private readonly Dictionary<Character, InstantCorps> _characterCorps;

    private readonly InstantGameTeamResult _corps1Result;
    private readonly InstantGameTeamResult _corps2Result;
    private readonly Dictionary<Character, InstantGameTeamMember> _members;

    private readonly WorldInstance _world;
    private readonly Battlefield _battlefield;
    private readonly ZoneInstanceId _zoneInstanceId;
    private readonly ulong _qualifiedId;

    private readonly CancellationTokenSource _endGameTokenSource;
    private CancellationTokenSource _unearnedWinTokenSource;
    private int _round;
    private long _roundOpensAt;
    private long _lastRoundCompletedAt;
    private bool _restoringRound;
    private bool _resultsSent;
    private bool _openingVisitsRecorded;

    private bool TracksVisits => _battlefield.RuleSet.UsesSoloRounds && (_battlefield.Id is 7 or 13);

    public InstantGame(Battlefield battlefield)
    {
        _battlefield = battlefield;
        _players = [];

        _members = new Dictionary<Character, InstantGameTeamMember>();
        _corps1Result = new InstantGameTeamResult(VictoryState.Lose, _battlefield.RuleSet.Corps1FactionId);
        _corps2Result = new InstantGameTeamResult(VictoryState.Lose, _battlefield.RuleSet.Corps2FactionId);

        _characterCorps = new Dictionary<Character, InstantCorps>();

        var worldTemplate = WorldManager.Instance.GetWorldTemplateByZoneKey(_battlefield.ZoneKey);
        var hasOpeningDoodads = _battlefield.RuleSet.OpeningDoodadPhases.Count > 0;
        _world = WorldManager.Instance.CreateWorldInstance(worldTemplate, 0,
            regionNeighborhoodSize: hasOpeningDoodads ? ArenaRegionNeighborhoodSize : WorldManager.DefaultRegionNeighborhoodSize);
        if (hasOpeningDoodads)
            _world.SpawnManager.SpawnStaticDoodads();
        _zoneInstanceId = new ZoneInstanceId(_battlefield.ZoneKey, _world.Id);
        _qualifiedId = HasOpeningBuffSelection ? ((ulong)_world.Id << 32) | PacketTime() : 1;

        _endGameTokenSource = new CancellationTokenSource();
    }

    public void AddPlayer(Character character, InstantCorps corps)
    {
        lock (_members)
        {
            if (_players.Contains(character))
                RemovePlayer(character);

            _players.Add(character);
            _characterCorps.Add(character, corps);
            character.CurrentInstantGame = this;
            character.Events.OnDisconnect += OnPlayerDisconnect;
            character.SendPacket(new SCInviteToInstantGamePacket(_zoneInstanceId, _battlefield.RuleSet.Id, corps, _qualifiedId));
        }

        // A returning participant cancels a pending default-win forfeit.
        CancelUnearnedWin();
    }

    public bool RemovePlayer(Character character)
    {
        if (character == null)
            return false;

        lock (_members)
        {
            if (!_players.Remove(character))
                return false;

            _characterCorps.Remove(character);
            character.Events.OnKill -= OnKill;
            character.Events.OnDisconnect -= OnPlayerDisconnect;
            character.CurrentInstantGame = null;

            if (_members.TryGetValue(character, out var member))
            {
                if (_battlefield.RuleSet.UsesSoloRounds)
                    RemoveMatchEffects(member);
                if (!character.IsOnline && character.OriginFaction is { } faction)
                {
                    character.Faction = faction;
                    character.FactionName = character.OriginFactionName;
                }
                if (_round == 0)
                {
                    _members.Remove(character);
                    member.Corps.Members.Remove(member);
                }
            }
        }

        // A started match with one corps emptied schedules the unearned-win forfeit.
        CheckUnearnedWin();
        return true;
    }

    /// <summary>
    /// Schedules (or keeps) the default-win forfeit when one corps has no participants left,
    /// and cancels it when both corps are populated again.
    /// </summary>
    private void CheckUnearnedWin()
    {
        var seconds = _battlefield.RuleSet.TimeUnearnedWin;
        if (seconds <= 0)
            return;

        GetEmptyOpponent(out var forfeit);
        if (!forfeit)
        {
            CancelUnearnedWin();
            return;
        }
        CancellationToken token;
        lock (_members)
        {
            if (_unearnedWinTokenSource != null)
                return;
            _unearnedWinTokenSource = new CancellationTokenSource();
            token = _unearnedWinTokenSource.Token;
        }

        // Inform the remaining participants of the forfeit countdown.
        BroadcastPacket(new SCInstantGameRemainTimePacket((uint)(Math.Max(0, seconds) * 1000)));

        After(TimeSpan.FromSeconds(seconds), () =>
        {
            lock (_members)
            {
                _unearnedWinTokenSource?.Dispose();
                _unearnedWinTokenSource = null;

                if (_resultsSent || !HasStarted)
                    return;

                var winnerNow = GetEmptyOpponent(out var stillForfeit);
                if (!stillForfeit)
                    return;

                if (winnerNow == InstantCorps.Corps1)
                {
                    _corps1Result.State = VictoryState.Win;
                    _corps2Result.State = VictoryState.Lose;
                }
                else
                {
                    _corps1Result.State = VictoryState.Lose;
                    _corps2Result.State = VictoryState.Win;
                }

                Finish(BattlefieldEndingReason.UnearnedWin);
            }
        }, token);
    }

    /// <summary>
    /// The corps that wins by the opponent emptying. <paramref name="forfeit"/> is false unless
    /// exactly one corps has no participants and the other still has some.
    /// </summary>
    private InstantCorps GetEmptyOpponent(out bool forfeit)
    {
        lock (_members)
        {
            var corps1 = 0;
            var corps2 = 0;
            foreach (var corps in _characterCorps.Values)
            {
                if (corps == InstantCorps.Corps1)
                    corps1++;
                else if (corps == InstantCorps.Corps2)
                    corps2++;
            }

            var winner = InstantGameForfeitRules.EmptyOpponent(corps1, corps2, HasStarted, _resultsSent);
            forfeit = winner != InstantCorps.Invalid;
            return winner;
        }
    }

    private void CancelUnearnedWin()
    {
        lock (_members)
        {
            if (_unearnedWinTokenSource == null)
                return;
            _unearnedWinTokenSource.Cancel();
            _unearnedWinTokenSource.Dispose();
            _unearnedWinTokenSource = null;
        }
    }

    private void OnPlayerDisconnect(object sender, OnDisconnectArgs args) => RemovePlayer(args.Player);

    public bool IsFull
    {
        get { lock (_members) return _players.Count == _battlefield.RuleSet.CorpsSize * 2; }
    }

    internal bool HasStarted
    {
        get { lock (_members) return _round != 0; }
    }

    public uint BattlefieldId => _battlefield.Id;
    private bool HasOpeningBuffSelection => _battlefield.RuleSet.UsesSoloRounds && _battlefield.PickBuffIds.Count > 0;

    internal void PickBuff(Character character, uint buffId, ulong qualifiedId)
    {
        lock (_members)
        {
            if (!HasOpeningBuffSelection || _resultsSent || _round != 1 || Environment.TickCount64 >= _roundOpensAt ||
                qualifiedId != _qualifiedId || !character.IsOnline || character.IsDead ||
                !_characterCorps.ContainsKey(character) || !_members.TryGetValue(character, out var member) ||
                member.HasPickedBuff || !_battlefield.PickBuffIds.Contains(buffId))
                return;

            if (character.Buffs is Buffs buffs)
                member.HasPickedBuff = buffs.TryAddBuff(buffId, character, member);
        }
    }

    public InstantCorps GetCorps()
    {
        lock (_members)
        {
            var corps1 = 0;
            foreach (var corps in _characterCorps.Values)
                if (corps == InstantCorps.Corps1)
                    corps1++;
            var corps2 = _characterCorps.Count - corps1;
            if (_battlefield.Id == (uint)InstantGameType.Gladiator)
            {
                if (corps1 == 0)
                    return InstantCorps.Corps1;
                if (corps2 == 0)
                    return InstantCorps.Corps2;
                return InstantCorps.Invalid;
            }
            return corps2 > corps1 ? InstantCorps.Corps1 : InstantCorps.Corps2;
        }
    }

    public void PlayerInviteResponse(Character character, bool joins, ulong qualifierId)
    {
        if (!joins)
        {
            // Next room, remove from current game then readd to requeue
            InstantGameManager.Instance.WithdrawFromBattlefield(character);
            InstantGameManager.Instance.ApplyToBattlefield(_battlefield.Id, InstantCorps.Any, character);
            return;
        }

        lock (_members)
        {
            if (!_characterCorps.TryGetValue(character, out var corps))
                return;
            if (character.Transform.InstanceId == _world.Id)
                return;
            var spawn = GetSpawn(corps);
            character.MainWorldPosition ??= character.Transform.CloneDetached(character);
            MoveCharacterToWorld(character, _world.Id, _battlefield.ZoneKey, new Vector3(spawn.X, spawn.Y, spawn.Z),
                GetSpawnRotation(spawn));
        }
    }

    public void OnEnterWorld(Character character, ulong qualifierId)
    {
        lock (_members)
        {
            if (_members.ContainsKey(character) || !_characterCorps.TryGetValue(character, out var corps))
                return;

            var result = corps == InstantCorps.Corps1 ? _corps1Result : _corps2Result;
            character.SendPacket(new SCInstantGameJoinedPacket(_zoneInstanceId, corps, _battlefield.RuleSet));
            character.SetFaction((FactionsEnum)result.FactionId);
            character.Events.OnKill += OnKill;

            var member = new InstantGameTeamMember { Character = character, Corps = result };
            _members.Add(character, member);
            result.Members.Add(member);
            if (_members.Count == _battlefield.RuleSet.CorpsSize * 2)
                Start();
        }
    }

    private void Start()
    {
        _round = 1;
        _roundOpensAt = Environment.TickCount64 + OpeningCountdownMs;
        BroadcastPacket(new SCInstantGameReadyPacket(_zoneInstanceId));
        if (HasOpeningBuffSelection)
        {
            ResetPlayersForStart();
            _roundOpensAt = Environment.TickCount64 + OpeningCountdownMs;
        }
        var now = PacketTime();
        BroadcastPacket(new SCInstantGameStartPacket(_zoneInstanceId, now + OpeningCountdownMs, now));

        if (TracksVisits || OpeningSkillId != 0 || _battlefield.RuleSet.OpeningDoodadPhases.Count > 0)
            After(TimeSpan.FromMilliseconds(OpeningCountdownMs), () =>
            {
                var now = DateTime.UtcNow;
                foreach (var character in OpenFirstRound())
                    character.RecordArenaVisit((int)_battlefield.ZoneKey, _battlefield.Id, now);
            }, _endGameTokenSource.Token);
        if (!HasOpeningBuffSelection)
            After(TimeSpan.FromSeconds(3), ResetPlayersForStart);
        After(TimeSpan.FromMinutes(_battlefield.RuleSet.TimePlaying), () =>
        {
            lock (_members)
            {
                if (!_battlefield.RuleSet.UsesSoloRounds)
                {
                    Finish(BattlefieldEndingReason.AchievementScore);
                    return;
                }

                var matchTied = _corps1Result.RoundWins == _corps2Result.RoundWins;
                if (matchTied)
                    _corps1Result.State = _corps2Result.State = VictoryState.Draw;
                else
                    (_corps1Result.RoundWins > _corps2Result.RoundWins ? _corps1Result : _corps2Result).State = VictoryState.Win;
                Finish(matchTied ? BattlefieldEndingReason.TimeoverDraw : BattlefieldEndingReason.TimeoverCompareRoundWinCount);
            }
        }, _endGameTokenSource.Token);
    }

    private void ResetPlayersForStart()
    {
        lock (_members)
        {
            if (_resultsSent)
                return;

            foreach (var character in _players.ToArray())
            {
                if (!character.IsOnline)
                    continue;

                ResetCharacter(character);
                if (HasOpeningBuffSelection && _members.TryGetValue(character, out var member) && character.Buffs is Buffs buffs)
                    buffs.TryAddBuff((uint)BuffConstants.BattlefieldParticipant, character, member);
            }
        }
    }

    private static uint PacketTime() => (uint)(Environment.TickCount & int.MaxValue);

    private static void After(TimeSpan delay, Action action, CancellationToken token = default)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            action();
        });
    }

    private void Finish(BattlefieldEndingReason reason)
    {
        CancelUnearnedWin();

        if (_resultsSent)
            return;

        _resultsSent = true;
        _endGameTokenSource.Cancel();
        AwardArenaRanking();
        BroadcastPacket(new SCInstantGameEndPacket(_zoneInstanceId, reason, _corps1Result, _corps2Result,
            _battlefield.RuleSet));
        if (HasOpeningBuffSelection)
            foreach (var member in _members.Values)
                RemoveMatchEffects(member);
        After(TimeSpan.FromMinutes(_battlefield.RuleSet.TimeEnding), DestroyInstantGame);

        if (_battlefield.ParticipationRewardItemId is > 0 and var rewardId)
            foreach (var character in _players.ToArray())
                if (_members.TryGetValue(character, out var member) && member.Corps.State is VictoryState.Win or VictoryState.Lose)
                    SendParticipationReward(character, rewardId);
    }

    /// <summary>
    /// Credits the arena ranking board once per finished match. The rule set authors separate
    /// win/loss/draw points; a non-Gladiator battlefield keeps its own zone group and is filtered
    /// out by the board's zone check.
    /// </summary>
    private void AwardArenaRanking()
    {
        var zone = ZoneManager.Instance.GetZoneByKey(_battlefield.ZoneKey);
        if (zone == null || zone.GroupId == 0)
            return;

        foreach (var character in _players.ToArray())
        {
            if (!_members.TryGetValue(character, out var member))
                continue;

            var points = member.Corps.State switch
            {
                VictoryState.Win => _battlefield.RuleSet.RankWinPoint,
                VictoryState.Lose => _battlefield.RuleSet.RankLosePoint,
                VictoryState.Draw => _battlefield.RuleSet.RankDrawPoint,
                _ => _battlefield.RuleSet.RankInvalidPoint
            };
            var wins = member.Corps.State == VictoryState.Win ? 1 : 0;
            if (points != 0 || wins != 0)
                RankingManager.Instance.RecordArena(character, zone.GroupId, points, wins);
        }
    }

    private static void SendParticipationReward(Character character, uint rewardId)
    {
        var now = DateTime.UtcNow;
        var mail = new BaseMail
        {
            MailType = MailType.BattlefieldReward,
            Title = "title",
            ReceiverName = character.Name,
            Header = { ReceiverId = character.Id, SenderName = ".battlefieldreward", Status = MailStatus.Unread },
            Body = { Text = "body", SendDate = now, RecvDate = now }
        };

        try
        {
            if (!mail.SendWithItem(character.Inventory.MailAttachments, rewardId, 1))
                _log.Warn("Could not send battlefield reward {0} to character {1}", rewardId, character.Id);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "Could not send battlefield reward {0} to character {1}", rewardId, character.Id);
        }
    }

    private static void RemoveMatchEffects(InstantGameTeamMember member)
    {
        if (member.Character.Buffs is Buffs buffs)
            buffs.RemoveEffects(effect => ReferenceEquals(effect.LifetimeScope, member));
    }

    private void DestroyInstantGame()
    {
        CancelUnearnedWin();
        Character[] players;
        lock (_members)
            players = [.. _players];
        foreach (var character in players)
            LeaveInstantGame(character);

        WorldManager.Instance.RemoveWorld(_world.Id);
        InstantGameManager.Instance.RemoveGame(this);
        _endGameTokenSource.Dispose();
    }

    public void LeaveInstantGame(Character character)
    {
        lock (_members)
        {
            if (!RemovePlayer(character) || !character.IsOnline)
                return;
            if (character.OriginFaction is { } faction)
                character.SetFaction(faction.Id);
            if (character.MainWorldPosition is not { } returnPosition)
            {
                _log.Warn($"Character {character.Name} ({character.Id}) does not have MainWorldPosition when leaving instant game!");
                return;
            }

            var destination = returnPosition.World;
            MoveCharacterToWorld(character, returnPosition.InstanceId, returnPosition.ZoneId, destination.Position, destination.Rotation);
            character.MainWorldPosition = null;
        }
    }

    private static void MoveCharacterToWorld(Character character, uint instanceId, uint zoneId, Vector3 position, Vector3 rotation)
    {
        character.DisabledSetPosition = true;
        character.CurrentTarget = null;
        WorldManager.RemoveVisibleObject(character);
        character.ParentWorld?.RemoveObject(character);

        character.Transform.DetachAll();
        character.Transform.InstanceId = instanceId;
        character.Transform.ZoneId = zoneId;
        character.Transform.Local.SetPosition(position, rotation);
        character.ParentWorld.AddObject(character);

        character.SendPacket(new SCLoadInstancePacket(instanceId, zoneId, position.X, position.Y, position.Z,
            rotation.X.DegToRad(), rotation.Y.DegToRad(), rotation.Z.DegToRad()));
        character.Show();
    }

    private Point GetSpawn(InstantCorps corps) =>
        corps == InstantCorps.Corps1 ? _battlefield.Spawns.Corps1Spawn : _battlefield.Spawns.Corps2Spawn;

    private static Vector3 GetSpawnRotation(Point spawn) => new(
        (float)MathUtil.ConvertSbyteDirectionToDegree(spawn.RotationX),
        (float)MathUtil.ConvertSbyteDirectionToDegree(spawn.RotationY),
        (float)MathUtil.ConvertSbyteDirectionToDegree(spawn.RotationZ));

    private static void ResetCharacter(Character character, InstantGameTeamMember preserveEffectsOf = null,
        bool protectResurrection = false)
    {
        character.Hp = character.MaxHp;
        character.Mp = character.MaxMp;
        var points = new SCUnitPointsPacket(character.ObjId, character.Hp, character.Mp, character.HighAbilityRsc);
        if (!protectResurrection)
            character.BroadcastPacket(points, true);

        if (preserveEffectsOf != null && character.Buffs is Buffs buffs)
            buffs.RemoveEffects(effect => !ReferenceEquals(effect.LifetimeScope, preserveEffectsOf));
        else
            character.Buffs.RemoveAllEffects();

        if (protectResurrection)
        {
            if (character.Buffs is Buffs revivalBuffs)
                revivalBuffs.TryAddBuff((uint)BuffConstants.TeleportProtection, character, preserveEffectsOf);
            character.BroadcastPacket(points, true);
        }

        character.ResetAllSkillCooldowns(false);
    }

    public void BroadcastPacket(GamePacket packet)
    {
        lock (_members)
        {
            foreach (var player in _players.ToArray())
                if (player.IsOnline)
                    player.SendPacket(packet);
        }
    }
}
