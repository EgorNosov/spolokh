using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>How much a scripted player does against sickness (stage С6).</summary>
public enum HealthCare
{
    /// <summary>Nothing: no healer, whatever the hints say.</summary>
    None,
    /// <summary>A healer once somebody needs one.</summary>
    Healer,
    /// <summary>Everything the hints speak of: a bathhouse, a house for the sick, a clean well, a door shut to sick strangers.</summary>
    All,
}

/// <summary>How a village fared with sickness, sampled at the end of every day.</summary>
public sealed class HealthTally
{
    /// <summary>Days people were sick, all together, and days all people lived.</summary>
    public int SickDays { get; set; }
    public int PeopleDays { get; set; }
    /// <summary>Of the sick days, those under a healer's care, and in a house for the sick.</summary>
    public int Cared { get; set; }
    public int InWard { get; set; }
    public int Washed { get; set; }
    public int Outbreaks { get; set; }
    public int OutbreakDays { get; set; }
    public int ClosedDays { get; set; }
    public int MostSick { get; set; }
    /// <summary>Every sickness that passed: whether it was treated, how long it took, the health before and after.</summary>
    public List<(string Disease, bool Treated, double Days, double Before, double After)> Cases { get; } = [];
    /// <summary>Outbreaks: day, disease, sick, dead; and how those who died of a sickness fared (--sickness --losses).</summary>
    public List<string> Notes { get; } = [];
    private readonly SortedDictionary<long, List<string>> _courses = [];
    /// <summary>What happened to one of the sick, a line for each evening and each treatment.</summary>
    public List<string> Course(long settler) => _courses.TryGetValue(settler, out var list) ? list : _courses[settler] = [];
}

/// <summary>Cares for the health of the village the way the in-game hints suggest.</summary>
public sealed class HealthPlayer(GameSimulation sim, HealthCare care, ScriptedPlayer hand)
{
    /// <summary>As the hint about the bathhouse says: a smaller village has more urgent things to build.</summary>
    private const int BathPeople = 14;

    private readonly GameWorld _w = sim.World;
    private readonly Vec2 _start = sim.World.Map.StartPosition;

    private int Count(string def) => _w.Buildings.Count(b => b.DefId == def);

    /// <summary>Once a day, after food and homes.</summary>
    public void Plan()
    {
        if (care == HealthCare.None) return;
        if (Count("healer") == 0 && _w.Settlers.Any(WoundRules.NeedsHealer)) hand.Place("healer", _start + new Vec2(8, -12), 4);
        if (care != HealthCare.All) return;

        // "Нікого не впускати": while a caravan with a sick merchant comes, and not a day longer than the danger lasts.
        var strangers = _w.Caravans.Any(c => c.Phase == CaravanPhase.Arriving && SicknessRules.IsSick(_w, c));
        if (strangers != QuarantineRules.IsClosed(_w)) sim.Enqueue(new SetClosedCommand(strangers));

        // First of all the healer: the rest only keeps others from falling sick.
        if (!HealingRules.Huts(_w).Any()) return;
        var sick = _w.Settlers.Count(s => s.Disease is not null);
        if (Count("sickhouse") == 0 && sick > 0 && _w.SettlerCount >= BathPeople) hand.Place("sickhouse", _start + new Vec2(-6, 26), 4);
        // Close to a well with good water, or nobody can wash there.
        if (Count("bathhouse") == 0 && sick > 0 && _w.SettlerCount >= BathPeople && _w.Buildings.FirstOrDefault(b => WaterRules.IsWell(_w, b.Id) && _w.IsComplete(b.Id)) is { } well)
            hand.Place("bathhouse", well.Position, 6);
        // "Не топлять: дров ледве стане на хати": more of it, and more in stock.
        if (Count("bathhouse") > 0)
        {
            if (Count("woodshed") is > 0 and < 3 && _w.ConstructionSites().All(x => x.Building.DefId != "woodshed")) hand.Place("woodshed", _start + new Vec2(20, 16));
            foreach (var b in _w.Buildings.Where(b => b.DefId == "woodshed" && _w.IsComplete(b.Id) && _w.GetState(b.Id)!.StockLimit < 250).ToList()) sim.Enqueue(new SetStockLimitCommand(b.Id, 250));
        }
        // "Вода в колодязі брудна": another one farther off, then the old one goes.
        foreach (var foul in _w.Buildings.Where(b => WaterRules.IsWell(_w, b.Id) && _w.IsComplete(b.Id) && WaterRules.Taints(_w, b.Id).Any()).Take(1).ToList())
            if (_w.Buildings.Any(b => b.Id != foul.Id && WaterRules.IsWell(_w, b.Id) && _w.IsComplete(b.Id) && !WaterRules.Taints(_w, b.Id).Any())) sim.Enqueue(new DemolishBuildingCommand(foul.Id));
            else if (_w.ConstructionSites().All(x => x.Building.DefId != "well")) hand.Place("well", foul.Position, 16);
    }

