using System.Collections.Concurrent;
using System.Globalization;
using Settlement.Balance;
using Settlement.Core.Defs;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

// Balance check: plays many games by script and prints how the settlements fare.
//   dotnet run -c Release --project tools/Settlement.Balance -- [--styles=careful,slow] [--seeds=1-40]
//     (herder, cowherd, yarder keep animals: --days=192 shows four years of it)
//     (healthy does all against sickness, unwell nothing: --sickness tells the difference)
//     [--days=62] [--start=1] [--soil=1] [--peaceful] [--night] [--difficulty=hard] [--race=orc] [--units: who is good against whom, no games] [--csv=<file>] [--battles] [--losses] [--sickness] [--defs=<folder>]
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var options = args.Select(a => a.TrimStart('-').Split('=', 2)).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "true");
string Option(string name, string otherwise) => options.GetValueOrDefault(name, otherwise);

var dir = Option("defs", Path.Combine("data", "defs"));
var defs = DefDatabase.LoadFromDirectory(dir);
if (Option("start", "1") is var start && start != "1") defs = BalanceRun.WithStart(defs, double.Parse(start));
if (Option("soil", "1") is var soil && soil != "1") defs = BalanceRun.WithSoil(defs, double.Parse(soil));
if (options.ContainsKey("units")) { UnitTable.Print(defs); return; }
var days = int.Parse(Option("days", "62"));
var range = Option("seeds", "1-20").Split('-').Select(int.Parse).ToArray();
var styles = Option("styles", "careful,slow,careless,fast").Split(',').Select(n => PlayStyle.All.First(s => s.Name == n)).ToList();
var games = (from s in styles from seed in Enumerable.Range(range[0], range[^1] - range[0] + 1) select (Style: s, Seed: (ulong)seed)).ToList();

// --night: every workshop works by night too once the village has 16 people; tells how often that ends in a fire.
var night = options.ContainsKey("night");
int fires = 0, nights = 0;
var read = new ConcurrentDictionary<GameSimulation, long>(); // the last line of each game's history already counted
void NightShifts(GameSimulation sim)
{
    var w = sim.World;
    foreach (var b in w.Buildings.Where(b => w.IsComplete(b.Id) && NightWorkRules.Allows(w, defs.Building(b.DefId))))
    {
        if (w.GetState(b.Id)!.NightShift != w.SettlerCount >= 16) sim.Enqueue(new SetNightShiftCommand(b.Id, w.SettlerCount >= 16));
        if (w.Settlers.Any(s => s.NightShift && s.Workplace == b.Id)) Interlocked.Increment(ref nights);
    }
    var last = read.GetValueOrDefault(sim, -1);
    Interlocked.Add(ref fires, w.EventLog.Count(e => e.Serial > last && e.EventId == LogEntry.NightWorkFire));
    if (w.EventLog.Count > 0) read[sim] = w.EventLog[^1].Serial;
}

// --thefts: nights on which food was carried off, how many of the thieves are known, and the most hunger anybody remembers, by game (С8).
var thefts = new ConcurrentDictionary<(string Style, ulong Seed), (int Cases, int Known, double Want)>();
void Count(GameSimulation sim, PlayStyle style, ulong seed)
{
    var law = sim.World.Law;
    var want = law.Want.Values.DefaultIfEmpty(0).Max();
    thefts[(style.Name, seed)] = (law.Cases.Count, law.Cases.Count(LawRules.IsKnown), Math.Max(want, thefts.GetValueOrDefault((style.Name, seed)).Want));
}

