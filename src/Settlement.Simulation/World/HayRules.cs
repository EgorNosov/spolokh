using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;

namespace Settlement.Simulation.World;

/// <summary>Hay until the grass grows again: what there is, what the herd and the horses will eat, and in how many days they begin to. Drying: still out on the meadows.</summary>
public sealed record HayOutlook(int Have, int Need, int DaysToWinter, int Drying = 0)
{
    public int Missing => Math.Max(0, Need - Have - Drying);
}

/// <summary>Hay (stage С5, Х2): when it is fed, how much the winter takes, and where to mow. Pure functions of the state.</summary>
public static class HayRules
{
    public static string Resource(GameWorld w) => w.Defs.Livestock.Hay.Resource;

    /// <summary>No grass grows, or it lies under the snow.</summary>
    public static bool IsFeedingTime(GameWorld w) => w.Season.Growth <= 0 || HerdRules.IsSnowedIn(w);

    /// <summary>The herd did not get enough on the meadows: they are far, the day was wet, or robbers were about.</summary>
    public static bool IsHungry(GameWorld w, BuildingId pen) => HerdRules.HerdOf(w, pen).Select(a => a.Satiety).DefaultIfEmpty(1).Average() < w.Defs.Livestock.Hay.Hungry;

    /// <summary>In winter without a barn animals eat more.</summary>
    public static double ColdFactor(GameWorld w, BuildingId? pen) => pen is { } p && w.BarnOf(p) > 0 ? 1 : w.Defs.Livestock.Cold.Eats;

    /// <summary>Hay a day the herd of a pen eats in winter.</summary>
    public static double PerDay(GameWorld w, BuildingId pen, double day) => HerdRules.HerdOf(w, pen).Sum(a => OfAnimal(w, a, day));

    private static double OfAnimal(GameWorld w, Animal a, double day) =>
        HerdRules.Def(w, a).Eats * HerdRules.Size(w, a, day) * w.Defs.Livestock.Hay.PerGrass * ColdFactor(w, a.Pen);

    /// <summary>Horses in the stores and under riders; those a creative game conjures up eat nothing.</summary>
    public static int Horses(GameWorld w)
    {
        var id = w.Defs.Livestock.Horses.Resource;
        if (id.Length == 0) return 0;
        return (w.Creative is { Enabled: true, InfiniteResources: true } ? 0 : w.StockTotal(id)) + w.Settlers.Where(s => s.Soldier is not null).Sum(s => w.Defs.Unit(s.Soldier!.Unit).Equipment.GetValueOrDefault(id));
    }

    public static HayOutlook Of(GameWorld w)
    {
        var defs = w.Defs;
        var hay = Resource(w);
        if (hay.Length == 0) return new(0, 0, 0);
        var year = defs.Calendar.DaysPerYear;
        // From now, or from the next winter on, until something grows again.
        var from = 0;
        while (from < year && Growth(from) > 0) from++;
        var days = 0;
        while (days < year && Growth(from + days) <= 0) days++;
        var middle = w.Day + from + days / 2.0;
        var doomed = HerdGoods.AllSurplus(w, middle); // slaughtered before they eat much of it
        var perDay = w.Livestock.Animals.Values.Where(a => HerdRules.Def(w, a).Yard == 0 && !doomed.Contains(a.Id)).Sum(a => OfAnimal(w, a, middle)) + Horses(w) * defs.Livestock.Horses.Hay;
        var have = w.StockTotal(hay) + w.Buildings.Sum(b => defs.Building(b.DefId).Herding is null ? 0 : w.GetState(b.Id)?.Input?.Amount(hay) ?? 0);
        return new(have, (int)Math.Ceiling(perDay * days), from, Drying(w));

        double Growth(int ahead) => defs.Seasons[defs.SeasonIndexOfDay(w.Day + ahead)].Growth;
    }