    public static void Watch(GameSimulation sim, HealthTally tally)
    {
        sim.Events.Subscribe<OutbreakBegan>(_ => tally.Outbreaks++);
        var ill = new SortedDictionary<long, (string Disease, double At, double Health)>();
        double Now() => sim.GameSeconds / sim.World.Defs.Calendar.SecondsPerDay;
        sim.Events.Subscribe<SettlerFellSick>(e => ill[e.Id.Value] = (e.Disease, Now(), sim.World.GetSettler(e.Id)?.Health ?? 1));
        sim.Events.Subscribe<SettlerRecovered>(e =>
        {
            if (ill.Remove(e.Id.Value, out var was) && sim.World.GetSettler(e.Id) is { } s) tally.Cases.Add((was.Disease, e.Treated, Now() - was.At, was.Health, s.Health));
        });
        sim.Events.Subscribe<SettlerTreated>(e => tally.Course(e.Id.Value).Add($"{Now():0.0} treated{(e.Herbs ? "" : " without herbs")}"));
        sim.Events.Subscribe<SettlerDied>(e =>
        {
            if (!ill.Remove(e.Id.Value, out var had) || sim.World.Defs.Threats.Diseases.All(d => d.Id != e.Cause)) return;
            tally.Notes.Add($"day {Now():0.0} died of {e.Cause} at {e.Age:0}, sick since {had.At:0.0} with health {had.Health:0.00} ({string.Join(", ", tally.Course(e.Id.Value))})");
        });
        sim.Events.Subscribe<OutbreakOver>(e => tally.Notes.Add($"till day {sim.World.Day}: {e.Disease}, sick {e.Sick}, dead {e.Dead}"));
    }

    public static void Count(GameWorld w, double now, HealthTally tally)
    {
        var sick = w.Settlers.Where(s => s.Disease is not null).ToList();
        foreach (var s in sick) tally.Course(s.Id.Value).Add($"{now:0.0} {s.Health:0.00}{(s.Ward is not null ? " in the sick house" : "")} weak x{SicknessRules.Burden(w, s):0.0} {string.Join("+", SicknessRules.Weaknesses(w, s))}, needs {string.Join("/", s.Needs.Take(3).Select(n => n.ToString("0.0")))}");
        tally.SickDays += sick.Count;
        tally.PeopleDays += w.SettlerCount;
        tally.MostSick = Math.Max(tally.MostSick, sick.Count);
        tally.Cared += sick.Count(s => s.CareLeft > 0);
        tally.InWard += sick.Count(s => s.Ward is not null);
        tally.Washed += w.Settlers.Count(s => s.CleanUntil > now);
        if (w.Outbreak is not null) tally.OutbreakDays++;
        if (QuarantineRules.IsClosed(w)) tally.ClosedDays++;
    }
}
