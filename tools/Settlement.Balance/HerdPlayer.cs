using Settlement.Core.Geometry;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>What a village had of its animals (stage С5).</summary>
public sealed class HerdTally
{
    public int Bought { get; set; }
    public int Born { get; set; }
    /// <summary>Killed for their meat.</summary>
    public int Slaughtered { get; set; }
    /// <summary>Lost, by cause (see <see cref="AnimalLost"/>).</summary>
    public SortedDictionary<string, int> Lost { get; } = new(StringComparer.Ordinal);
    /// <summary>Goods that came of animals.</summary>
    public SortedDictionary<string, int> Gave { get; } = new(StringComparer.Ordinal);
    /// <summary>Days of work of herders, mowers and cheese makers.</summary>
    public double Work { get; set; }
    /// <summary>Worth of the food that came of animals, in days of one person's food.</summary>
    public double Food { get; set; }
    public int Murrains { get; set; }
    /// <summary>What was lost of the pens, when and how (--losses).</summary>
    public List<string> Notes { get; } = [];
    /// <summary>Heads in the pens and in the yards at the end of every day.</summary>
    public List<(int Pens, int Yards)> Heads { get; } = [];
}

/// <summary>
/// Keeps animals the way the in-game hints suggest: a pen by a wide meadow before the wandering herder comes, a barn for hay,
/// a roof before the first winter with a herd, only as many heads as there is hay for; pigs, hens and a dog by the houses.
/// </summary>
public sealed class HerdPlayer(GameSimulation sim, PlayStyle style, ScriptedPlayer hand)
{
    /// <summary>Grain a person that is not spent on animals: seed and bread come first.</summary>
    private const int GrainKept = 5;

    private readonly GameWorld _w = sim.World;

    private int Count(string def) => _w.Buildings.Count(b => b.DefId == def);

    public void Plan(bool hungry)
    {
        var day = _w.Day;
        if (style.Herd) PlanHerd(day, hungry);
        if (_w.Livestock.Drover is { Phase: DroverPhase.Staying }) Buy(hungry);
        // "Вирішіть, чи забивати хворих": it kills them while there are few.
        foreach (var b in _w.Buildings.Where(b => b.DefId == "pen"))
            if (_w.GetState(b.Id)!.CullSick != MurrainRules.SickIn(_w, b.Id) is 1 or 2) sim.Enqueue(new SetCullSickCommand(b.Id, !_w.GetState(b.Id)!.CullSick));
    }

    private void PlanHerd(long day, bool hungry)
    {
        var pen = _w.Buildings.FirstOrDefault(b => b.DefId == "pen");
        if (pen is null)
        {
            // Some days before he comes, when the village has its first homes and fields.
            if (!hungry && day % _w.Defs.Calendar.DaysPerYear >= 9 && Meadow(70) is { } at) hand.Place("pen", at);
            return;
        }
        if (Count("haybarn") == 0 && _w.Livestock.Animals.Values.Any(a => a.Pen == pen.Id)) hand.Place("haybarn", pen.Position, 22);
        // A second one when the first is full of what the herd needs.
        if (Count("haybarn") == 1 && HayRules.Of(_w).Need > 280) hand.Place("haybarn", pen.Position, 30);
        var state = _w.GetState(pen.Id)!;
        var herd = HerdRules.HerdOf(_w, pen.Id).ToList();
        if (herd.Count >= 1 && state is { Site: null, Level: 1 } && !hungry && _w.StockTotal("wood") >= 60 && _w.StockTotal("stone") >= 20) sim.Enqueue(new UpgradeBuildingCommand(pen.Id));
        if (herd.Any(a => a is { Kind: "cow", Milk: > 0 }) && Count("dairy") == 0 && !hungry) hand.Place("dairy", pen.Position, 12);

        // "Лишити на зиму": what the pen holds without crowding, and in autumn no more than there is hay for.
        var room = _w.PlacesOf(pen.Id) * MurrainRules.Settings(_w).Crowd;
        var hay = HayRules.Of(_w);
        if (hay is { DaysToWinter: <= 6, Need: > 0 }) room = Math.Min(room, herd.Sum(a => HerdRules.Def(_w, a).Room) * Math.Max(0.2, (hay.Have + hay.Drying) / (double)hay.Need));
        Keep("cow", (int)Math.Floor(room * 0.6));
        Keep("sheep", (int)Math.Floor(room * 0.4 / _w.Defs.Animal("sheep").Room));

        void Keep(string kind, int heads)
        {
            if (state.Keep.TryGetValue(kind, out var now) && now == heads) return;
            sim.Enqueue(new SetHerdKeepCommand(pen.Id, kind, heads));
        }
    }