var results = new ConcurrentBag<BalanceResult>();
Parallel.ForEach(Partitioner.Create(games, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
    g => results.Add(BalanceRun.Play(defs, g.Seed, g.Style, days, threats: !options.ContainsKey("peaceful"), eachDay: night ? NightShifts : options.ContainsKey("thefts") ? sim => Count(sim, g.Style, g.Seed) : null, difficulty: options.GetValueOrDefault("difficulty"), race: options.GetValueOrDefault("race"))));

var marks = new[] { 24, 36, 48, 62, 96, 144, 192 }.Where(d => d <= days).ToList();
Console.WriteLine($"{"style",-9} {"n",3}  {"gone",4} {"<8",3} {">=8",4} {">=20",4}  {"most",4} {"deaths",6} {"starved",7} {"hungry d.",9} {"after 3 d.",10} {"food work",9}  median people on day {string.Join("/", marks)}  births  children  died old  journeymen/masters/families on day {string.Join("/", marks.Where(d => d >= 48))}");
foreach (var style in styles)
{
    var r = results.Where(x => x.Style == style.Name).OrderBy(x => x.Seed).ToList();
    var after = r.Select(x => x.AliveAfterHunger(3)).OfType<double>().ToList();
    Console.WriteLine($"{style.Name,-9} {r.Count,3}  {r.Count(x => x.People == 0),4} {r.Count(x => x.People is > 0 and < 8),3} {r.Count(x => x.People >= 8),4} {r.Count(x => x.People >= 20),4}  "
        + $"{Median(r.Select(x => (double)x.MostPeople)),4:0} {Median(r.Select(x => (double)x.TotalDeaths)),6:0.#} {Median(r.Select(x => (double)x.Starved)),7:0.#} {Median(r.Select(x => (double)x.StarvedDays)),9:0.#} "
        + $"{(after.Count == 0 ? "-" : $"{Median(after):0%} ({after.Count})"),10} {r.Average(x => x.FoodWorkShare),9:0%}  {string.Join("/", marks.Select(d => Median(r.Select(x => (double)x.PeopleOn(d)))))}  {r.Average(x => x.Days[^1].Births):0.0}  {r.Average(x => x.Days[^1].Children):0.0}  {r.Average(x => x.OldAge):0.0}  "
        + string.Join("; ", marks.Where(d => d >= 48).Select(d => r.Where(x => x.Days.Count >= d).Select(x => x.Days[d - 1]).ToList()).Where(x => x.Count > 0).Select(x => $"{x.Average(d => d.Journeymen):0.0}/{x.Average(d => d.Masters):0.0}/{x.Average(d => d.Families):0.0}")));
}

if (options.GetValueOrDefault("race") == defs.Worgs.Race && defs.Worgs.Race.Length > 0)
    foreach (var x in results.OrderBy(x => x.Style, StringComparer.Ordinal).ThenBy(x => x.Seed)) Console.WriteLine($"  {x.Style} {x.Seed}: people {x.People}, wolves {x.Wolves}");

if (options.ContainsKey("sickness"))
    foreach (var style in styles)
    {
        var r = results.Where(x => x.Style == style.Name).ToList();
        string Each(IEnumerable<IReadOnlyDictionary<string, int>> of) { var all = of.ToList(); return string.Join(", ", all.SelectMany(x => x.Keys).Distinct().Order(StringComparer.Ordinal).Select(k => $"{k} {all.Average(x => x.GetValueOrDefault(k)):0.0}")); }
        Console.WriteLine($"{style.Name}: fell sick a game: {Each(r.Select(x => x.Sick))}; died of: {Each(r.Select(x => x.Deaths))}; starved on seeds {string.Join(", ", r.Where(x => x.Starved > 0).OrderBy(x => x.Seed).Select(x => $"{x.Seed} ({x.Starved}, {x.People} left, {x.AliveAfterHunger(3):0%})"))}");
        var h = r.Select(x => x.Health).ToList();
        Console.WriteLine($"{style.Name}: died sick {r.Average(x => x.DiedSick):0.00} a game; sick {h.Sum(x => x.SickDays) / Math.Max(1.0, h.Sum(x => x.PeopleDays)):0.0%} of the time, most at once {Median(h.Select(x => (double)x.MostSick)):0.#}; "
            + $"of it cared for {h.Sum(x => x.Cared) / Math.Max(1.0, h.Sum(x => x.SickDays)):0%}, in the sick house {h.Sum(x => x.InWard) / Math.Max(1.0, h.Sum(x => x.SickDays)):0%}; washed {h.Sum(x => x.Washed) / Math.Max(1.0, h.Sum(x => x.PeopleDays)):0%}; "
            + $"outbreaks {h.Average(x => x.Outbreaks):0.0}, their days {h.Average(x => x.OutbreakDays):0.0}; closed {h.Average(x => x.ClosedDays):0.0} days");
        Console.WriteLine($"  those who got well: " + string.Join("; ", h.SelectMany(x => x.Cases).GroupBy(x => (x.Disease, x.Treated)).OrderBy(g => g.Key.Disease, StringComparer.Ordinal).ThenBy(g => g.Key.Treated)
            .Select(g => $"{g.Key.Disease}{(g.Key.Treated ? " treated" : "")} x{g.Count()}: {g.Average(x => x.Days):0.0} days, health {g.Average(x => x.Before):0.00} to {g.Average(x => x.After):0.00}, least {g.Min(x => x.After):0.00}")));
        if (options.ContainsKey("losses")) foreach (var x in r.OrderBy(x => x.Seed)) Console.WriteLine($"  seed {x.Seed}: " + string.Join("; ", x.Health.Notes));
    }

foreach (var style in styles.Where(s => s.UnderArms > 0))
{
    var r = results.Where(x => x.Style == style.Name).OrderBy(x => x.Seed).ToList();
    var war = r.Select(x => x.War).ToList();
    Console.WriteLine($"{style.Name}: storms {war.Average(x => x.Campaigns):0.0} a game, won {war.Sum(x => x.Won) / Math.Max(1.0, war.Sum(x => x.Campaigns)):0%}, fell in them {war.Average(x => x.Dead):0.0}, "
        + $"factions ended {war.Average(x => x.Fallen):0.0} (first on day {Median(war.Where(x => x.FirstFall >= 0).Select(x => (double)x.FirstFall)):0}); "
        + $"loot {war.Average(x => x.Loot):0} coins: {war.Average(x => x.LootPerDayAway):0.0} per soldier-day away, {war.Average(x => x.LootPerSoldierDay):0.0} per soldier-day of service; made at home {war.Average(x => x.MadePerPersonDay):0.0} per person-day");
    if (options.ContainsKey("battles")) foreach (var x in r) Console.WriteLine($"  seed {x.Seed}: " + string.Join("\n    ", x.Battles));
}

foreach (var style in styles.Where(s => s.Herd || s.Yard))
{
    var r = results.Where(x => x.Style == style.Name).OrderBy(x => x.Seed).ToList();
    var herds = r.Select(x => x.Herd).ToList();
    string Kinds(IEnumerable<IReadOnlyDictionary<string, int>> of) { var all = of.ToList(); return string.Join(", ", all.SelectMany(x => x.Keys).Distinct().Order(StringComparer.Ordinal).Select(k => $"{k} {all.Average(x => x.GetValueOrDefault(k)):0.0}")); }
    Console.WriteLine($"{style.Name}: animals bought {herds.Average(x => x.Bought):0.0}, born {herds.Average(x => x.Born):0.0}, slaughtered {herds.Average(x => x.Slaughtered):0.0}; lost: {Kinds(herds.Select(x => x.Lost))}; murrains {herds.Average(x => x.Murrains):0.0}; "
        + $"pens/yards on day {string.Join("; ", marks.Select(d => herds.Where(x => x.Heads.Count >= d).Select(x => x.Heads[d - 1]).ToList()).Where(h => h.Count > 0).Select(h => $"{h.Average(x => x.Pens):0.0}/{h.Average(x => x.Yards):0.0}"))}; "
        + $"gave: {Kinds(herds.Select(x => x.Gave))}; food {herds.Average(x => x.Food):0} person-days for {herds.Average(x => x.Work):0} days of work");
    if (options.ContainsKey("losses")) foreach (var x in r) Console.WriteLine($"  seed {x.Seed}: " + string.Join("\n    ", x.Herd.Notes));
}

foreach (var (game, x) in thefts.OrderBy(x => x.Key.Style, StringComparer.Ordinal).ThenBy(x => x.Key.Seed))
    Console.WriteLine($"  {game.Style} {game.Seed}: thefts {x.Cases}, thief known {x.Known}, most hunger {x.Want:0.0} days");
if (night) Console.WriteLine($"night shifts: {nights} workshop-nights, {fires} fires");

if (options.TryGetValue("csv", out var file))
    File.WriteAllLines(file, results.OrderBy(r => r.Style, StringComparer.Ordinal).ThenBy(r => r.Seed)
        .SelectMany(r => r.Days.Select(d => $"{r.Style},{r.Seed},{d.Day},{d.Season},{d.People},{d.Starving},{d.FoodDays:0.0},{d.Grain},{d.Flour},{d.Bread},{d.Berries},{d.Firewood},{d.Wood},{d.Stone},{d.Fields},{d.FoodWorkers},{d.FreeSpace},{d.Outlook.Stored:0},{d.Outlook.Coming:0},{d.Outlook.Gathered:0},{d.Outlook.Missing:0},{d.Outlook.RunsOutIn},{d.Outlook.SowDaysLeft},{d.Children},{d.Births},{d.Journeymen},{d.Masters},{d.Families},{d.ForestDays:0},{d.DeedNames},{d.Old},{d.Nicknames},{string.Join(",", d.Evenings)}"))
        .Prepend("style,seed,day,season,people,starving,food_days,grain,flour,bread,berries,firewood,wood,stone,fields,food_workers,free_space,stored,coming,gathered,missing,runs_out_in,sow_days,children,births,journeymen,masters,families,forest_days,deed_names,old,nicknames,supper,tavern,fire,tale"));

static double Median(IEnumerable<double> values)
{
    var v = values.Order().ToList();
    return v.Count == 0 ? 0 : (v[(v.Count - 1) / 2] + v[v.Count / 2]) / 2;
}
