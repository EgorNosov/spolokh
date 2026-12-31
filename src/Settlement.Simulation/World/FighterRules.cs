using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;

namespace Settlement.Simulation.World;

/// <summary>Who is good against whom, and what a big shield is worth under arrows (stage "New troops", Д3). Numbers: military.json, "units".</summary>
public static class FighterRules
{
    /// <summary>How many times harder such a soldier strikes such an enemy.</summary>
    public static double Against(UnitDef unit, string kind) => unit.Against.GetValueOrDefault(kind, 1);

    /// <summary>The blow of a settler against this very enemy, before its armour.</summary>
    public static double Attack(GameWorld w, Settler s, EnemyDef foe) =>
        w.AttackOf(s) * (s.Soldier is { } q ? Against(w.Defs.Unit(q.Unit), foe.Kind) * q.Gear.Aggregate(1.0, (x, g) => x * (GearRules.Def(w, g.Item)?.Against.GetValueOrDefault(foe.Kind, 1) ?? 1)) : 1);

    /// <summary>Whose shield covers this place from arrows, the best one; null = nobody's. Whoever runs or sits in a tower covers nobody.</summary>
    public static ShieldDef? ShieldOver(GameWorld w, Vec2 at)
    {
        ShieldDef? best = null;
        foreach (var s in w.Settlers)
            if (s is { Soldier: { Broken: false, GarrisonedIn: null } q, Health: > 0, Embassy: null } && w.Defs.Unit(q.Unit).Shield is { } shield
                && shield.Arrows > (best?.Arrows ?? 0) && s.Position.DistanceTo(at) <= shield.Radius) best = shield;
        return best;
    }

    /// <summary>The share of a blow that gets through a shield: an arrow from afar is stopped, a blade at hand is not.</summary>
    internal static double PastShields(GameWorld w, Enemy e, EnemyDef def, Settler victim) =>
        TroopRules.Shoots(w, def) && e.Position.DistanceTo(victim.Position) > w.Defs.Military.MeleeRange
            ? 1 - Math.Max(ShieldOver(w, victim.Position)?.Arrows ?? 0, WallOf(w, victim)?.Arrows ?? 0) : 1;

    /// <summary>The wall of shields this soldier stands in (Д4): enough shield-bearers side by side and enemy archers near enough to shoot; null = none.</summary>
    public static ShieldWallDef? WallOf(GameWorld w, Settler s)
    {
        if (!Bears(s) || w.Defs.Unit(s.Soldier!.Unit).Shield is not { Wall: { } wall } shield || w.EnemyCount == 0) return null;
        if (!w.Enemies.Any(e => !e.Leaving && w.Defs.Enemy(e.DefId) is var def && TroopRules.Shoots(w, def) && !WatchRules.IsUnseen(w, e) && e.Position.DistanceTo(s.Position) <= def.Range + shield.Radius)) return null;
        return w.Settlers.Count(o => Bears(o) && w.Defs.Unit(o.Soldier!.Unit).Shield?.Wall is not null && o.Position.DistanceTo(s.Position) <= shield.Radius) >= wall.From ? wall : null;
    }

    private static bool Bears(Settler s) => s is { Soldier: { Broken: false, GarrisonedIn: null }, Health: > 0, Embassy: null };

    /// <summary>Soldiers who are better than usual against such an enemy, the best first.</summary>
    public static IReadOnlyList<UnitDef> BestAgainst(DefDatabase defs, EnemyDef foe) =>
        [.. defs.Units.Where(u => Against(u, foe.Kind) > 1).OrderByDescending(u => Against(u, foe.Kind) * u.Attack)];
}

/// <summary>Arrows that stick in the walls after a fight, and those who gather them (Д3). Numbers: military.json, "arrows".</summary>
public static class ArrowRules
{
    public static ArrowSettings Settings(GameWorld w) => w.Defs.Military.Arrows;

    /// <summary>An arrow is shot. Now and then it goes past and sticks in the nearest wooden building by its mark.</summary>
    internal static void Shoot(GameWorld w, EventBus events, Vec2 from, Vec2 to, double now)
    {
        events.Publish(new ArrowShot(from, to));
        var rules = Settings(w);
        if (rules.Sticks <= 0) return;
        var rng = new DeterministicRng(w.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)Math.Round(now * 1e6)) ^ (0xBF58476D1CE4E5B9UL * (ulong)(long)Math.Round((from.X * 7919 + from.Y) * 1000)) ^ 0xA2205UL);
        if (rng.NextDouble() >= rules.Sticks) return;
        Building? near = null;
        var least = rules.Reach;
        foreach (var b in w.Buildings)
        {
            if (w.Defs.Building(b.DefId) is not { Flammable: true, Walkable: false }) continue;
            var gap = w.DistanceToBuilding(b, to);
            if (gap < least) (near, least) = (b, gap);
        }
        if (near is null || w.GetState(near.Id) is not { IsComplete: true } state || state.Arrows >= rules.Most) return;
        state.Arrows++;
        state.ArrowsUntil = now + rules.Days;
    }
}

/// <summary>Buckets filled before the fire, when somebody with a torch is seen (Д3). Numbers: threats.json, "fire", "ready".</summary>
public static class ReadyWaterRules
{
    public static ReadyWaterSettings Settings(GameWorld w) => w.Defs.Threats.Fire.Ready;

    /// <summary>Somebody with a torch still in his hand is about, and people know of him.</summary>
    public static bool IsNeeded(GameWorld w) => Settings(w).Buckets > 0 && w.EnemyCount > 0
        && w.Enemies.Any(e => w.Defs.Enemy(e.DefId).Torch > 0 && e is { Torched: false, Leaving: false } && !WatchRules.IsUnseen(w, e));

    /// <summary>A well that still wants buckets and hands: the nearest in reach, with no enemy near it.</summary>
    public static Building? WellFor(GameWorld w, Settler s)
    {
        var rules = Settings(w);
        var alarm = w.InSight(w.Defs.Threats.AlarmRadius);
        return w.Buildings.Where(b => WaterRules.IsWell(w, b.Id) && w.IsComplete(b.Id) && b.Position.DistanceTo(s.Position) <= rules.Within && w.GetState(b.Id)!.Buckets < rules.Buckets)
            .Where(b => !w.Enemies.Any(e => AlarmRules.Frightens(w, e) && e.Position.DistanceTo(b.Position) <= alarm))
            .Where(b => w.Settlers.Count(o => o.Id != s.Id && Fills(o, b.Id)) < rules.People)
            .OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value).FirstOrDefault();
    }

    public static bool Fills(Settler s, BuildingId? well = null) => s.Plan.Skip(s.StepIndex).Any(p => p.Kind == StepKind.FillBucket && (well is null || p.Building == well));
}