    /// <summary>A cow in milk, a bull and some sheep; hens with a cock, a sow with a boar, a dog. Coins first, grain only what can be spared.</summary>
    private void Buy(bool hungry)
    {
        var defs = _w.Defs;
        var coins = _w.StockTotal(defs.Trade.Currency);
        var grain = hungry ? 0 : _w.StockTotal(defs.Livestock.Drover.Barter) - GrainKept * _w.SettlerCount;
        foreach (var offer in _w.Livestock.Drover!.Offers.OrderBy(o => Rank(o.Animal)).ThenBy(o => o.Animal.Id))
        {
            var kind = defs.Animal(offer.Animal.Kind);
            if (kind.Yard > 0 ? !style.Yard : !style.Herd) continue;
            var ox = offer.Animal.Ox;
            if (ox) continue; // a pair costs a year's luxury: no measure of the herd itself
            var by = coins >= offer.Coins ? defs.Trade.Currency : grain >= offer.Grain ? defs.Livestock.Drover.Barter : null;
            if (by is null || HerdRules.CanBuy(_w, offer, by) != PlacementError.None) continue;
            if (by == defs.Trade.Currency) coins -= offer.Coins; else grain -= offer.Grain;
            sim.Enqueue(new BuyAnimalCommand(offer.Animal.Id, by));
        }

        int Rank(Animal a)
        {
            var male = a.Sex == Settlement.Core.Defs.Sex.Male;
            var have = _w.Livestock.Animals.Values.Count(x => x.Kind == a.Kind && x.Sex == a.Sex);
            var first = a.Kind switch { "cow" => male ? 1 : 0, "dog" => 2, "hen" => male ? 4 : 3, "pig" => male ? 6 : 5, _ => male ? 8 : 7 };
            return first + (have > 0 && male ? 20 : 0);
        }
    }

    /// <summary>The nearest place with grass for a full pen.</summary>
    private Vec2? Meadow(double radius)
    {
        var start = _w.Map.StartPosition;
        var cow = _w.Defs.Animal("cow");
        (Vec2 At, double Score)? best = null;
        for (var r = 24.0; r <= 100; r += 8)
        for (var a = 0; a < 16; a++)
        {
            var p = start + new Vec2(Math.Cos(a * Math.PI / 8), Math.Sin(a * Math.PI / 8)) * r;
            if (_w.CheckBuildingPlacement("pen", p, 0) != PlacementError.None) continue;
            var score = Math.Min(12, HerdRules.Feeds(_w, p, radius, cow)) * 8 - r;
            if (best is null || score > best.Value.Score) best = (p, score);
        }
        return best is { Score: > -40 } x ? x.At : null;
    }

    /// <summary>Counts what happens to the animals.</summary>
    internal static void Watch(GameSimulation sim, HerdTally tally)
    {
        var w = sim.World;
        sim.Events.Subscribe<AnimalLost>(e => tally.Lost[e.Cause] = tally.Lost.GetValueOrDefault(e.Cause) + 1);
        sim.Events.Subscribe<AnimalLost>(e => { if (!YardRules.IsYard(w, e.Animal)) tally.Notes.Add($"day {w.Day}: {e.Animal.Kind} {e.Cause}{(w.Buildings.FirstOrDefault(b => b.DefId == "pen") is { } p ? $", pen level {w.GetState(p.Id)!.Level}, herders {w.GetState(p.Id)!.Workers.Count}, hay {w.StockTotal("hay")}" : ", no pen")}"); });
        sim.Events.Subscribe<AnimalBorn>(_ => tally.Born++);
        sim.Events.Subscribe<AnimalSlaughtered>(e =>
        {
            tally.Slaughtered++;
            // The hunter's meat is not of the herd: only what the knife gave.
            tally.Gave["meat"] = tally.Gave.GetValueOrDefault("meat") + e.Meat;
        });
        sim.Events.Subscribe<MurrainBroke>(_ => tally.Murrains++);
    }

    internal static void Count(GameWorld w, HerdTally tally)
    {
        tally.Heads.Add((w.Livestock.Animals.Values.Count(a => a.Pen is not null && !YardRules.IsYard(w, a)), YardRules.All(w).Count(a => a.Pen is not null)));
        tally.Work += w.Buildings.Where(b => b.DefId is "pen" or "haybarn" or "dairy").Sum(b => w.GetState(b.Id)!.Workers.Count);
        foreach (var good in new[] { "milk", "cheese", "eggs", "wool", "hay" }) if (w.Stats.TotalProduced(good) is > 0 and var n) tally.Gave[good] = (int)n;
        tally.Bought = w.Livestock.Animals.Count + tally.Slaughtered + tally.Lost.Values.Sum() - tally.Born;
        // Milk is drunk or made into cheese; each kind counts by what it is worth to the need.
        var need = w.Defs.NeedPerDay(w.Defs.NeedSettings.FoodNeed);
        var spent = tally.Gave.GetValueOrDefault("cheese") * w.Defs.FoodWorth("cheese");
        var made = w.Defs.Recipes.FirstOrDefault(r => r.Outputs.ContainsKey("cheese"));
        var drunk = made is null ? 0 : Math.Max(0, tally.Gave.GetValueOrDefault("milk") - tally.Gave.GetValueOrDefault("cheese") * (double)made.Inputs["milk"] / made.Outputs["cheese"]);
        tally.Food = (spent + drunk * w.Defs.FoodWorth("milk") + tally.Gave.GetValueOrDefault("eggs") * w.Defs.FoodWorth("eggs") + tally.Gave.GetValueOrDefault("meat") * w.Defs.FoodWorth("meat")) / need;
    }
}
