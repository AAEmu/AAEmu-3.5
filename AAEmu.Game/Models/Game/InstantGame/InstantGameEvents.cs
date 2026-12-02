using System.Numerics;

using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Teleport;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Utils;

namespace AAEmu.Game.Models.Game.InstantGame;

public partial class InstantGame
{
    internal uint OpeningSkillId => _battlefield.RuleSet.UsesSoloRounds ? _battlefield.RuleSet.OpeningKillstreakSkillId : 0;

    internal SkillResult CheckOpeningSkill(Character character)
    {
        lock (_members)
            return CheckOpeningSkill(character, out _);
    }

    private SkillResult CheckOpeningSkill(Character character, out InstantGameTeamMember member)
    {
        member = null;
        if (_round == 0 || _restoringRound || _resultsSent || Environment.TickCount64 < _roundOpensAt ||
            !character.IsOnline || character.IsDead || !ReferenceEquals(character.CurrentInstantGame, this) ||
            !ReferenceEquals(character.ParentWorld, _world) || !_members.TryGetValue(character, out member))
            return SkillResult.InvalidSkill;

        return member.OpeningSkillUsedRound == _round || character.Cooldowns.CheckCooldown(OpeningSkillId)
            ? SkillResult.CooldownTime : SkillResult.Success;
    }

    internal SkillResult UseOpeningSkill(Character character, Skill skill, SkillCaster caster, SkillCastTarget target,
        SkillObject skillObject, out uint errorValue)
    {
        lock (_members)
        {
            var result = CheckOpeningSkill(character, out var member);
            if (result != SkillResult.Success)
            {
                errorValue = 0;
                return result;
            }

            UpdateOpeningSkillOffer(member);
            skill.OnCast = () =>
            {
                member.OpeningSkillUsedRound = _round;
                UpdateOpeningSkillOffer(member);
                RefreshOpeningSkillAfterCooldown(member);
            };
            return skill.Use(character, caster, target, skillObject, false, out errorValue);
        }
    }

    private List<Character> OpenFirstRound()
    {
        List<Character> visitors = [];
        lock (_members)
        {
            if (_resultsSent)
                return visitors;

            if (TracksVisits && !_openingVisitsRecorded && Environment.TickCount64 >= _roundOpensAt)
            {
                _openingVisitsRecorded = true;
                foreach (var character in _players)
                    if (character.IsOnline && _members.ContainsKey(character))
                        visitors.Add(character);
            }

            var openingPhases = _battlefield.RuleSet.OpeningDoodadPhases;
            if (openingPhases.Count > 0)
                foreach (var doodad in _world.GetAllDoodads())
                    if (openingPhases.TryGetValue(doodad.TemplateId, out var phase) && doodad.FuncGroupId != (uint)phase)
                        doodad.DoChangePhase(null, phase);

            if (OpeningSkillId != 0)
                foreach (var member in _members.Values)
                {
                    UpdateOpeningSkillOffer(member);
                    RefreshOpeningSkillAfterCooldown(member);
                }
        }

        return visitors;
    }

    private void UpdateOpeningSkillOffer(InstantGameTeamMember member)
    {
        var character = member.Character;
        var result = CheckOpeningSkill(character, out _);
        if (result == SkillResult.InvalidSkill)
            return;

        var enabled = result == SkillResult.Success;
        if (enabled == member.OpeningSkillOffered)
            return;

        member.OpeningSkillOffered = enabled;
        character.SendPacket(new SCInstantGameKillstreakPacket(_zoneInstanceId, 0, OpeningSkillId, enabled));
    }

    private void RefreshOpeningSkillAfterCooldown(InstantGameTeamMember member)
    {
        if (!member.Character.Cooldowns.Cooldowns.TryGetValue(OpeningSkillId, out var expiresAt))
            return;

        var delay = expiresAt - DateTime.UtcNow;
        if (delay > TimeSpan.Zero)
            After(delay, () =>
            {
                lock (_members)
                    UpdateOpeningSkillOffer(member);
            }, _endGameTokenSource.Token);
    }

    private void AddScore(InstantCorps corps, InstantGameTeamMember scorer, int score)
    {
        var result = scorer.Corps;
        scorer.Score += score;
        BroadcastPacket(new SCInstantGameAddPointPacket(_zoneInstanceId, corps, score, result.Score, 0, scorer.Character.Name));
        if (_battlefield.RuleSet.VictoryScore > 0 && result.Score >= _battlefield.RuleSet.VictoryScore)
        {
            result.State = VictoryState.Win;
            Finish(BattlefieldEndingReason.AchievementScore);
        }
    }

    public void OnKill(object sender, OnKillArgs args)
    {
        if (!_battlefield.RuleSet.UsesSoloRounds && args.Killer is Character killer && args.Victim is Character victim)
            ProcessKill(killer, victim, out _);
    }

    internal void TryHandleRoundDeath(Character victim, Character killer, out SCUnitDeathPacket packet)
    {
        packet = null;
        if (_battlefield.RuleSet.UsesSoloRounds)
            ProcessKill(killer, victim, out packet);
    }

