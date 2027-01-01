using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Farming;
using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>How a scripted player plays: how often it acts, whether it watches the food, how fast it grows.</summary>
/// <param name="Every">Acts once in this many days.</param>
/// <param name="WatchFood">Looks at the food line of the top bar and answers it with fields and fewer homes.</param>
/// <param name="Fields">Share of the usual number of fields it lays out.</param>
/// <param name="Prepares">Lays in firewood and storage room before winter.</param>
/// <param name="UnderArms">Share of the people it makes soldiers and marches on towns with (see <see cref="WarPlayer"/>); 0 = lives in peace.</param>
/// <param name="Herd">Keeps cows and sheep (see <see cref="HerdPlayer"/>).</param>
/// <param name="Health">What it does against sickness (see <see cref="HealthPlayer"/>).</param>
/// <param name="Yard">Keeps pigs, hens and a dog by the houses.</param>
public sealed record PlayStyle(string Name, int Every = 1, bool WatchFood = true, int MaxHouses = 8, int SpareBeds = 3,
    double Fields = 1, bool Prepares = true, double UnderArms = 0, bool Herd = false, bool Yard = false, HealthCare Health = HealthCare.Healer)
{
    public static readonly PlayStyle Careful = new("careful");
    public static readonly PlayStyle Slow = new("slow", Every: 3);
    public static readonly PlayStyle Careless = new("careless", WatchFood: false, Fields: 0.67, Prepares: false, Health: HealthCare.None);
    public static readonly PlayStyle Fast = new("fast", MaxHouses: 16, SpareBeds: 7);
    /// <summary>Careful at home, but lives by war.</summary>
    public static readonly PlayStyle Raider = new("raider", UnderArms: 0.3);

    /// <summary>Careful, with animals: all kinds, those of the pens only, those of the yards only.</summary>
    public static readonly PlayStyle Herder = new("herder", Herd: true, Yard: true);
    public static readonly PlayStyle Cowherd = new("cowherd", Herd: true);
    public static readonly PlayStyle Yarder = new("yarder", Yard: true);

    /// <summary>Careful, and does everything against sickness; careful, and does nothing against it.</summary>
    public static readonly PlayStyle Healthy = new("healthy", Health: HealthCare.All);
    public static readonly PlayStyle Unwell = new("unwell", Health: HealthCare.None);

    public static IReadOnlyList<PlayStyle> All { get; } = [Careful, Slow, Careless, Fast, Raider, Herder, Cowherd, Yarder, Healthy, Unwell];
}

/// <summary>
/// A simple player for balance checks: places the usual buildings in the usual order when the stock
/// allows, the way the in-game hints suggest. It only sends commands, like a person does. It is no
/// measure of how a person fares; it compares one set of rules and numbers with another.
/// </summary>
public sealed class ScriptedPlayer(GameSimulation sim, PlayStyle style)
{
    /// <summary>Food in stock (days) under which a watching player lays out more fields, whatever the outlook says.</summary>
    private const double LowFoodDays = 3;
    private const int MostFields = 20;
    /// <summary>Free room in the stores under which a watching player builds one more.</summary>
    private const int LowSpace = 150;

    private readonly GameWorld _w = sim.World;
    private readonly Vec2 _start = sim.World.Map.StartPosition;
    private readonly Dictionary<string, (long Day, Vec2? At)> _sites = new();

    private readonly WarPlayer? _war = style.UnderArms > 0 ? new WarPlayer(sim, style) : null;

    private HerdPlayer? _herd;
    private HealthPlayer? _health;

    /// <summary>What it placed and when.</summary>
    public List<string> Log { get; } = [];

    private int Count(string def) => _w.Buildings.Count(b => b.DefId == def);

    private bool Affordable(string def)
    {
        foreach (var (res, amount) in _w.Defs.Building(def).Cost)
        {
            var pending = _w.ConstructionSites().Sum(x => x.Site.Required.GetValueOrDefault(res) - x.Site.DeliveredAmount(res));
            if (_w.StockTotal(res) - pending < amount) return false;
        }
        return true;
    }

    /// <summary>The part of the map the settlers can walk to, seen from the door of the first storehouse.</summary>
    private int Reachable() => _w.Nav.RegionOf(_w.AccessPoint(_w.Buildings.First(b => b.DefId == "storehouse").Id) ?? _start);

