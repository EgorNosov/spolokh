using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The night watch: who sees what in the dark, the bell, thieves, fires and soldiers' turns (realism stage С4).</summary>
public class WatchTests
{
    private static readonly Vec2 BellPos = new(60, 76);

    /// <summary>Bread, water, warmth and two houses; the store with its goods is 30 m from the map's western edge.</summary>
    private static EconomyFixture Village(bool belfry = false, params int[] ages)
    {
        var f = new EconomyFixture(0, forest: false, defs: TestData.Lossless);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        f.World.AddToStorages("firewood", 60, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        f.World.AddBuilding("house", new Vec2(40, 82), 0, complete: true);
        f.World.AddBuilding("house", new Vec2(26, 82), 0, complete: true);
        if (belfry) f.World.AddBuilding("belfry", BellPos, 0, complete: true);
        foreach (var age in ages) f.World.AddSettler("human", new Vec2(40, 70), null, [age, age]);
        return f;
    }

    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);
    private static Raid Come(EconomyFixture f, string enemy, Vec2 at, int count = 1, string id = "wolves") =>
        f.World.StartRaid(id, enemy, at, count, f.Sim.GameSeconds, quiet: true);
    private static bool Logged(EconomyFixture f, string text) => f.World.EventLog.Any(e => e.Text.Contains(text));
    private static Settler[] People(EconomyFixture f) => [.. f.World.Settlers];

    [Fact]
    public void ByDayEverythingIsSeenAtOnce()
    {
        var f = Village(ages: [30]);
        RunTo(f, 0.5);
        Assert.False(f.World.Night);
        Assert.False(Come(f, "thief", new Vec2(5, 60)).Unseen);
    }

    [Fact]
    public void TheWatchSleepsByDayAndKeepsWatchByNight()
    {
        var f = Village(true, 60, 30, 30);
        RunTo(f, 0.5);
        var bell = f.World.Buildings.First(b => b.DefId == "belfry");
        Assert.Equal(2, f.World.GetState(bell.Id)!.Workers.Count);
        var old = People(f)[0];
        Assert.Equal(bell.Id, old.Workplace); // the old go there first
        var walker = People(f).First(s => s != old && s.Workplace == bell.Id);
        RunTo(f, 0.97);
        Assert.True(f.World.Night);
        Assert.All(new[] { old, walker }, s => Assert.True(WatchRules.IsOnWatch(f.World, s)));
        Assert.True(WatchRules.IsManned(f.World, bell.Id));
        Assert.True(WatchRules.IsRinger(f.World, old));
        Assert.True(WatchRules.HasTorch(f.World, walker));
        Assert.False(EveningRules.IsEvening(f.World, walker, f.Sim.GameSeconds));
        Assert.Contains(old.Name, WatchText.Of(f.World, bell.Id));
        Assert.Contains("Нічна сторожа", WatchText.Of(f.World, walker));
        var places = new HashSet<(int, int)>();
        f.RunUntil(() => { if (walker.Activity == SettlerActivity.Patrolling) places.Add(((int)walker.Position.X / 8, (int)walker.Position.Y / 8)); return !f.World.Night; }, Day(f));
        Assert.True(places.Count >= 3, $"{places.Count}"); // goes round
        RunTo(f, 0.35);
        Assert.All(new[] { old, walker }, s => Assert.True(SleepRules.IsAsleep(s), $"{s.Activity}"));
        RunTo(f, 0.7);
        Assert.All(new[] { old, walker }, s => Assert.True(s.Rest > 0.6 && !SleepRules.IsAsleep(s), $"{s.Rest:0.00} {s.Activity}"));
        Assert.DoesNotContain(SleepRules.Sleepless(f.World), s => WatchRules.Keeps(f.World, s));
    }

    [Fact]
    public void WithoutAWatchAThiefTakesWhatItWantsAndIsNotSeen()
    {
        var f = Village(ages: [30, 30]);
        RunTo(f, 0.95);
        var wood = f.World.StockTotal("wood");
        var raid = Come(f, "thief", new Vec2(10, 60), id: "theft");
        Assert.True(raid.Unseen);
        f.RunUntil(() => f.World.Raids.Count == 0, Day(f) * 0.5);
        Assert.True(f.World.StockTotal("wood") < wood);
        Assert.True(Logged(f, "ніхто його не бачив"));
        Assert.True(Logged(f, "призначте сторожу"));
        Assert.False(Logged(f, "Злодій у селі"));
    }

    [Fact]
    public void TheWatchScaresAThiefOffAndNothingIsLost()
    {
        var f = Village(true, 60, 30, 30);
        RunTo(f, 0.95);
        var wood = f.World.StockTotal("wood");
        Come(f, "thief", new Vec2(10, 60), id: "theft");
        f.RunUntil(() => f.World.Raids.Count == 0, Day(f) * 0.5);
        Assert.True(Logged(f, "Помітила сторожа"));
        Assert.Equal(wood, f.World.StockTotal("wood"));
    }

    [Fact]
    public void ByNightTheBellTollsOnlyWithSomebodyByIt()
    {
        foreach (var watch in new[] { false, true })
        {
            var f = Village(true, 60, 30, 30);
            var bell = f.World.Buildings.First(b => b.DefId == "belfry");
            if (!watch) f.World.GetState(bell.Id)!.WorkerLimit = 0;
            RunTo(f, 0.95);
            var raid = Come(f, "bandit", BellPos + new Vec2(42, 0), 2, "bandits");
            var asleep = People(f).Where(SleepRules.IsAsleep).ToList();
            Assert.NotEmpty(asleep);
            f.Run(3);
            Assert.Equal(watch, AlarmRules.Tolls(f.World, bell.Id));
            Assert.Equal(!watch, raid.Unseen);
            Assert.All(asleep, s => Assert.Equal(watch, !SleepRules.IsAsleep(s)));
            if (watch) Assert.True(WatchRules.IsManned(f.World, bell.Id)); // the watch stays by the bell
        }
    }