    private void ProcessKill(Character killer, Character victim, out SCUnitDeathPacket packet)
    {
        packet = null;
        lock (_members)
        {
            if (_round == 0 || _resultsSent ||
                !_characterCorps.TryGetValue(killer, out var killerCorps) ||
                !_characterCorps.TryGetValue(victim, out var victimCorps) || killerCorps == victimCorps ||
                !_members.TryGetValue(killer, out var memberKiller) ||
                !_members.TryGetValue(victim, out var memberVictim))
                return;

            var rules = _battlefield.RuleSet;
            var soloRounds = rules.UsesSoloRounds;
            var now = Environment.TickCount64;
            if (soloRounds && (_restoringRound || now < _roundOpensAt))
                return;

            if (soloRounds)
            {
                var elapsed = memberVictim.Deaths == 0 ? 0 : now - _lastRoundCompletedAt;
                packet = SCUnitDeathPacket.ForArenaRound(victim.ObjId, killer, rules.SoloDeathWaitMilliseconds(elapsed),
                    _round == 1, killerCorps);
                _lastRoundCompletedAt = now;
            }

            memberKiller.Kills++;
            memberKiller.Killstreak++;
            memberVictim.Deaths++;
            memberVictim.Killstreak = 0;

            BroadcastPacket(new SCInstantGameKillPacket(_zoneInstanceId, killer, victim, killerCorps, victimCorps,
                (sbyte)memberKiller.Killstreak, memberKiller.Corps.TotalKills,
                soloRounds ? memberVictim.Corps.TotalDeaths : memberVictim.Corps.TotalKills, soloRounds));

            if (soloRounds)
            {
                _restoringRound = true;
                var won = ++memberKiller.Corps.RoundWins;
                BroadcastPacket(new SCInstantGameRoundResultPacket(_zoneInstanceId,
                    BattlefieldEndingReason.AchievementAllKillCorps, killerCorps,
                    _corps1Result.RoundWins, _corps2Result.RoundWins, _round));

                if (rules.EndsSoloMatch(_round, won))
                {
                    memberKiller.Corps.State = VictoryState.Win;
                    Finish(BattlefieldEndingReason.AchievementRoundWinCount);
                }
                else
                    BroadcastPacket(new SCInstantGameUpdateTimePacket(_zoneInstanceId, PacketTime(), ++_round));
            }
            else
            {
                killer.SendPacket(new SCInstantGameKillstreakPacket(_zoneInstanceId, (sbyte)memberKiller.Killstreak, 0, true));
                AddScore(killerCorps, memberKiller, 30);
            }

            var restoreBoth = soloRounds || _battlefield.Id == (uint)InstantGameType.Gladiator;
            var delay = soloRounds ? rules.ResurrectionDelay : 6;
            After(TimeSpan.FromSeconds(delay), () => RestoreAfterKill(killer, victim, restoreBoth));
        }
    }

    private void RestoreAfterKill(Character killer, Character victim, bool restoreBoth)
    {
        lock (_members)
        {
            var startNextRound = _battlefield.RuleSet.UsesSoloRounds && !_resultsSent;
            if (startNextRound)
                RestoreKiller();
            if (victim.IsOnline && _characterCorps.TryGetValue(victim, out var victimCorps))
                RestoreAtSpawn(victim, victimCorps, resurrect: true);
            if (restoreBoth && !startNextRound)
                RestoreKiller();
            _restoringRound = false;
            if (OpeningSkillId != 0 && startNextRound)
                foreach (var member in _members.Values)
                    UpdateOpeningSkillOffer(member);

            void RestoreKiller()
            {
                if (killer.IsOnline && _characterCorps.TryGetValue(killer, out var killerCorps))
                    RestoreAtSpawn(killer, killerCorps, resurrect: killer.IsDead);
            }
        }
    }

    private void RestoreAtSpawn(Character character, InstantCorps corps, bool resurrect)
    {
        var soloRounds = _battlefield.RuleSet.UsesSoloRounds;
        if (!soloRounds || !_resultsSent || resurrect)
        {
            var teleport = soloRounds ? !_resultsSent : !resurrect;
            if (teleport)
                character.DisabledSetPosition = true;

            var spawn = GetSpawn(corps);
            var rotation = GetSpawnRotation(spawn);
            character.Transform.Local.SetPosition(new Vector3(spawn.X, spawn.Y, spawn.Z), rotation);
            WorldManager.Instance.AddVisibleObject(character);
            var heading = rotation.Z.DegToRad();
            if (teleport)
                character.SendPacket(new SCTeleportUnitPacket(soloRounds ? TeleportReason.BattleField : TeleportReason.Portal,
                    0, spawn.X, spawn.Y, spawn.Z, heading));
            if (resurrect)
                character.BroadcastPacket(new SCCharacterResurrectedPacket(character.ObjId, spawn.X, spawn.Y, spawn.Z,
                    heading), true);
        }
        var member = _members.GetValueOrDefault(character);
        if (member != null && _battlefield.RuleSet is { UsesSoloRounds: true, ResetKillstreakAfterRound: true })
        {
            member.Killstreak = 0;
            character.SendPacket(new SCInstantGameKillstreakResetPacket(_zoneInstanceId));
        }
        var protectResurrection = resurrect && member != null && _battlefield.RuleSet.UsesSoloRounds;
        ResetCharacter(character, HasOpeningBuffSelection || protectResurrection ? member : null, protectResurrection);
    }
}
