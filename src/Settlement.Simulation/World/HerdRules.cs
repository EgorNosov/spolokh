using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The herd and its grass (stage С5): what stands where, how it grows back, who has room in a pen and when the herd may be out.
/// Pure functions of the state but for those that change the grass.
/// </summary>
public static class HerdRules
{
    public static LivestockSettings Settings(GameWorld w) => w.Defs.Livestock;

    // ----- Animals -----

    public static AnimalDef Def(GameWorld w, Animal a) => w.Defs.Animal(a.Kind);
    public static double AgeOf(Animal a, double now) => now - a.Born;
    public static bool IsAdult(GameWorld w, Animal a, double now) => AgeOf(a, now) >= Def(w, a).AdultDays;
    /// <summary>How big it has grown, against a grown one.</summary>
    public static double Size(GameWorld w, Animal a, double now) => 0.45 + 0.55 * Math.Clamp(AgeOf(a, now) / Def(w, a).AdultDays, 0, 1);
    /// <summary>The age it dies at if nothing else happens to it: each a little different.</summary>
    public static double LifeOf(GameWorld w, Animal a) => Def(w, a).LifeDays * (0.85 + 0.3 * BirthRoll.Unit(w.Seed, a.Id, 0xC0_4A_0001UL));

    public static IEnumerable<Animal> HerdOf(GameWorld w, BuildingId pen) => w.Livestock.Animals.Values.Where(a => a.Pen == pen);

    public static double PlacesTaken(GameWorld w, BuildingId pen) => HerdOf(w, pen).Sum(a => Def(w, a).Room);

    public static bool HasRoom(GameWorld w, BuildingId pen, AnimalDef kind) =>
        w.GetBuilding(pen) is { } b && w.IsComplete(pen) && w.Defs.Building(b.DefId).Herding is not null && PlacesTaken(w, pen) + kind.Room <= w.PlacesOf(pen) + 1e-9;

    /// <summary>The pen a new animal goes to: the oldest with room for it.</summary>
    public static BuildingId? PenFor(GameWorld w, AnimalDef kind) => w.Buildings.Where(b => HasRoom(w, b.Id, kind)).Select(b => (BuildingId?)b.Id).FirstOrDefault();

    /// <summary>Where a new animal would live: in a pen, or by a house (Х5); null = there is no room.</summary>
    public static BuildingId? PlaceFor(GameWorld w, AnimalDef kind, Vec2 near) => kind.Yard > 0 ? YardRules.HomeFor(w, kind, near) : PenFor(w, kind);

    /// <summary>It stands under the roof of its pen's barn.</summary>
    public static bool IsUnderRoof(GameWorld w, Animal a) =>
        a.Pen is { } id && w.BarnOf(id) is > 0 and var barn && w.GetBuilding(id) is { } pen && pen.Footprint.Contains(a.Position) && pen.Footprint.ToLocal(a.Position).Y < barn - pen.Footprint.Depth / 2;

    /// <summary>A child is with the herd of a pen and minds it.</summary>
    public static bool Helper(GameWorld w, BuildingId pen) =>
        w.Settlers.Any(s => s is { StepStarted: true, CurrentStep: { Kind: Population.StepKind.MindHerd } step } && step.Building == pen);

    /// <summary>A cow with a name that has given calves.</summary>
    public static bool IsNurse(GameWorld w, Animal a) => a is { Sex: Sex.Female, Name: not null } && Def(w, a).Milk > 0 && a.Young >= Settings(w).Nurse.Calves;

    // ----- Time -----