    /// <summary>What mowers who reckon for themselves bring in.</summary>
    public static int Wanted(GameWorld w) => (int)Math.Ceiling(Of(w).Need * w.Defs.Livestock.Hay.Reserve) + HayLoanRules.Owed(w);

    // ----- Cocks -----

    public static int Drying(GameWorld w) => w.Livestock.Cocks.Values.Sum(c => c.Amount);

    /// <summary>Water falls from the sky now.</summary>
    public static bool IsRaining(GameWorld w) => w.Weather.Wet > 0;

    /// <summary>A dry cock near a barn that nobody is on the way to, the nearest to somebody.</summary>
    public static HayCock? Ready(GameWorld w, Vec2 barn, double radius, Vec2 from, IReadOnlyCollection<HayCock>? but = null) => w.Livestock.Cocks.Values
        .Where(c => c.Dry >= 1 && but?.Contains(c) != true && c.Place.DistanceTo(barn) <= radius + 8 && w.Map.CellOf(c.Place) is var (x, y) && !w.Map.Deposits.IsReserved(x, y) && w.Nav.RegionOf(x, y) == w.Nav.RegionOf(from))
        .OrderBy(c => c.Place.DistanceTo(from)).ThenBy(c => c.Id).FirstOrDefault();

    /// <summary>A place for one more cock by the mown spot, clear of the others.</summary>
    internal static Vec2 PlaceFor(GameWorld w, Vec2 at)
    {
        for (var i = 0; i < 12; i++)
        {
            var p = at + new Vec2(Math.Cos(i * 2.4), Math.Sin(i * 2.4)) * (i == 0 ? 0 : 1.6 + 0.25 * i);
            if (w.Nav.IsGround(p) && w.Nav.RegionOf(p) == w.Nav.RegionOf(at) && w.FindBuildingAt(p) is null && w.Livestock.Cocks.Values.All(c => c.Place.DistanceTo(p) > 1.6)) return p;
        }
        return at;
    }

    /// <summary>What can be mown of a square now.</summary>
    public static double Mowable(GameWorld w, int square) =>
        square < 0 ? 0 : Math.Max(0, w.Livestock.Grass[square] - w.Defs.Livestock.Hay.Leave * w.Livestock.Room[square]) * w.Defs.Livestock.Hay.PerGrass;

    /// <summary>All the hay the meadows around a place would give now.</summary>
    public static int Around(GameWorld w, Vec2 centre, double radius) => (int)HerdRules.Squares(w, centre, radius).Sum(i => Mowable(w, i));

    /// <summary>The square to mow next: much grass, near the barn, away from the pens. Null = nothing worth the way.</summary>
    public static (int X, int Y)? Meadow(GameWorld w, Vec2 barn, Vec2 from, double radius, int load)
    {
        var region = w.Nav.RegionOf(from);
        var pens = w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null).Select(b => b.Position).ToList();
        (int, int)? best = null;
        var most = 0.0;
        foreach (var i in HerdRules.Squares(w, barn, radius))
        {
            var hay = Math.Min(load, Mowable(w, i));
            if (hay < load * 0.5) continue;
            var at = HerdRules.MiddleOf(w, i);
            var (x, y) = w.Map.CellOf(at);
            if (w.Map.Deposits.IsReserved(x, y) || region < 0 || !w.Nav.IsGround(at) || w.Nav.RegionOf(x, y) != region) continue;
            var worth = hay / load * (1 - 0.4 * at.DistanceTo(barn) / radius) * (pens.Any(p => p.DistanceTo(at) < w.Defs.Livestock.Hay.Pens) ? 0.3 : 1);
            if (worth > most) (best, most) = ((x, y), worth);
        }
        return best;
    }

    /// <summary>Mows a square: takes the grass and returns the hay.</summary>
    internal static int Mow(GameWorld w, int square, int load)
    {
        var hay = (int)Math.Min(load, Mowable(w, square) + 1e-9);
        if (hay > 0) w.Livestock.Grass[square] -= hay / w.Defs.Livestock.Hay.PerGrass;
        return hay;
    }
}
