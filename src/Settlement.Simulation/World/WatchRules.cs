using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The night watch (realism stage С4): who keeps it, how far each sees in the dark, what is still a secret.
/// Pure functions of the state; <see cref="Systems.WatchSystem"/> does the noticing.
/// </summary>
public static class WatchRules
{
    public static WatchSettings Settings(GameWorld w) => w.Defs.Threats.Watch;

    /// <summary>The hours the village sleeps. Without sleep or without the rules of the watch it never is night in this sense.</summary>
    public static bool IsNight(GameWorld w, double seconds)
    {
        if (!Settings(w).Enabled || !SleepRules.Settings(w).Enabled) return false;
        var (bed, wake) = SleepRules.Hours(w, seconds);
        return w.DayPosition(seconds) is var now && (now >= bed || now < wake);
    }

    /// <summary>Nobody has noticed these enemies yet.</summary>
    public static bool IsUnseen(GameWorld w, Enemy e)
    {
        foreach (var r in w.Raids)
            if (r.Id == e.Raid) return r.Unseen;
        return false;
    }

    public static int EnemiesSeen(GameWorld w) => w.EnemyCount == 0 ? 0 : w.Enemies.Count(e => !IsUnseen(w, e));

    /// <summary>Belongs to the night watch: works by night, sleeps by day.</summary>
    public static bool Keeps(GameWorld w, Settler s) =>
        s is { IsSoldier: false, Workplace: { } job } && Settings(w).Enabled && SleepRules.Settings(w).Enabled
        && w.GetBuilding(job) is { } at && w.Defs.Building(at.DefId).Alarm is not null && w.IsComplete(job);

    /// <summary>On watch now, on its feet.</summary>
    public static bool IsOnWatch(GameWorld w, Settler s) =>
        w.Night && Keeps(w, s) && s is { Embassy: null, Carrier: null } && !SleepRules.IsAsleep(s) && !SleepRules.LiesDown(s);

    public static bool HasTorch(GameWorld w, Settler s) => IsOnWatch(w, s) && !s.Hiding && !IsRinger(w, s);

    /// <summary>The eldest of the watch sits by the bell, the others walk.</summary>
    public static bool IsRinger(GameWorld w, Settler s) =>
        s.Workplace is { } job && w.GetState(job) is { } state
        && state.Workers.Select(w.GetSettler).OfType<Settler>().Where(o => o.Wound is null && o.Disease is null).OrderBy(o => o.Born).ThenBy(o => o.Id.Value).FirstOrDefault() == s;

    /// <summary>Somebody of the watch is by this bell now.</summary>
    public static bool IsManned(GameWorld w, BuildingId bell)
    {
        if (w.GetState(bell) is not { } state || w.AccessPoint(bell) is not { } door) return false;
        foreach (var id in state.Workers)
            if (w.GetSettler(id) is { } s && IsOnWatch(w, s) && s.Position.DistanceTo(door) <= w.Defs.Population.InteractDistance + 1) return true;
        return false;
    }

    /// <summary>How far somebody notices an enemy by night.</summary>
    public static double Sight(GameWorld w, Settler s)
    {
        var rules = Settings(w);
        if (s.Nursed) return 0;
        if (s.Soldier is { OnDuty: true } soldier) return soldier.Resting ? rules.Asleep : rules.Post;
        if (IsOnWatch(w, s)) return IsRinger(w, s) && w.AccessPoint(s.Workplace!.Value) is { } door && s.Position.DistanceTo(door) <= w.Defs.Population.InteractDistance + 1 ? rules.Bell : rules.Torch * CraftRules.WatchSight(w);
        return SleepRules.IsAsleep(s) || SleepRules.LiesDown(s) || s.Hiding ? rules.Asleep : rules.Awake;
    }

    /// <summary>The first who notices this enemy now, those who see farthest first.</summary>
    public static Settler? Spotter(GameWorld w, Enemy e)
    {
        var quiet = w.Defs.Enemy(e.DefId).Behavior is EnemyBehavior.Thief or EnemyBehavior.Haunter or EnemyBehavior.Lurker; // no noise to wake anybody
        Settler? best = null;
        var most = 0.0;
        foreach (var s in w.Settlers)
        {
            var sight = Sight(w, s);
            if (sight <= most || quiet && sight <= Settings(w).Asleep) continue;
            if (s.Position.DistanceTo(e.Position) <= w.InSight(sight)) (best, most) = (s, sight);
        }
        return best;
    }

    /// <summary>Who notices a fire in this building: whoever lives there, or anybody awake who sees its glow.</summary>
    public static Settler? SpotterOfFire(GameWorld w, Building b) =>
        w.Settlers.FirstOrDefault(s => !s.Nursed && s.Embassy is null
            && (s.Home == b.Id && s.Position.DistanceTo(b.Position) <= Settings(w).Awake
                || Sight(w, s) > Settings(w).Asleep && s.Position.DistanceTo(b.Position) <= w.InSight(Settings(w).Fire)));

    public static bool IsThief(GameWorld w, Enemy e) => w.Defs.Enemy(e.DefId).Behavior == EnemyBehavior.Thief;

    /// <summary>
    /// The next house on the round: they lie around the bell, and the watchman goes from one to the next by the angle,
    /// at least an eighth of the circle on.
    /// </summary>
    public static Vec2? NextStop(GameWorld w, Settler s, Building bell)
    {
        double Angle(Vec2 p) => Math.Atan2(p.Y - bell.Position.Y, p.X - bell.Position.X);
        var region = w.Nav.RegionOf(s.Position);
        var from = Angle(s.Position);
        Vec2? next = null;
        var least = double.MaxValue;
        foreach (var b in w.Buildings)
        {
            var def = w.Defs.Building(b.DefId);
            if (b.Id == bell.Id || def.Walkable || def.Wall || def.Gate || b.Position.DistanceTo(bell.Position) > Settings(w).Beat) continue;
            if (w.AccessPoint(b.Id) is not { } door || w.Nav.RegionOf(door) != region) continue;
            var turn = Angle(door) - from;
            while (turn < Math.PI / 4) turn += Math.Tau;
            if (turn < least) (next, least) = (door, turn);
        }
        return next;
    }

    /// <summary>Those who come by night are not seen crossing half the map: they step out of the dark on their way in.</summary>
    public static Vec2 OutOfTheDark(GameWorld w, Vec2 edge, double from)
    {
        if (Pathfinder.FindPath(w.EnemyNav, edge, w.SettlementHeart()) is not { Count: > 0 } way) return edge;
        way.Insert(0, edge);
        for (var i = way.Count - 1; i > 0; i--)
        {
            var step = way[i].DistanceTo(way[i - 1]);
            if (step >= from) return way[i] + (way[i - 1] - way[i]) * (from / step) is var p && w.EnemyNav.IsGround(p) ? p : way[i - 1];
            from -= step;
        }
        return edge;
    }
}
