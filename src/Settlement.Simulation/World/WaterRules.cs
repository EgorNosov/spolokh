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
    public static double Dirt(GameWorld w, BuildingId well) => DaysOfGrace(w) > 0 ? 0 : Math.Min(1, Taints(w, well).Sum(t => t.Amount));

    /// <summary>An empty pen and a graveyard without graves do no harm.</summary>
    private static double Filth(GameWorld w, Building b)
    {
        var rules = w.Defs.Threats.Sickness;
        var def = w.Defs.Building(b.DefId);
        if (def.Herding is not null && HerdRules.HerdOf(w, b.Id).Any()) return rules.WaterPen + (1 - rules.WaterPen) * MurrainRules.Dirt(w, b.Id);
        return def.Graves > 0 && rules.WaterGraves > 0 ? Math.Min(1, w.GetState(b.Id)!.Graves.Count / (double)rules.WaterGraves) : 0;
    }
}
