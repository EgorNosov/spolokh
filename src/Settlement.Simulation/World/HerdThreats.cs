using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>What threatens the animals from outside (stage С5, Х6): whom a wolf goes for, what a robber drives away, who keeps them off. Pure functions of the state.</summary>
public static class HerdThreats
{
    private static BeastSettings Beasts(GameWorld w) => w.Defs.Livestock.Beasts;

    private static bool IsReachable(GameWorld w, Animal a, int region) =>
        a.DrivenBy is null && !YardRules.IsIndoors(w, a) && w.EnemyNav.RegionOf(a.Position) == region && !OxRules.IsYoked(w, a);

    /// <summary>How many people's worth of guards an animal has: people about it, torches, and dogs that hear what comes.</summary>
    public static double Guards(GameWorld w, Animal a, double now)
    {
        var sum = 0.0;
        foreach (var s in w.Settlers)
            if (!s.Sheltered && !SleepRules.IsAsleep(s) && s.Position.DistanceTo(a.Position) <= Beasts(w).Radius) sum += 1 + (WatchRules.HasTorch(w, s) ? WatchRules.Settings(w).TorchCompany : 0);
        foreach (var d in w.Livestock.Animals.Values)
            if (d.Id != a.Id && d.Pen is not null && HerdRules.Def(w, d) is { Guards: > 0 } kind && d.Position.DistanceTo(a.Position) <= kind.Guards && HerdRules.IsAdult(w, d, now)) sum += Beasts(w).Dog;
        foreach (var x in w.Worgs.All.Values)
            if (!x.Mounted && WorgRules.Obeys(w, x) && x.Position.DistanceTo(a.Position) <= (w.Night ? WorgRules.Settings(w).Hears : WorgRules.Settings(w).HearsDay)) sum += 2;
        return sum;
    }

    /// <summary>The nearest animal a beast can get at and dares to: none under a roof, none well guarded.</summary>
    public static Animal? Prey(GameWorld w, Enemy e, EnemyDef def, double now)
    {
        if (def.Preys.Count == 0 || w.Livestock.Animals.Count == 0) return null;
        var region = w.EnemyNav.RegionOf(e.Position);
        return w.Livestock.Animals.Values.Where(a => def.Preys.Contains(a.Kind) && !HerdRules.IsUnderRoof(w, a) && IsReachable(w, a, region))
            .OrderBy(a => a.Position.DistanceTo(e.Position)).ThenBy(a => a.Id).FirstOrDefault(a => Guards(w, a, now) < Beasts(w).Safe);
    }

    /// <summary>The nearest animal a robber would drive away; nobody breaks into a shut barn, and a band takes only so many.</summary>
    public static Animal? Booty(GameWorld w, Enemy e, EnemyDef def, Raid raid)
    {
        if (def.Drives.Count == 0 || w.Livestock.Animals.Count == 0) return null;
        if (raid.Driven.Count == 0 && w.Livestock.Animals.Values.Count(a => def.Drives.Contains(a.Kind)) < w.Defs.Livestock.Driving.Least) return null;
        if (raid.Driven.Values.Sum() + raid.Members.Count(id => w.GetEnemy(id) is { Driving: not null }) >= w.Defs.Livestock.Driving.Most) return null;
        var region = w.EnemyNav.RegionOf(e.Position);
        return w.Livestock.Animals.Values.Where(a => def.Drives.Contains(a.Kind) && IsReachable(w, a, region) && !HerdRules.IsUnderRoof(w, a)
                && !raid.Members.Any(id => id != e.Id && w.GetEnemy(id)?.TargetAnimal == a.Id))
            .OrderBy(a => a.Position.DistanceTo(e.Position)).ThenBy(a => a.Id).FirstOrDefault();
    }

    /// <summary>Enemies somebody has seen are so near that the herd is driven home.</summary>
    public static bool IsDanger(GameWorld w, Vec2 at)
    {
        if (w.EnemyCount == 0) return false;
        foreach (var e in w.Enemies)
            if (e.Position.DistanceTo(at) <= Beasts(w).Flight && AlarmRules.Frightens(w, e)) return true;
        return false;
    }

    /// <summary>"Вівця 2, Корова 1".</summary>
    public static string Heads(GameWorld w, Raid raid) => string.Join(", ", raid.Driven.Select(kv => $"{w.Defs.Animal(kv.Key).Name} {kv.Value}"));
}
