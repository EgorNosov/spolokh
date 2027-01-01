using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.Resources;

namespace Settlement.Simulation.World;

/// <summary>
/// Pigs, hens and dogs about the houses (stage С5, Х5): which house has room, what they live on, which are kept over the winter
/// and what a dog hears. An animal of a yard has its house for a <see cref="Animal.Pen"/>.
/// </summary>
public static class YardRules
{
    public static YardSettings Settings(GameWorld w) => w.Defs.Livestock.Yard;

    public static bool IsYard(GameWorld w, Animal a) => HerdRules.Def(w, a).Yard > 0;

    private static bool IsHome(GameWorld w, Building b) => w.Defs.Building(b.DefId).Beds > 0 && w.IsComplete(b.Id);

    /// <summary>All animals of the yards that have a house.</summary>
    public static IEnumerable<Animal> All(GameWorld w) => w.Livestock.Animals.Values.Where(a => a.Pen is not null && IsYard(w, a));

    /// <summary>The house that takes one more of a kind: one where people live, with the fewest of them, the nearest.</summary>
    public static BuildingId? HomeFor(GameWorld w, AnimalDef kind, Vec2 near)
    {
        var homes = w.Buildings.Where(b => IsHome(w, b)).ToList();
        if (kind.EveryHomes > 0 && All(w).Count(a => a.Kind == kind.Id) >= (homes.Count + kind.EveryHomes - 1) / kind.EveryHomes) return null;
        return homes.Select(b => (b.Id, b.Position, Own: HerdRules.HerdOf(w, b.Id).Count(a => a.Kind == kind.Id), Empty: w.GetState(b.Id)!.Residents.Count == 0))
            .Where(x => x.Own < kind.Yard).OrderBy(x => x.Empty).ThenBy(x => x.Own).ThenBy(x => x.Position.DistanceTo(near)).ThenBy(x => x.Id.Value)
            .Select(x => (BuildingId?)x.Id).FirstOrDefault();
    }

    // ----- Food -----

    internal static void AddScraps(GameWorld w, BuildingId home, double amount)
    {
        if (w.GetState(home) is { } state) state.Scraps = Math.Clamp(state.Scraps + amount, 0, Settings(w).Holds);
    }

    /// <summary>What is left of a meal goes to the yard of the one who ate it.</summary>
    internal static void LeaveScraps(GameWorld w, Settler s, double eaten)
    {
        if (s.Home is { } home) AddScraps(w, home, eaten * Settings(w).Scraps);
    }

    /// <summary>Food gone bad in the stores is shared among the yards with animals.</summary>
    internal static void ThrowOut(GameWorld w, string resource, int amount)
    {
        if (Settings(w).Spoilt <= 0 || w.Defs.FoodWorth(resource) is not (> 0 and var worth)) return;
        var homes = All(w).Select(a => a.Pen!.Value).Distinct().ToList();
        foreach (var home in homes) AddScraps(w, home, amount * worth * Settings(w).Spoilt / homes.Count);
    }

    /// <summary>The share of its food an animal finds by itself now.</summary>
    public static double Forage(GameWorld w, AnimalDef kind) => HerdRules.IsSnowedIn(w) ? 0 : kind.Forage.GetValueOrDefault(w.Season.Id);

    /// <summary>Scraps a day the yard of a house wants now, over what the animals find.</summary>
    public static double Wants(GameWorld w, BuildingId home, double now) =>
        HerdRules.HerdOf(w, home).Where(a => IsYard(w, a)).Sum(a => HerdRules.Def(w, a) is var kind ? kind.Eats * HerdRules.Size(w, a, now) * (1 - Forage(w, kind)) : 0);

    /// <summary>Grain left over for hungry animals: neither what is kept for sowing nor what people may need.</summary>
    public static bool MaySpareGrain(GameWorld w) => Settings(w).Grain is { Length: > 0 } grain && !w.Famine
        && w.Storages().Sum(x => x.Storage.Available(grain)) - SoilRules.SeedKept(w, grain) - Settings(w).GrainKept * w.SettlerCount >= 1;

    // ----- What they give -----

    /// <summary>What the yard has given waits here; made when the first of it comes.</summary>
    internal static Stockpile Larder(GameWorld w, BuildingState home) => home.Output ??= new Stockpile(Settings(w).Larder);

    /// <summary>The grown ones the village does not keep over the winter: it keeps the youngest males, and females with young first.</summary>
    public static IReadOnlyList<Animal> Doomed(GameWorld w, double now)
    {
        List<Animal>? list = null;
        foreach (var kind in w.Defs.Livestock.Yarded)
        {
            if (kind.Breeders is not [var males, var females]) continue;
            var grown = All(w).Where(a => a.Kind == kind.Id && HerdRules.IsAdult(w, a, now)).OrderByDescending(a => a.Due is not null).ThenByDescending(a => a.Born).ThenBy(a => a.Id).ToList();
            (list ??= []).AddRange(grown.Where(a => a.Sex == Sex.Male).Skip(males));
            list.AddRange(grown.Where(a => a.Sex == Sex.Female).Skip(females));
        }
        return list ?? [];
    }

    // ----- Where they are -----

    /// <summary>They have gone to roost, or shelter from the weather; a dog lies before the door.</summary>
    public static bool IsIndoors(GameWorld w, Animal a) => a.Activity == AnimalActivity.Lying && a.Pen is not null && HerdRules.Def(w, a) is { Yard: > 0, Guards: <= 0 };

    /// <summary>Grown cocks (Х6).</summary>
    public static IEnumerable<Animal> Cocks(GameWorld w, double now) => All(w).Where(a => a.Sex == Sex.Male && HerdRules.Def(w, a).Eggs > 0 && HerdRules.IsAdult(w, a, now));

    /// <summary>A grown dog that hears somebody here.</summary>
    public static Animal? Guard(GameWorld w, Vec2 stranger, double now)
    {
        foreach (var a in w.Livestock.Animals.Values)
            if (a.Pen is not null && HerdRules.Def(w, a) is { Guards: > 0 } kind && a.Position.DistanceTo(stranger) <= kind.Guards && HerdRules.IsAdult(w, a, now)) return a;
        return null;
    }
}
