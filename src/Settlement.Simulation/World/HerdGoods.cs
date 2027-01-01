using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;

namespace Settlement.Simulation.World;

/// <summary>What the herd gives (stage С5, Х3): milk, wool, meat and hides, and how many heads are kept. Pure functions of the state but for <see cref="Lose"/>.</summary>
public static class HerdGoods
{
    private static LivestockSettings Settings(GameWorld w) => w.Defs.Livestock;

    // ----- Milk -----

    /// <summary>It has calved not long ago and somebody can milk it.</summary>
    public static bool InMilk(GameWorld w, Animal a, double now) => a is { Sex: Sex.Female, Sick: <= 0 } && HerdRules.Def(w, a).Milk > 0 && now < a.MilkUntil;

    /// <summary>What an udder holds at most.</summary>
    public static double Udder(GameWorld w, Animal a) => HerdRules.Def(w, a).Milk * Settings(w).Milk.Holds;

    // ----- Wool -----

    public static bool IsShorn(GameWorld w, Animal a) => HerdRules.Def(w, a).Wool > 0 && a.Fleece < 1;
    public static bool MayShear(GameWorld w, Animal a) => HerdRules.Def(w, a).Wool > 0 && a.Fleece >= 1 && Settings(w).Wool.Seasons.Contains(w.Season.Id);

    // ----- Heads to keep -----

    /// <summary>How many of a kind the player keeps in a pen; null = all.</summary>
    public static int? KeepOf(GameWorld w, BuildingId pen, string kind) => w.GetState(pen) is { } s && s.Keep.TryGetValue(kind, out var n) ? n : null;

    public static bool IsSlaughterTime(GameWorld w) => Settings(w).Slaughter.Seasons.Contains(w.Season.Id);

    /// <summary>
    /// The heads over the number to keep, the first to go first: males but the best one, then cows past calving, the oldest first;
    /// the young last but for the only male.
    /// </summary>
    public static IReadOnlyList<Animal> Surplus(GameWorld w, BuildingId pen, double now)
    {
        if (w.GetState(pen) is not { Keep.Count: > 0 } state) return [];
        List<Animal>? list = null;
        foreach (var kind in Settings(w).Herded)
        {
            if (!state.Keep.TryGetValue(kind.Id, out var keep)) continue;
            var own = HerdRules.HerdOf(w, pen).Where(a => a.Kind == kind.Id && !a.Retired).ToList(); // an old ox lives out its days
            if (own.Count <= keep) continue;
            // The male that stays: a grown one before a young, the younger of two grown.
            var sire = own.Where(a => a is { Sex: Sex.Male, Ox: false }).OrderByDescending(a => HerdRules.IsAdult(w, a, now)).ThenByDescending(a => a.Born).ThenBy(a => a.Id).FirstOrDefault();
            // Oxen and the calves given to a couple are spared as long as there are others.
            int Rank(Animal a) => a == sire || a.Ox ? 4 : a.Owner is not null ? 3 : a.Sex == Sex.Male ? 0 : HerdRules.IsAdult(w, a, now) ? HerdRules.IsNurse(w, a) || a.Due is not null ? 2 : 1 : 2;
            (list ??= []).AddRange(own.OrderBy(Rank).ThenBy(a => a.Born).ThenBy(a => a.Id).Take(own.Count - keep));
        }
        return list ?? [];
    }

    /// <summary>All heads that will not see the winter out, by their ids.</summary>
    public static HashSet<int> AllSurplus(GameWorld w, double now) =>
        [.. w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null).SelectMany(b => Surplus(w, b.Id, now)).Select(a => a.Id)];

    /// <summary>It is sick, and the player has the sick ones killed (Х6).</summary>
    public static bool IsCulled(GameWorld w, Animal a) => MurrainRules.IsSick(a) && a.Pen is { } pen && w.GetState(pen) is { CullSick: true };

    /// <summary>The knife waits for this one now.</summary>
    public static bool IsDoomed(GameWorld w, Animal a, double now) => IsCulled(w, a) ||
        IsSlaughterTime(w) && a.Pen is { } home && (HerdRules.Def(w, a).Yard > 0 ? YardRules.Doomed(w, now).Contains(a) : Surplus(w, home, now).Contains(a));

    /// <summary>What slaughtering it gives: less of a young or a wasted one.</summary>
    public static (int Meat, int Hides, int Tallow) Yield(GameWorld w, Animal a, double now)
    {
        var def = HerdRules.Def(w, a);
        if (MurrainRules.IsSick(a)) return (0, HerdRules.IsAdult(w, a, now) ? def.Hides : Math.Min(def.Hides, 1), 0); // nobody eats it
        var share = HerdRules.Size(w, a, now) * (0.5 + 0.5 * a.Health);
        return ((int)Math.Round(def.Meat * share), HerdRules.IsAdult(w, a, now) ? def.Hides : Math.Min(def.Hides, 1), (int)Math.Round(def.Tallow * share));
    }

    /// <summary>It is within its pen, where hands can reach it.</summary>
    public static bool IsAtHome(GameWorld w, Animal a) => a.Pen is { } id && w.GetBuilding(id) is { } pen && pen.Footprint.Contains(a.Position);

    /// <summary>
    /// The animal is gone. The cow that fed the house is mourned by those who live with her herder. One that died in its pen
    /// leaves its hide there; nobody eats what died by itself.
    /// </summary>
    internal static void Lose(GameWorld w, Animal a, bool leavesHide)
    {
        w.Livestock.Animals.Remove(a.Id);
        // The couple it was given to is sorry for it.
        foreach (var s in OxRules.OwnersOf(w, a))
            if (s.Grief < Settings(w).Nurse.GriefDays) (s.Grief, s.GriefFor) = (Settings(w).Nurse.GriefDays, null);
        if (a.Pen is not { } pen || w.GetState(pen) is not { } state) return;
        if (HerdRules.Def(w, a).Mourned)
            foreach (var s in state.Residents.Select(w.GetSettler).OfType<Population.Settler>())
                if (s.Grief < Settings(w).Nurse.GriefDays) (s.Grief, s.GriefFor) = (Settings(w).Nurse.GriefDays, null);
        if (HerdRules.IsNurse(w, a))
        {
            var homes = state.Workers.Select(w.GetSettler).OfType<Population.Settler>().Select(s => s.Home).Where(h => h is not null).ToList();
            foreach (var s in w.Settlers.Where(s => state.Workers.Contains(s.Id) || homes.Contains(s.Home)))
                if (s.Grief < Settings(w).Nurse.GriefDays) (s.Grief, s.GriefFor) = (Settings(w).Nurse.GriefDays, null);
        }
        if (!leavesHide || state.Output is not { } larder || Math.Min(HerdRules.Def(w, a).Hides, larder.FreeSpace) is not (> 0 and var hides)) return;
        larder.Add(Settings(w).Slaughter.Hides, hides);
        w.Stats.Produced(Settings(w).Slaughter.Hides, hides);
    }

    /// <summary>Milk and meat a day the herd gives for so many days (food outlook): (resource, a day, in all).</summary>
    public static (double PerDay, double Left) MilkToCome(GameWorld w, double now)
    {
        var (day, left) = (0.0, 0.0);
        foreach (var a in w.Livestock.Animals.Values)
        {
            if (a.Pen is null || !InMilk(w, a, now)) continue;
            var milk = HerdRules.Def(w, a).Milk * a.Satiety;
            (day, left) = (day + milk, left + milk * (a.MilkUntil - now));
        }
        return (day, left);
    }
}
