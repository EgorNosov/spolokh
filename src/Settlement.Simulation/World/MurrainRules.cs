using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;

namespace Settlement.Simulation.World;

/// <summary>The sickness of the herds (stage С5, Х6): it comes of crowding and dirt. Pure functions of the state.</summary>
public static class MurrainRules
{
    public static MurrainSettings Settings(GameWorld w) => w.Defs.Livestock.Murrain;

    public static bool IsSick(Animal a) => a.Sick > 0;

    /// <summary>Shares of the places taken and of the dung heap full.</summary>
    public static double Crowding(GameWorld w, BuildingId pen) => w.PlacesOf(pen) is > 0 and var places ? HerdRules.PlacesTaken(w, pen) / places : 0;
    public static double Dirt(GameWorld w, BuildingId pen) => w.GetBuilding(pen) is { } b && w.Defs.Building(b.DefId).Herding is { Heap: > 0 } def ? w.GetState(pen)!.Dung / def.Heap : 0;

    public static bool IsCrowded(GameWorld w, BuildingId pen) => Crowding(w, pen) > Settings(w).Crowd + 1e-9;
    /// <summary>A little over the line is what the herder is about to throw out.</summary>
    public static bool IsDirty(GameWorld w, BuildingId pen) => Over(Dirt(w, pen), Settings(w).Dirt) > 0.25;

    private static double Over(double share, double line) => Math.Clamp((share - line) / (1 - line), 0, 1);

    /// <summary>0 = neither crowded nor dirty, 1 = both as much as can be.</summary>
    public static double Danger(GameWorld w, BuildingId pen) => 0.5 * Over(Crowding(w, pen), Settings(w).Crowd) + 0.5 * Over(Dirt(w, pen), Settings(w).Dirt);

    public static double ChancePerDay(GameWorld w, BuildingId pen) => Settings(w).Chance * Danger(w, pen);

    public static int SickIn(GameWorld w, BuildingId pen) => w.Livestock.Animals.Values.Count(a => a.Pen == pen && IsSick(a));

    /// <summary>The herder has dung to throw out: the heap is over the line and no field wants it now.</summary>
    public static bool WantsMucking(GameWorld w, BuildingId pen) =>
        Settings(w).Chance > 0 && Dirt(w, pen) > Settings(w).Dirt && OxRules.DungReady(w, pen) >= Settings(w).Muck && !w.Buildings.Any(b => w.GetState(b.Id)?.Field is { } f && OxRules.DungWanted(w, f) > 0);
}
