using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Sleep, tiredness, nightmares and the stone that runs out (realism stage С4).</summary>
public class SleepTests
{
    private static EconomyFixture Village(int settlers = 2, bool house = true, DefDatabase? defs = null)
    {
        var f = new EconomyFixture(settlers, forest: false, defs: defs ?? TestData.Lossless);
        f.World.AddToStorages("bread", 100, EconomyFixture.StorePos);
        f.World.AddToStorages("firewood", 80, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        if (house) f.World.AddBuilding("house", new Vec2(40, 80), 0, complete: true);
        return f;
    }

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    /// <summary>Runs to a time of day, 0..1 with midnight at 0.</summary>
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);
    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day(f);

    [Fact]
    public void PeopleSleepAtNightAndAreUpByDay()
    {
        var f = Village();
        RunTo(f, 0.05);
        Assert.All(f.World.Settlers, s => Assert.Equal(SettlerActivity.Sleeping, s.Activity));
        Assert.All(f.World.Settlers, s => Assert.True(SleepRules.IsAsleep(s)));
        RunTo(f, 0.4);
        Assert.DoesNotContain(f.World.Settlers, SleepRules.IsAsleep);
        Assert.All(f.World.Settlers, s => Assert.Equal(1, SleepRules.WorkSpeed(f.World, s), 6));
    }

    [Fact]
    public void AGoodNightMakesUpForTheDay()
    {
        var f = Village();
        f.Run(Day(f) * 4);
        RunTo(f, 0.3);
        Assert.All(f.World.Settlers, s => Assert.True(s.Rest > 0.8, $"rest {s.Rest:0.00}"));
        Assert.Empty(SleepRules.Sleepless(f.World));
    }

    [Fact]
    public void TheHomelessLieByTheStoreAndSleepBadly()
    {
        var f = Village(house: false);
        RunTo(f, 0.05);
        Assert.All(f.World.Settlers, s => Assert.Equal(SettlerActivity.SleepingRough, s.Activity));
        Assert.All(f.World.Settlers, s => Assert.True(s.Position.DistanceTo(EconomyFixture.StorePos) < 14));
        Assert.Equal(2, f.World.Settlers.Select(s => s.Position).Distinct().Count());
        f.Run(Day(f) * 4);
        RunTo(f, 0.3);
        Assert.Equal(2, SleepRules.Sleepless(f.World).Count);
        Assert.Contains(f.World.EventLog, e => e.EventId == Chronicle.Sleepless && e.Text.Contains("без ліжка"));
        Assert.Contains("немає дому", SleepText.Of(f.World, f.World.Settlers.First(), Now(f)));
    }

    [Fact]
    public void TirednessSlowsWorkAndDarkensTheMood()
    {
        var f = Village();
        var s = f.World.Settlers.First();
        var rules = SleepRules.Settings(f.World);
        Assert.Equal(1, SleepRules.WorkSpeed(f.World, s), 6);
        s.Rest = 0;
        Assert.Equal(rules.TiredWork, SleepRules.WorkSpeed(f.World, s), 6);
        Assert.Equal(rules.TiredMood, SleepRules.MoodLoss(f.World, s), 6);
        s.Rest = rules.TiredBelow / 2;
        Assert.InRange(SleepRules.WorkSpeed(f.World, s), rules.TiredWork + 0.01, 0.99);
        Assert.Contains("Не висипається", SleepText.Of(f.World, s, Now(f)));
    }

    [Fact]
    public void TheExhaustedFallAsleepByDay()
    {
        var f = Village();
        f.Run(20);
        var s = f.World.Settlers.First();
        s.Rest = 0;
        f.RunUntil(() => SleepRules.IsAsleep(s), 90);
        Assert.InRange(Hour(f), 0.3, 0.7);
        f.RunUntil(() => !SleepRules.IsAsleep(s), Day(f)); // and gets up once it has slept enough
        Assert.True(s.Rest >= SleepRules.Settings(f.World).GetsUp);
    }

    [Fact]
    public void ThirstWakesOneUp()
    {
        var f = Village();
        RunTo(f, 0.97);
        var s = f.World.Settlers.First();
        Assert.True(SleepRules.IsAsleep(s));
        s.Needs[f.World.Defs.NeedIndex("water")] = 0.05;
        f.RunUntil(() => s.Needs[f.World.Defs.NeedIndex("water")] > 0.5, 80);
        f.RunUntil(() => SleepRules.IsAsleep(s), 40); // and back to bed
    }

    /// <summary>The cold with no firewood left woke the exhausted every few seconds, and they walked about for days.</summary>
    [Fact]
    public void AWantThatNothingCanHelpDoesNotWakeTheExhausted()
    {
        var f = Village();
        f.World.TakeFromStorages("firewood", f.Stock("firewood"), EconomyFixture.StorePos);
        f.World.TakeFromStorages("wood", f.Stock("wood"), EconomyFixture.StorePos);
        f.Run(20);
        var s = f.World.Settlers.First();
        (s.Rest, s.Needs[f.World.Defs.NeedIndex("warmth")]) = (0, 0);
        f.RunUntil(() => SleepRules.IsAsleep(s), 90);
        f.RunUntil(() => s.Rest > 0.4, 90);
        Assert.True(SleepRules.IsAsleep(s));
    }