    /// <summary>Free, reachable spot for a building as close as possible to a point.</summary>
    private Vec2? Spot(string def, Vec2 near, double minDistance = 0, double maxDistance = 90)
    {
        var d = _w.Defs.Building(def);
        var region = Reachable();
        for (var r = minDistance; r < maxDistance; r += 2)
        for (var a = 0; a < 24; a++)
        {
            var p = near + new Vec2(Math.Cos(a * Math.PI / 12), Math.Sin(a * Math.PI / 12)) * r;
            if (_w.CheckBuildingPlacement(def, p, 0) != PlacementError.None) continue;
            if (!d.Field && _w.Nav.RegionOf(p + new Vec2(0, d.Depth / 2.0 + 1.5)) != region) continue;
            if (Closes(def, p)) continue;
            return p;
        }
        return null;
    }

    /// <summary>The game warns when a building would wall somebody in: the player minds it.</summary>
    private bool Closes(string def, Vec2 p) =>
        PassageRules.Check(_w, _w.Defs.Building(def), _w.BuildingFootprint(_w.Defs.Building(def), p, 0)) is var (closed, itself) && (itself || closed.Count > 0);

    /// <summary>The closest free spot for the building with a good patch of the resource well within its reach.</summary>
    private Vec2? Nearest(string def, string resource)
    {
        if (_sites.TryGetValue(def, out var known) && _w.Day - known.Day < 6) return known.At;
        var index = _w.Defs.Resources.Select((r, i) => (r, i)).First(x => x.r.Id == resource).i;
        var enough = resource switch { "wood" => 60, "berries" => 14, _ => 8 };
        var map = _w.Map;
        var region = Reachable();
        var cells = new List<Vec2>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
            if (map.Deposits.ResourceAt(x, y) == index && map.Deposits.AmountAt(x, y) > 0 && map.CellCenter(x, y).DistanceTo(_start) < 160 && _w.Nav.RegionOf(map.CellCenter(x, y)) == region)
                cells.Add(map.CellCenter(x, y));

        var reach = Math.Min(24, _w.Defs.Building(def).Harvest!.Radius * 0.8);
        Vec2? best = null;
        var bestScore = double.MaxValue;
        for (var r = 10.0; r <= 120; r += 4)
        for (var a = 0; a < 32; a++)
        {
            if (r >= bestScore) break;
            var p = _start + new Vec2(Math.Cos(a * Math.PI / 16), Math.Sin(a * Math.PI / 16)) * r;
            if (_w.CheckBuildingPlacement(def, p, 0) != PlacementError.None || _w.Nav.RegionOf(p + new Vec2(0, _w.Defs.Building(def).Depth / 2.0 + 1.5)) != region) continue;
            var n = cells.Count(c => c.DistanceTo(p) < reach);
            if (n == 0) continue;
            var score = r + Math.Max(0, enough - n) * (120.0 / enough);
            if (score < bestScore && !Closes(def, p)) (best, bestScore) = (p, score);
        }
        _sites[def] = (_w.Day, best);
        return best;
    }

    internal bool Place(string def, Vec2 near, double minDistance = 0)
    {
        if (!Affordable(def) || Spot(def, near, minDistance) is not { } p) return false;
        sim.Enqueue(new PlaceBuildingCommand(def, p, 0));
        Log.Add($"day {_w.Day}: {def}");
        return true;
    }

    private void PlaceAtDeposit(string def, string resource)
    {
        if (Nearest(def, resource) is { } site) Place(def, site);
    }

    /// <summary>A field inside the working radius of some farm (the radius the game draws); else one more farm.</summary>
    private bool PlaceField()
    {
        if (!Affordable("field")) return false;
        var radius = _w.Defs.Building("farm").Farming!.Radius - _w.Defs.Building("field").Width / 2.0;
        foreach (var farm in _w.Buildings.Where(b => b.DefId == "farm"))
        {
            if (Spot("field", farm.Position, 12, radius) is not { } p) continue;
            sim.Enqueue(new PlaceBuildingCommand("field", p, 0));
            Log.Add($"day {_w.Day}: field");
            return true;
        }
        return Count("farm") < 4 && Place("farm", _w.Buildings.Last(b => b.DefId == "farm").Position, 40);
    }

    private int Fields(int usual) => Math.Max(1, (int)Math.Round(usual * style.Fields));