    /// <summary>There is daylight, no storm and no deep snow: the herd may be out.</summary>
    public static bool MayGraze(GameWorld w, double seconds)
    {
        var rules = Settings(w);
        if (IsSnowedIn(w) || rules.IndoorWeather.Contains(w.Weather.Id)) return false;
        var (rise, set) = w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day));
        return w.DayPosition(seconds) is var now && now >= rise && now < set - rules.BackBeforeSunset;
    }

    public static bool IsSnowedIn(GameWorld w) => w.Climate.Snow > Settings(w).MaxSnow;

    /// <summary>Where the herd of a pen is out now; null = it stays at home.</summary>
    public static Pasture? Out(GameWorld w, BuildingId pen, double seconds) =>
        w.Livestock.Pastures.GetValueOrDefault(pen.Value) is { } p && p.Until > seconds && MayGraze(w, seconds) && !HerdThreats.IsDanger(w, p.Place) ? p : null;

    // ----- The leader's bell (С6) -----

    /// <summary>The leader of the herd wears a bell: the others follow it home faster.</summary>
    public static bool HasBell(GameWorld w, BuildingId pen) => w.GetState(pen) is { LeaderBell: true };

    /// <summary>Who leads a herd: the eldest female, else the eldest of all.</summary>
    public static Animal? LeaderOf(GameWorld w, BuildingId pen) => HerdOf(w, pen).OrderBy(a => a.Sex == Sex.Female ? 0 : 1).ThenBy(a => a.Born).ThenBy(a => a.Id).FirstOrDefault();

    // ----- Grass -----

    private static int Side(GameWorld w) => Math.Max(1, (int)(Settings(w).Grass.Square / w.Map.CellSize));

    /// <summary>The square of grass a place lies in; -1 = off the map or not reckoned yet.</summary>
    public static int SquareAt(GameWorld w, Vec2 p)
    {
        var (x, y) = w.Map.CellOf(p);
        return w.Livestock.Columns == 0 || !w.Map.InBounds(x, y) ? -1 : y / Side(w) * w.Livestock.Columns + x / Side(w);
    }

    public static Vec2 MiddleOf(GameWorld w, int square)
    {
        var side = Side(w) * w.Map.CellSize;
        return new((square % w.Livestock.Columns + 0.5) * side, (square / w.Livestock.Columns + 0.5) * side);
    }

    /// <summary>What stands compared with what could: 0..1 (0 where no grass grows).</summary>
    public static double ShareAt(GameWorld w, int square) => square < 0 || w.Livestock.Room[square] <= 0 ? 0 : Math.Clamp(w.Livestock.Grass[square] / w.Livestock.Room[square], 0, 1);

    /// <summary>What the squares around a place hold and what they could.</summary>
    public static (double Grass, double Room) Around(GameWorld w, Vec2 centre, double radius)
    {
        var (grass, room) = (0.0, 0.0);
        foreach (var i in Squares(w, centre, radius)) (grass, room) = (grass + w.Livestock.Grass[i], room + w.Livestock.Room[i]);
        return (grass, room);
    }

    internal static IEnumerable<int> Squares(GameWorld w, Vec2 centre, double radius)
    {
        if (w.Livestock.Columns == 0) yield break;
        var side = Side(w) * w.Map.CellSize;
        var rows = w.Livestock.Room.Length / w.Livestock.Columns;
        for (var y = Math.Max(0, (int)((centre.Y - radius) / side)); y <= Math.Min(rows - 1, (int)((centre.Y + radius) / side)); y++)
        for (var x = Math.Max(0, (int)((centre.X - radius) / side)); x <= Math.Min(w.Livestock.Columns - 1, (int)((centre.X + radius) / side)); x++)
            if (MiddleOf(w, y * w.Livestock.Columns + x).DistanceTo(centre) <= radius) yield return y * w.Livestock.Columns + x;
    }

    /// <summary>How many of a kind the grass around a place feeds in the long run: as much as grows back in a year when it is kept half grazed, spread over the year.</summary>
    public static int Feeds(GameWorld w, Vec2 centre, double radius, AnimalDef kind)
    {
        var g = Settings(w).Grass;
        var days = w.Defs.Seasons.Sum(s => s.Days);
        var growth = w.Defs.Seasons.Sum(s => s.Days * s.Growth) / days;
        return (int)(Around(w, centre, radius).Room * g.Growth * growth * (0.5 + g.Roots) * 0.5 / kind.Eats);
    }

    /// <summary>Where a herder takes the herd: the thickest grass near the pen, nearer rather than farther; null = everything is bare.</summary>
    public static Vec2? BestPasture(GameWorld w, Vec2 pen, double radius)
    {
        var region = w.Nav.RegionOf(pen);
        Vec2? best = null;
        var most = 0.0;
        foreach (var i in Squares(w, pen, radius))
        {
            if (ShareAt(w, i) <= Settings(w).Grass.Leave || MiddleOf(w, i) is var at && (!w.Nav.IsGround(at) || w.Nav.RegionOf(at) != region)) continue;
            var worth = Around(w, at, Settings(w).Spread).Grass * (1 - Settings(w).Grass.Way * at.DistanceTo(pen) / radius);
            if (worth > most) (best, most) = (at, worth);
        }
        return best;
    }

    /// <summary>The herder may stay here another while.</summary>
    public static bool IsWorthStaying(GameWorld w, Vec2 place) => Around(w, place, Settings(w).Spread) is var (grass, room) && room > 0 && grass / room > Settings(w).Grass.Leave;

    /// <summary>Bites off up to <paramref name="amount"/>; returns what there was to bite.</summary>
    internal static double Bite(GameWorld w, Vec2 at, double amount)
    {
        if (SquareAt(w, at) is not (>= 0 and var i)) return 0;
        var taken = Math.Clamp(w.Livestock.Grass[i] - Settings(w).Grass.Least * w.Livestock.Room[i], 0, amount);
        w.Livestock.Grass[i] -= taken;
        return taken;
    }

    /// <summary>A new morning: grass is counted again where nothing is built, and grows: slowly where it is bare or already high, not at all in winter.</summary>
    internal static void GrowGrass(GameWorld w)
    {
        var state = w.Livestock;
        var rules = Settings(w).Grass;
        var side = Side(w);
        var columns = (w.Map.Width + side - 1) / side;
        var room = new double[columns * ((w.Map.Height + side - 1) / side)];
        var grassy = w.Defs.Terrains.Select(t => rules.Terrain.Contains(t.Id)).ToArray();
        for (var y = 0; y < w.Map.Height; y++)
        for (var x = 0; x < w.Map.Width; x++)
            if (grassy[w.Map.TerrainCells[y * w.Map.Width + x]]) room[y / side * columns + x / side] += rules.PerCell;
        foreach (var b in w.Buildings)
        {
            var box = b.Footprint.Bounds();
            var ((x0, y0), (x1, y1)) = (w.Map.CellOf(new Vec2(box.MinX, box.MinY)), w.Map.CellOf(new Vec2(box.MaxX, box.MaxY)));
            for (var y = Math.Max(0, y0); y <= Math.Min(w.Map.Height - 1, y1); y++)
            for (var x = Math.Max(0, x0); x <= Math.Min(w.Map.Width - 1, x1); x++)
                if (grassy[w.Map.TerrainCells[y * w.Map.Width + x]] && b.Footprint.Contains(w.Map.CellCenter(x, y))) room[y / side * columns + x / side] -= rules.PerCell;
        }
        for (var i = 0; i < room.Length; i++) if (room[i] < 1e-9) room[i] = 0;
        var fresh = state.Columns == 0;
        (state.Columns, state.Room) = (columns, room);
        if (fresh)
        {
            state.Grass = [.. room];
            return;
        }
        var growth = rules.Growth * w.Season.Growth;
        for (var i = 0; i < room.Length; i++)
            state.Grass[i] = room[i] <= 0 ? 0 : Math.Clamp(state.Grass[i] + growth * (state.Grass[i] + rules.Roots * room[i]) * (1 - state.Grass[i] / room[i]), 0, room[i]);
    }

    /// <summary>Whether a drover's animal can be had now, and if not, why.</summary>
    public static PlacementError CanBuy(GameWorld w, AnimalOffer offer, string resource)
    {
        if (w.Livestock.Drover is not { Phase: DroverPhase.Staying }) return PlacementError.NotAvailable;
        if (PriceIn(w, offer, resource) is not { } price) return PlacementError.UnknownDefinition;
        if (PlaceFor(w, Def(w, offer.Animal), offer.Animal.Position) is null) return PlacementError.NotAvailable;
        return DiplomacyRules.HasGoods(w, resource, price) ? PlacementError.None : PlacementError.NotEnoughResources;
    }

    public static int? PriceIn(GameWorld w, AnimalOffer offer, string resource) =>
        resource == w.Defs.Trade.Currency ? offer.Coins : resource == Settings(w).Drover.Barter ? offer.Grain : null;
}