    [Fact]
    public void BeastsProwlAboutSleepingHousesAndShunATorch()
    {
        var f = Village(ages: [30, 30]);
        RunTo(f, 0.95);
        Assert.All(People(f), s => Assert.True(s.Sheltered));
        var raid = Come(f, "wolf", new Vec2(90, 82), 2);
        f.Run(15);
        Assert.Equal(2, f.World.EnemyCount); // they do not go away while the dark lasts
        Assert.All(People(f), s => Assert.Equal(1, s.Health, 2));

        var g = Village(true, 30, 30, 30);
        RunTo(g, 0.95);
        var walker = People(g).First(s => WatchRules.HasTorch(g.World, s));
        Assert.Null(AlarmRules.Prey(g.World, [walker], new Vec2(90, 82)));
    }

    [Fact]
    public void AtDawnEverythingComesToLight()
    {
        var f = Village(ages: [30, 30]);
        RunTo(f, 0.1);
        var raid = Come(f, "bandit", new Vec2(110, 110), 1, "bandits");
        foreach (var id in raid.Members) f.World.GetEnemy(id)!.Hp = 1000;
        Assert.True(raid.Unseen);
        f.RunUntil(() => !f.World.Night, Day(f) * 0.5);
        f.Run(1);
        Assert.False(raid.Unseen);
    }

    [Fact]
    public void AFireByNightIsNoticedLateWithoutAWatch()
    {
        double Noticed(bool watch)
        {
            var f = Village(true, 60, 30, 30);
            if (!watch) f.World.GetState(f.World.Buildings.First(b => b.DefId == "belfry").Id)!.WorkerLimit = 0;
            RunTo(f, 0.95);
            f.World.Climate.Next = null; // no rain to put it out
            f.World.Climate.Hold(new Settlement.Simulation.Climate.WeatherSpell(f.World.Defs.Weather.ToList().FindIndex(x => x.Id == "clear"), 1, 0, 0.1));
            Assert.True(f.World.Ignite(f.Store));
            Assert.True(f.World.GetState(f.Store)!.FireUnseen);
            f.RunUntil(() => !f.World.GetState(f.Store)!.FireUnseen, 100);
            Assert.True(Logged(f, "Уночі пожежа"));
            return f.World.GetState(f.Store)!.Fire;
        }
        Assert.True(Noticed(true) < 0.15);
        Assert.True(Noticed(false) > 0.35);
    }

    [Fact]
    public void SoldiersAtAPostSleepByTurns()
    {
        var f = Village(ages: [30, 30, 30, 30]);
        var barracks = f.World.AddBuilding("barracks", new Vec2(80, 60), 0, complete: true);
        f.World.AddToStorages("weapons", 10, EconomyFixture.StorePos);
        foreach (var _ in People(f)) f.Sim.Enqueue(new Settlement.Simulation.Commands.TrainSoldierCommand(barracks.Id, "infantry"));
        f.Run(1);
        var squad = f.World.Squads.Values.First();
        var n = squad.Members.Count;
        Assert.True(n >= 2);
        f.Sim.Enqueue(new Settlement.Simulation.Commands.SquadOrderCommand(squad.Id, OrderKind.Guard, new Vec2(70, 90)));
        var most = 0;
        var least = 1.0;
        for (var i = 0; i < 90; i++)
        {
            f.Run(10);
            foreach (var s in People(f)) for (var k = 0; k < s.Needs.Length; k++) s.Needs[k] = 1;
            most = Math.Max(most, squad.Members.Count(id => f.World.GetSettler(id)!.Soldier!.Resting));
            least = Math.Min(least, squad.Members.Min(id => f.World.GetSettler(id)!.Rest));
        }
        Assert.InRange(most, 1, n / 2);
        Assert.True(least > 0.15, $"{least:0.00}");
    }

    [Fact]
    public void TheSleeplessStrikeWeaker()
    {
        var f = Village(ages: [30]);
        var s = People(f)[0];
        var fresh = f.World.AttackOf(s);
        s.Rest = 0;
        Assert.Equal(fresh * f.World.Defs.Population.Sleep.TiredFight, f.World.AttackOf(s), 6);
    }

    [Fact]
    public void TheSecretsOfTheNightAreSaved()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, 5);
        var w = sim.World;
        while (w.DayPosition(sim.GameSeconds) < 0.95) sim.StepOnce();
        var start = w.Map.StartPosition;
        w.StartRaid("wolves", "wolf", start + new Vec2(60, 0), 2, sim.GameSeconds, quiet: true);
        var store = w.Buildings.First(b => w.Defs.Building(b.DefId).Flammable).Id;
        Assert.True(w.Ignite(store));
        (w.NightEvent, w.NightEventAt) = ("wolves", 0.99);
        var copy = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        Assert.True(copy.World.Night);
        Assert.True(copy.World.Raids[0].Unseen);
        Assert.True(copy.World.GetState(store)!.FireUnseen);
        Assert.Equal(("wolves", 0.99), (copy.World.NightEvent, copy.World.NightEventAt));
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }
}