    /// <summary>Called at the start of every game day.</summary>
    public void Plan()
    {
        var day = _w.Day;
        if (day % style.Every != 0) return;
        var beds = _w.Buildings.Sum(b => _w.BedsOf(b.Id));
        var hasFarm = Count("farm") > 0;
        // Watching the food line in the top bar: when it is low, no new homes (no newcomers) and
        // more land under the plough.
        var need = _w.Defs.NeedSettings.FoodNeed;
        var foodDays = _w.StockValueFor(need) / Math.Max(1, _w.SettlerCount * _w.Defs.NeedPerDay(need));
        // The line also tells how much is missing until next year's harvest, a reserve for hard times included.
        var outlook = style.WatchFood ? FoodOutlookRules.Of(_w) : null;
        var missing = outlook is null ? 0 : FoodOutlookRules.ShortOfReserve(_w, outlook);
        var tooLittle = missing > 0;
        var hungry = style.WatchFood && day >= 10 && (foodDays < LowFoodDays || tooLittle);
        if (tooLittle && outlook!.SowDaysLeft > 0 && hasFarm)
            for (var i = Math.Min(3, (int)Math.Ceiling(missing / Math.Max(1, outlook.PerField))); i > 0 && Count("field") < MostFields; i--) PlaceField();
        else if (hungry && hasFarm && Count("field") < MostFields) PlaceField();
        if (hungry && Count("gatherer") < 2) PlaceAtDeposit("gatherer", "berries");
        // The advice line of an orc settlement: meat for the great wolves is running out.
        if ((hungry || day >= 4 && WorgRules.DaysOfFood(_w) < 10) && Count("hunter") == 0) PlaceAtDeposit("hunter", "wood");

        // The advice line in a famine: the seed may be eaten; and once there is food again, kept.
        if (style.WatchFood && (_w.Famine ? !_w.EatSeed : _w.EatSeed && foodDays > 5)) sim.Enqueue(new SetEatSeedCommand(_w.Famine));

        // A raider lives by risk: only real want keeps the soldiers at home, not a thin reserve.
        var want = style.WatchFood && day >= 10 && (foodDays < LowFoodDays || outlook is { Missing: > 0 });
        _war?.Plan(want);

        if (style.Herd || style.Yard) (_herd ??= new HerdPlayer(sim, style, this)).Plan(want || hungry);

        // "Склад: 540/600" in the top bar: room for the harvest before anything else, and the goods for it are saved up.
        if (style.WatchFood && day >= 6 && _w.StorageCapacityTotal - _w.StorageUsedTotal < LowSpace && Count("storehouse") < 5
            && _w.ConstructionSites().All(x => x.Building.DefId != "storehouse"))
        {
            Place("storehouse", _start + new Vec2(-24, 8), 4);
            return;
        }

        if (style.WatchFood)
        {
            // "Ліс довкола лісорубів закінчується" in the news: the woodcutters plant what they fell, as the line advises.
            if (_w.EventLog.Any(e => e.EventId == Chronicle.ForestEnds))
                foreach (var b in _w.Buildings.Where(b => b.DefId == "woodcutter" && _w.IsComplete(b.Id) && !_w.GetState(b.Id)!.Replant).ToList())
                    sim.Enqueue(new SetReplantCommand(b.Id, true));
            // Little bread in the stores next to plenty of grain or flour: one more mill or bakery, not more fields.
            var pace = Math.Max(1.0, _w.SettlerCount / 2.0);
            if (day >= 10 && foodDays < LowFoodDays && _w.ConstructionSites().All(x => x.Building.DefId is not ("mill" or "bakery")))
            {
                if (_w.StockTotal("flour") > pace * 2) { if (Count("bakery") < 5) Place("bakery", _start + new Vec2(-22, -4)); }
                else if (_w.StockTotal("grain") > pace * 10 && Count("mill") < 3) Place("mill", _start + new Vec2(16, -10), 4);
            }
        }

        // The only mill (or bakery) fell in a storm: its site goes before all others.
        foreach (var id in new[] { "mill", "bakery" })
            if (_w.Buildings.Where(b => b.DefId == id).ToList() is var all && all.All(b => !_w.IsComplete(b.Id)))
                foreach (var b in all.Where(b => _w.GetState(b.Id)!.Priority < BuildingState.MaxPriority)) sim.Enqueue(new SetBuildingPriorityCommand(b.Id, BuildingState.MaxPriority));

        if (_war is { WantsBarracks: true } && !want) Place("barracks", _start + new Vec2(30, -14), 4);
        if (Count("gatherer") == 0) PlaceAtDeposit("gatherer", "berries");
        if (Count("woodcutter") == 0) PlaceAtDeposit("woodcutter", "wood");
        if (Count("farm") == 0) Place("farm", _start + new Vec2(0, 22), 8);
        if (hasFarm && Count("field") < Fields(day < 6 ? 2 : day < 14 ? 4 : 6)) PlaceField();
        if (Count("house") < 2) Place("house", _start + new Vec2(-14, 12));
        if (Count("storehouse") < 2 && day >= 1) Place("storehouse", _start + new Vec2(0, -14), 4);
        if (Count("woodshed") == 0 && day >= 1) Place("woodshed", _start + new Vec2(14, 12));
        if (Count("quarry") == 0 && day >= 1) PlaceAtDeposit("quarry", "stone");
        // "Камінь поруч закінчується" in the top bar: one more quarry, by other rocks.
        if (style.WatchFood && Count("quarry") is > 0 and < 4 && ForestRules.StoneRunsOutIn(_w) is not null && _w.ConstructionSites().All(x => x.Building.DefId != "quarry")) PlaceAtDeposit("quarry", "stone");
        if (Count("mill") == 0 && day >= 2) Place("mill", _start + new Vec2(16, -10));
        if (Count("bakery") == 0 && day >= 2) Place("bakery", _start + new Vec2(-16, -12));
        // Homes ahead of the population, so newcomers come.
        // "Село старіє" in the news: more homes than planned, with room for families.
        var ageing = style.WatchFood && _w.EventLog.Any(e => e.EventId == Chronicle.Ageing && day - e.Day < 24);
        if (day >= 2 && !hungry && beds - _w.SettlerCount < style.SpareBeds + (ageing ? 3 : 0) && Count("house") < style.MaxHouses + (ageing ? 6 : 0))
            Place("house", _start + new Vec2(-14, 20), 4);
        if (day >= 8 && Count("tailor") == 0) Place("tailor", _start + new Vec2(20, 4));
        if (hasFarm && day >= 8 && !_w.Buildings.Any(b => _w.GetState(b.Id)?.Field?.Crop == "flax")
            && _w.Buildings.LastOrDefault(b => b.DefId == "field") is { } f && _w.GetState(f.Id)?.Field?.Stage == FieldStage.Fallow)
            sim.Enqueue(new SetFieldCropCommand(f.Id, "flax"));
        // Bread and berries go bad (stage С1): a player who watches the food digs a cellar once there is stone to spare.
        if (style.WatchFood && day >= 10 && Count("cellar") == 0) Place("cellar", _start + new Vec2(-10, -6), 4);
        // Beasts come in autumn and robbers from the second week on: a careful player hangs a bell before that.
        if (style.WatchFood && day >= 7 && Count("belfry") == 0) Place("belfry", _start + new Vec2(4, 8), 4);
        // The top bar says who has no grave and who is hurt (stage С2).
        if (_w.BodyCount > 0 && !BurialRules.HasRoom(_w) && _w.ConstructionSites().All(x => x.Building.DefId != "cemetery")) Place("cemetery", _start + new Vec2(34, 34), 4);
        (_health ??= new HealthPlayer(sim, style.Health, this)).Plan();
        if (day >= 10 && Count("tavern") == 0) Place("tavern", _start + new Vec2(0, -20));
        if (day >= 12 && _w.SettlerCount >= 14 && Count("woodcutter") < 2) PlaceAtDeposit("woodcutter", "wood");
        if (day >= 14 && _w.SettlerCount >= 16 && Count("bakery") < 2) Place("bakery", _start + new Vec2(-22, -4));
        if (day >= 16 && _w.SettlerCount >= 16 && Count("farm") < 2) Place("farm", _start + new Vec2(28, 26), 8);
        if (Count("farm") >= 2 && Count("field") < Fields(10)) PlaceField();
        if (day >= 18 && Count("well") < 2) Place("well", _start + new Vec2(10, 18));
        if (!style.Prepares || day < 22) return;
        // Before winter: more firewood in stock, a second woodshed and a third storehouse for the harvest.
        foreach (var b in _w.Buildings.Where(b => b.DefId == "woodshed" && _w.GetState(b.Id)!.StockLimit < 150).ToList())
            sim.Enqueue(new SetStockLimitCommand(b.Id, 150));
        if (Count("woodshed") < 2) Place("woodshed", _start + new Vec2(20, 16));
        if (Count("storehouse") < 3) Place("storehouse", _start + new Vec2(-24, 8), 4);
    }
}