    [Fact]
    public void TheWoundedLieInsteadOfGoingToTheTavern()
    {
        var f = Village();
        f.World.AddBuilding("tavern", new Vec2(70, 60), 0, complete: true);
        f.Run(20);
        var s = f.World.Settlers.First();
        s.Wound = new Wound { DaysLeft = 9 };
        Assert.True(WoundRules.IsBedridden(f.World, s));
        var (leisure, water) = (f.World.Defs.NeedIndex("leisure"), f.World.Defs.NeedIndex("water"));
        (s.Needs[leisure], s.Needs[water]) = (0, 1);
        f.RunUntil(() => s.Activity == SettlerActivity.Recovering, 60);
        f.Run(20);
        Assert.Equal(SettlerActivity.Recovering, s.Activity);
        Assert.Equal(0, s.Needs[leisure]);
        Assert.True(SleepRules.NeedDecay(f.World, s, "water") < 1);
    }

    [Fact]
    public void ColdGriefAndNightmaresSpoilSleep()
    {
        var f = Village();
        var s = f.World.Settlers.First();
        f.Run(30);
        s.Needs[f.World.Defs.NeedIndex("warmth")] = 1;
        var good = SleepRules.Quality(f.World, s, Now(f));
        Assert.Equal(1, good);
        s.BadDreamsUntil = Now(f) + 2;
        var dreams = SleepRules.Quality(f.World, s, Now(f));
        Assert.True(dreams < good);
        Assert.Contains("кошмари", SleepText.Of(f.World, s, Now(f)));
        s.Needs[f.World.Defs.NeedIndex("warmth")] = 0;
        Assert.True(SleepRules.Quality(f.World, s, Now(f)) < dreams);
        (s.BadDreamsUntil, s.Grief) = (0, 3);
        Assert.True(SleepRules.HasNightmares(f.World, s, Now(f)));
    }

    [Fact]
    public void ADayInHidingGivesSomePeopleNightmares()
    {
        var defs = TestData.With(d => d with { Population = d.Population with { Sleep = d.Population.Sleep with { NightmareChance = 1 } } });
        var f = Village(defs: defs);
        f.Run(5);
        f.World.AddEnemy("bandit", 1, f.World.Settlers.First().Position + new Vec2(14, 0));
        f.RunUntil(() => f.World.Settlers.Any(s => s.BadDreamsUntil > Now(f)), 40);
    }

    [Fact]
    public void AMealLastsLongerThroughTheNightAndTheOutlookKnowsIt()
    {
        var f = Village();
        var (food, s) = (f.World.Defs.NeedIndex("food"), f.World.Settlers.First());
        f.World.TakeFromStorages("bread", f.Stock("bread"), EconomyFixture.StorePos); // nobody eats while it is measured
        RunTo(f, 0.32);
        s.Needs[food] = 1;
        f.Run(Day(f) * 0.98);
        var eaten = 1 - s.Needs[food];
        Assert.True(eaten < f.World.Defs.Needs[food].DecayPerDay * 0.93, $"{eaten}");
        Assert.InRange(eaten / f.World.Defs.NeedPerDay("food"), 0.9, 1.1);
    }

    [Fact]
    public void TheHoursFollowTheSunWithinBounds()
    {
        var f = Village(0);
        var rules = SleepRules.Settings(f.World);
        var nights = new List<double>();
        foreach (var season in f.World.Defs.Seasons)
        {
            ClimateTests.SetClimate(f.World, season.Id);
            var (bed, wake) = SleepRules.Hours(f.World, f.Sim.GameSeconds);
            Assert.InRange(bed, rules.Bed[0], rules.Bed[1]);
            Assert.InRange(wake, rules.Wake[0], rules.Wake[1]);
            nights.Add(1 - bed + wake);
        }
        Assert.All(nights, n => Assert.InRange(n, 0.2, 0.35));
    }

    [Fact]
    public void SleepIsSaved()
    {
        var sim = new GameSimulation(TestData.Defs, 5);
        var w = sim.World;
        while (w.DayPosition(sim.GameSeconds) > 0.05) sim.StepOnce();
        var s = w.Settlers.First();
        Assert.Contains(w.Settlers, SleepRules.IsAsleep);
        s.BadDreamsUntil = 7.5;
        w.StoneWarned = true;
        var loaded = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        var t = loaded.World.GetSettler(s.Id)!;
        Assert.Equal((s.Rest, s.BadDreamsUntil, s.Activity), (t.Rest, t.BadDreamsUntil, t.Activity));
        Assert.True(loaded.World.StoneWarned);
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); loaded.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(loaded)));
    }

    [Fact]
    public void ThePlayerIsWarnedWhenTheStoneRunsOut()
    {
        var f = Village(0);
        Assert.Null(ForestRules.StoneOf(f.World)); // no quarry, nothing to warn of
        f.World.AddBuilding("quarry", new Vec2(70, 60), 0, complete: true);
        Assert.Equal(0, ForestRules.StoneRunsOutIn(f.World));
        f.Run(Day(f) * 2.1);
        var told = Assert.Single(f.World.EventLog, e => e.EventId == Chronicle.StoneEnds); // once
        Assert.Contains("нову каменоломню", told.Text);
        Assert.DoesNotContain(f.World.EventLog, e => e.EventId == Chronicle.ForestEnds);
    }
}
