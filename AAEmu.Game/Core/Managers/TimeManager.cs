using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Managers;

public class TimeManager : Singleton<TimeManager>, IObservable<float>, ITimeManager
{
    private readonly List<IObserver<float>> _observers = [];
    private bool _work;

    /// <summary>
    /// One game day in game seconds.
    /// </summary>
    private const double MaxTimeSeconds = 86400d;

    /// <summary>
    /// Game seconds advanced per real second. The historical tick
    /// (<c>3600 * 0.0016666</c> game seconds every 10 real seconds) is one game minute per
    /// 10 real seconds, i.e. 6 game seconds per real second.
    /// </summary>
    private const double GameSecondsPerRealSecond = 6d;

    /// <summary>
    /// Current game time in game seconds (<c>0..86400</c>).
    /// </summary>
    private double _time;

    /// <summary>
    /// Game seconds added to <c>unixSeconds * 6</c>; initialised from
    /// <see cref="WorldConfig.GameTimeOffset"/> and moved by <see cref="Set"/>.
    /// </summary>
    private double _offsetSeconds;

    /// <summary>
    /// Current game time in hours
    /// </summary>
    /// <returns></returns>
    public float GetTime { get => (float)(_time / 3600d); }

    private float _lastTime;

    private static double UnixNowSeconds() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;

    /// <summary>
    /// Wall-clock-derived game time of day in game seconds.
    /// </summary>
    private static double GameSecondsAt(double unixSeconds, double offsetSeconds)
    {
        var value = unixSeconds * GameSecondsPerRealSecond + offsetSeconds;
        value %= MaxTimeSeconds;
        if (value < 0)
            value += MaxTimeSeconds;
        return value;
    }

    /// <summary>
    /// Game day number, used to keep the day when <see cref="Set"/> moves the time of day.
    /// </summary>
    private static long GameDayAt(double unixSeconds, double offsetSeconds) =>
        (long)Math.Floor((unixSeconds * GameSecondsPerRealSecond + offsetSeconds) / MaxTimeSeconds);

    /// <summary>
    /// Game day number of the current wall-clock mapping (0 = epoch).
    /// </summary>
    public long GetDay() => GameDayAt(UnixNowSeconds(), _offsetSeconds);

    public IDisposable Subscribe(IObserver<float> observer)
    {
        if (_observers.Contains(observer))
            return null;
        _observers.Add(observer);

        return new Unsubscriber<float>(_observers, observer);
    }

    public IDisposable Subscribe(GameConnection connection, IObserver<float> observer)
    {
        connection.SendPacket(new SCDetailedTimeOfDayPacket(GetTime));
        return Subscribe(observer);
    }

    public void Start()
    {
        _offsetSeconds = AppConfiguration.Instance.World?.GameTimeOffset ?? 0d;
        _time = GameSecondsAt(UnixNowSeconds(), _offsetSeconds);
        _lastTime = GetTime;
        _work = true;
        new Thread(Tick) { Name = "TimeManagerThread" }.Start();
    }

    public float Get()
    {
        return (float)_time;
    }

    /// <summary>
    /// Sets the time of day while keeping the current game day.
    /// </summary>
    /// <param name="hours">Hours to set; normalised into <c>[0, 24)</c>.</param>
    public void Set(float hours)
    {
        if (!float.IsFinite(hours))
            return;

        hours = (hours % 24f + 24f) % 24f;

        var unix = UnixNowSeconds();
        var day = GameDayAt(unix, _offsetSeconds);
        _offsetSeconds = day * MaxTimeSeconds + hours * 3600d - unix * GameSecondsPerRealSecond;
        _time = GameSecondsAt(unix, _offsetSeconds);
    }

    public void Stop()
    {
        _work = false;
    }

    private void Tick()
    {
        while (_work)
        {
            // The clock is a function of the wall clock, so it stays continuous across
            // restarts and does not drift with process uptime.
            _time = GameSecondsAt(UnixNowSeconds(), _offsetSeconds);

            new Thread(Push) { Name = "TimeManagerPushThread" }.Start();
            Thread.Sleep(10000);
        }
    }

    private void Push()
    {
        var time = GetTime;
        foreach (var observer in _observers.ToList())
            observer.OnNext(time);
        OnTimeOfDayChange(time, _lastTime);
        _lastTime = time;
    }

    /// <summary>
    /// Time of Day changed
    /// </summary>
    /// <param name="newTime">In-Game time in seconds</param>
    /// <param name="oldTime"></param>
    public void OnTimeOfDayChange(float newTime, float oldTime)
    {
        // TODO: move time to WorldInstance
        if (oldTime > newTime)
            oldTime -= 24f;
        // Only check if it changed at least to the next 6 seconds
        if ((int)Math.Floor(newTime * 600f) == (int)Math.Floor(oldTime * 600f))
            return;

        // Update on all instances
        foreach (var world in WorldManager.Instance.GetWorlds())
        {
            // check all active Npcs to check if their animation needs to be updated
            foreach (var npc in world.GetAllNpcs())
            {
                if (npc.Template.NpcPostureSets.Count <= 1)
                    continue;

                var oldAnim =
                    npc.Template.NpcPostureSets.FirstOrDefault(x => x.StartTodTime <= oldTime)?.AnimActionId ?? 0;
                var newAnim =
                    npc.Template.NpcPostureSets.FirstOrDefault(x => x.StartTodTime <= newTime)?.AnimActionId ?? 0;

                if (oldAnim != newAnim)
                    npc.BroadcastPacket(new SCUnitModelPostureChangedPacket(npc, newAnim, true), false);
            }

            // check all doodad of they have a ToD trigger in the current active group, and try to run it again
            foreach (var doodad in world.GetAllDoodads())
            {
                if (doodad.TemplateId == 2325)
                {
                    // Checking Lamp
                    // Logger.Info($"Checking Lamp");
                }

                if (doodad.CurrentToDTriggers.Count <= 0)
                    continue;

                foreach (var (tod, nextPhase) in doodad.CurrentToDTriggers)
                {
                    if (newTime >= tod && oldTime < tod)
                    {
                        if (nextPhase > 0)
                        {
                            //doodad.DoChangePhase(doodad, nextPhase);
                            doodad.FuncGroupId = (uint)nextPhase;
                            doodad.BroadcastPacket(new SCDoodadPhaseChangedPacket(doodad), true);
                            break;
                        }
                    }
                }
            }
        }
    }

}
