using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.World;

/// <summary>How clean the water of a well is (stage С6): herds and graves close to it seep into the ground. Pure functions of the state.</summary>
public static class WaterRules
{
    /// <summary>What spoils a well: the building, the gap to it in metres and how much it adds (0..1).</summary>
    public readonly record struct Taint(Building By, double Gap, double Amount);

    public static bool IsWell(GameWorld w, BuildingId id) => w.GetBuilding(id) is { } b && w.Defs.Building(b.DefId).WaterSource;

    /// <summary>Everything that spoils this well now, the worst first.</summary>
    public static IReadOnlyList<Taint> Taints(GameWorld w, BuildingId well)
    {
        var rules = w.Defs.Threats.Sickness;
        if (rules.WaterReach <= 0 || w.GetBuilding(well) is not { } at) return [];
        var list = new List<Taint>();
        foreach (var b in w.Buildings)
        {
            if (b.Id == well || !w.IsComplete(b.Id) || Filth(w, b) is not (> 0 and var filth)) continue;
            var gap = b.Footprint.GapTo(at.Footprint);
            if (gap < rules.WaterReach) list.Add(new Taint(b, gap, filth * (1 - 0.5 * gap / rules.WaterReach)));
        }
        return [.. list.OrderByDescending(t => t.Amount).ThenBy(t => t.By.Id.Value)];
    }

    /// <summary>Days that the wells of an older game still stay clean, however near the pen is; 0 = no more, or a game begun later.</summary>
    public static long DaysOfGrace(GameWorld w) => w.CleanWaterFrom is { } since ? Math.Max(0, since + w.Defs.Threats.Sickness.WaterGrace - w.Day) : 0;

    /// <summary>0 = clean, 1 = as foul as can be.</summary>
    public static double Dirt(GameWorld w, BuildingId well) => Math.Min(1, Silt(w, well) + Seeping(w, well));

    /// <summary>How dangerous its water is, 0..1: a little mud is harmless, and mud is not dung.</summary>
    public static double Danger(GameWorld w, BuildingId well)
    {
        var rules = w.Defs.Threats.Sickness.Silt;
        return Math.Min(1, Seeping(w, well) + (Silt(w, well) is var silt && silt >= rules.Clean ? silt * rules.Harm : 0));
    }

    private static double Seeping(GameWorld w, BuildingId well) => DaysOfGrace(w) > 0 ? 0 : Taints(w, well).Sum(t => t.Amount);

    /// <summary>Mud in it, 0..1: storms bring it, and people can clear it out, unlike what seeps from a pen.</summary>
    public static double Silt(GameWorld w, BuildingId well) => w.GetState(well)?.Silt ?? 0;

    public static bool IsFoul(GameWorld w, BuildingId well) => Dirt(w, well) >= w.Defs.Threats.Sickness.Silt.Foul;

    /// <summary>How much mud the weather washes into every well now, a day.</summary>
    public static double MudPerDay(GameWorld w)
    {
        var rules = w.Defs.Threats.Sickness.Silt;
        return rules.PerDay + rules.Rate * Math.Max(0, w.WetChangePerDay - rules.Above);
    }

    /// <summary>A pen or a graveyard: it spoils the wells near it once there are animals or graves.</summary>
    public static bool Spoils(BuildingDef def) => def.Herding is not null || def.Graves > 0;

    /// <summary>
    /// For a building about to be placed: wells that a pen or a graveyard would spoil, or for a well those that would spoil it,
    /// still empty or unfinished ones included; the nearest first.
    /// </summary>
    public static IReadOnlyList<(Building Other, double Gap)> Clashes(GameWorld w, BuildingDef def, OrientedRect plot, BuildingId? moved = null)
    {
        var reach = w.Defs.Threats.Sickness.WaterReach;
        if (reach <= 0 || !def.WaterSource && !Spoils(def)) return [];
        return [.. w.Buildings.Where(b => b.Id != moved && w.Defs.Building(b.DefId) is var other && (def.WaterSource ? Spoils(other) : other.WaterSource))
            .Select(b => (Other: b, Gap: b.Footprint.GapTo(plot))).Where(x => x.Gap < reach).OrderBy(x => x.Gap).ThenBy(x => x.Other.Id.Value)];
    }

    /// <summary>"криниця Остапа"; just "колодязь" while nobody knows who dug it.</summary>
    public static string NameOf(GameWorld w, BuildingId well) =>
        w.GetState(well)?.DugBy is { } digger ? "криниця " + NameForms.Genitive(digger) : w.GetBuilding(well) is { } b ? w.Defs.Building(b.DefId).Name.ToLowerInvariant() : "колодязь";

    // ----- The bathhouse -----

    public static bool CanSpareFuel(GameWorld w, BathDef bath)
    {
        // The homes come first: a bathhouse that burnt the wood of the winter would make more people sick than it keeps well.
        var kept = EveningRules.Settings(w).FuelKept * w.SettlerCount;
        foreach (var (need, value) in w.Defs.Resource(bath.Fuel).Needs)
            kept = Math.Max(kept, w.Settlers.Sum(s => w.NeedFactor(s, need)) * w.Defs.NeedPerDay(need) * w.Season.NeedDecay.GetValueOrDefault(need, 1) * bath.KeptDays / value);
        return w.StockTotal(bath.Fuel) >= bath.Wood + kept;
    }

    public static bool IsHot(GameWorld w, BuildingId bath, long tick) => w.IsComplete(bath) && w.HearthBurns(bath, tick);

    /// <summary>The nearest finished well a bathhouse at this place could take water from, foul or not; null = none.</summary>
    public static BuildingId? WellFor(GameWorld w, BathDef bath, OrientedRect plot) =>
        w.Buildings.Where(b => IsWell(w, b.Id) && w.IsComplete(b.Id) && b.Footprint.GapTo(plot) <= bath.WellReach)
            .OrderBy(b => IsFoul(w, b.Id)).ThenBy(b => b.Footprint.GapTo(plot)).ThenBy(b => b.Id.Value).Select(b => (BuildingId?)b.Id).FirstOrDefault();

    /// <summary>An empty pen and a graveyard without graves do no harm.</summary>
    private static double Filth(GameWorld w, Building b)
    {
        var rules = w.Defs.Threats.Sickness;
        var def = w.Defs.Building(b.DefId);
        if (def.Herding is not null && HerdRules.HerdOf(w, b.Id).Any()) return rules.WaterPen + (1 - rules.WaterPen) * MurrainRules.Dirt(w, b.Id);
        return def.Graves > 0 && rules.WaterGraves > 0 ? Math.Min(1, w.GetState(b.Id)!.Graves.Count / (double)rules.WaterGraves) : 0;
    }
}
