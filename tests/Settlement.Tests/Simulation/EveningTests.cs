using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;
using Settlement.Simulation.Climate;

namespace Settlement.Tests.Simulation;

/// <summary>Evenings: supper, the tavern, the bonfire and tales (realism stage С4).</summary>
public class EveningTests
{
    private static readonly Vec2 HousePos = new(40, 80);

    /// <summary>Bread, a well and houses; people of the given ages stand by the store.</summary>
    private static EconomyFixture Village(int firewood = 200, bool tavern = false, int houses = 1, DefDatabase? defs = null, params int[] ages)
    {
        var f = new EconomyFixture(0, forest: false, defs: defs ?? TestData.Lossless);
        f.World.AddToStorages("bread", 100, EconomyFixture.StorePos);
        if (firewood > 0) f.World.AddToStorages("firewood", firewood, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        for (var i = 0; i < houses; i++) f.World.AddBuilding("house", HousePos - new Vec2(i * 14, 0), 0, complete: true);
        if (tavern) f.World.AddBuilding("tavern", new Vec2(56, 60), 0, complete: true);
        foreach (var age in ages) f.World.AddSettler("human", new Vec2(40, 68), null, [age, age]);
        return f;
    }

    private static DefDatabase Rules(Func<EveningSettings, EveningSettings> change) => TestData.With(s => s with
    {
        Resources = [.. s.Resources.Select(r => r with { SpoilPerDay = 0 })],
        Population = s.Population with { Evening = change(s.Population.Evening) },
    });

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day(f);
    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);
    private static double Leisure(EconomyFixture f, Settler s) => s.Needs[f.World.Defs.NeedIndex("leisure")];
    private static void Hold(EconomyFixture f, string weather)
    {
        f.World.Climate.Next = null;
        f.World.Climate.Hold(new WeatherSpell(f.World.Defs.Weather.ToList().FindIndex(x => x.Id == weather), 1, 0, 0.1));
    }
    private static void Please(EconomyFixture f, double leisure)
    {
        foreach (var s in f.World.Settlers) s.Needs[f.World.Defs.NeedIndex("leisure")] = leisure;
    }

    /// <summary>Runs through the evening and tells who did what.</summary>
    private static HashSet<SettlerActivity> Watch(EconomyFixture f)
    {
        var seen = new HashSet<SettlerActivity>();
        f.RunUntil(() =>
        {
            foreach (var s in f.World.Settlers.Where(s => s.CurrentStep is { Kind: StepKind.SpendEvening })) seen.Add(s.Activity);
            return Hour(f) > 0.95;
        }, Day(f) * 1.1);
        return seen;
    }

    [Fact]
    public void AfterWorkTheHouseholdHasSupperTogether()
    {
        var f = Village(ages: [30, 30]);
        RunTo(f, 0.7);
        Please(f, 1);
        foreach (var s in f.World.Settlers) s.Needs[f.World.Defs.NeedIndex("food")] = 0.5;
        var bread = f.World.StockTotal("bread");
        Assert.Contains(SettlerActivity.HavingSupper, Watch(f));
        Assert.Equal(bread - 2, f.World.StockTotal("bread")); // a loaf each, taken home
        Assert.All(f.World.Settlers, s => Assert.Equal(EveningKind.Supper, s.Evening));
        Assert.All(f.World.Settlers, s => Assert.Equal(f.World.Defs.Population.Evening.Mood["supper"], EveningRules.Mood(f.World, s, Now(f)), 6));
        Assert.Contains("вечеря в колі своїх", EveningText.Of(f.World, f.World.Settlers.First(), Now(f)));
        Assert.Equal(0, EveningRules.Mood(f.World, f.World.Settlers.First(), Now(f) + 1));
        Assert.All(f.World.Settlers, s => Assert.Empty(s.Reservations));
    }

    [Fact]
    public void WhoeverIsStillOnTheWayToWorkAtSunsetTurnsBack()
    {
        var f = new EconomyFixture(1, defs: TestData.Lossless);
        f.World.AddToStorages("bread", 100, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        f.World.AddBuilding("house", HousePos, 0, complete: true);
        f.World.AddBuilding("woodcutter", EconomyFixture.WoodcutterPos, 0, complete: true);
        var s = f.World.Settlers.Single();
        f.RunUntil(() => s.Workplace is not null, 60);
        RunTo(f, 0.6);
        f.RunUntil(() => EveningRules.IsEvening(f.World, s, f.Sim.GameSeconds) || s is { Activity: SettlerActivity.GoingToWork, HasCargo: false } && Hour(f) > 0.7, Day(f) * 0.3);
        for (var i = 0; i < 400 && !EveningRules.IsEvening(f.World, s, f.Sim.GameSeconds); i++) f.Sim.StepOnce();
        f.RunUntil(() =>
        {
            if (EveningRules.IsEvening(f.World, s, f.Sim.GameSeconds) && s.StepStarted) Assert.False(s is { Activity: SettlerActivity.GoingToWork, HasCargo: false }, $"{Hour(f)}");
            return Hour(f) > 0.88;
        }, Day(f) * 0.3);
        Assert.Empty(s.Reservations.Where(r => r.Kind == ReservationKind.Deposit));
    }

    [Fact]
    public void AloneAtHomeIsNoCompany()
    {
        var f = Village(ages: [30]);
        RunTo(f, 0.7);
        Please(f, 1);
        Assert.Contains(SettlerActivity.HavingSupper, Watch(f));
        Assert.Null(f.World.Settlers.Single().Evening);
    }

    [Fact]
    public void WhoeverMissesCompanyGoesToTheTavernInTheEveningAndNotByDay()
    {
        var f = Village(tavern: true, defs: Rules(e => e with { FireWood = 0 }), ages: [30, 30]);
        RunTo(f, 0.5);
        Please(f, 0.35); // below the old threshold of the day, above the new one
        f.Run(Day(f) * 0.1);
        Assert.DoesNotContain(f.World.Settlers, s => s.Plan.Any(p => p.Kind == StepKind.Visit && p.Need == "leisure"));
        Assert.Contains(SettlerActivity.AtTheTavern, Watch(f));
        Assert.All(f.World.Settlers, s => Assert.Equal(EveningKind.Tavern, s.Evening));
        Assert.All(f.World.Settlers, s => Assert.InRange(Leisure(f, s), 0.7, 0.95)); // the ale counts once a day
    }

    [Fact]
    public void ABonfireTakesWoodAndGathersPeople()
    {
        var f = Village(ages: [30, 30, 30, 30]);
        RunTo(f, 0.7);
        Please(f, 0.3);
        Hold(f, "clear");
        f.RunUntil(() => f.World.EveningFire is { Lit: true }, Day(f) * 0.3);
        Assert.True(f.World.Stats.ConsumedToday["firewood"] >= f.World.Defs.Population.Evening.FireWood);
        var place = f.World.EveningFire!.Place;
        f.RunUntil(() => f.World.Settlers.Count(s => EveningRules.IsAt(s, SettlerActivity.ByTheFire)) >= 3, Day(f) * 0.1);
        var around = f.World.Settlers.Where(s => EveningRules.IsAt(s, SettlerActivity.ByTheFire)).ToList();
        Assert.All(around, s => Assert.InRange(s.Position.DistanceTo(place), 0.5, 4));
        Assert.Equal(around.Count, around.Select(s => s.Position).Distinct().Count());
        RunTo(f, 0.99);
        Assert.Null(f.World.EveningFire);
        Assert.True(f.World.Settlers.Count(s => s.Evening == EveningKind.Fire) >= 3);
    }

    [Fact]
    public void NoBonfireWhenWoodIsShortOrTheWeatherIsBad()
    {
        var f = Village(firewood: 6, ages: [30, 30, 30, 30]);
        Hold(f, "clear");
        Assert.False(EveningRules.MayBurn(f.World));
        f.World.AddToStorages("firewood", 100, EconomyFixture.StorePos);
        Assert.True(EveningRules.MayBurn(f.World));
        Hold(f, "rain");
        Assert.False(EveningRules.MayBurn(f.World));
        // And rain puts out the one that burns.
        f.World.EveningFire = new EveningFire(new Vec2(50, 66), f.World.Day + 1, true);
        f.Run(1);
        Assert.Null(f.World.EveningFire);
    }

    [Fact]
    public void TheOldTellTalesAndTheChildLearnsFaster()
    {
        var f = Village(defs: Rules(e => e with { FireWood = 0 }), houses: 2, ages: [65, 6, 30]);
        var child = f.World.Settlers.Single(s => FamilyRules.IsChild(f.World, s));
        var old = f.World.Settlers.Single(s => AgeRules.IsOld(f.World, s));
        Assert.Equal(1, EveningRules.Learning(f.World, child, Now(f)));
        RunTo(f, 0.7);
        var seen = Watch(f);
        Assert.Contains(SettlerActivity.TellingTales, seen);
        Assert.Contains(SettlerActivity.ListeningToTales, seen);
        Assert.Equal(EveningKind.Tale, child.Evening);
        Assert.Equal(EveningKind.Tale, old.Evening);
        Assert.Equal(f.World.Defs.Population.Evening.TaleLearning, EveningRules.Learning(f.World, child, Now(f)));
        Assert.Contains("казка від старих", EveningText.Of(f.World, child, Now(f)));
        Assert.Contains("уроки +30%", EveningText.Of(f.World, child, Now(f)));
        Assert.DoesNotContain("уроки", EveningText.Of(f.World, old, Now(f)));
        Assert.Contains("з казками 2", EveningText.Count(f.World, Now(f)));
        Assert.Equal(1, EveningRules.Learning(f.World, child, Now(f) + 1));
    }

    [Fact]
    public void AnOldOneAtTableBeginsATaleOnceAChildComesNear()
    {
        var f = Village(defs: Rules(e => e with { FireWood = 0 }), houses: 2, ages: [65]);
        var old = f.World.Settlers.Single();
        RunTo(f, 0.7);
        Please(f, 1);
        f.RunUntil(() => EveningRules.IsAt(old, SettlerActivity.HavingSupper), Day(f) * 0.2);
        f.World.AddSettler("human", new Vec2(40, 90), null, [6, 6]);
        f.RunUntil(() => old.Evening == EveningKind.Tale, Day(f) * 0.1);
    }

    [Fact]
    public void TheBonfireStandsClearOfWalls()
    {
        var f = Village(houses: 3, tavern: true, ages: [30]);
        var place = EveningRules.FirePlace(f.World)!.Value;
        for (var i = 0; i < 16; i++)
            for (var far = 0.0; far <= 6; far += 1)
                Assert.Null(f.World.FindBuildingAt(place + new Vec2(Math.Cos(i * Math.PI / 8), Math.Sin(i * Math.PI / 8)) * far));
    }

    [Fact]
    public void ByTheBonfireChildrenHearTalesToo()
    {
        var f = Village(ages: [65, 6, 8, 30, 30, 30]);
        RunTo(f, 0.7);
        Please(f, 0.3);
        Hold(f, "clear");
        f.RunUntil(() => new[] { SettlerActivity.TellingTales, SettlerActivity.ListeningToTales }
            .All(a => f.World.Settlers.Any(s => EveningRules.IsAt(s, a) && s.CurrentStep!.Building is null)), Day(f) * 0.25);
    }

    [Fact]
    public void AMourningOrSickOneStaysHome()
    {
        var f = Village(tavern: true, ages: [30, 30]);
        var s = f.World.Settlers.First();
        s.Grief = 5;
        Assert.False(EveningRules.GoesOut(s));
        RunTo(f, 0.7);
        Please(f, 0.3);
        f.RunUntil(() =>
        {
            Assert.DoesNotContain(s.Plan, p => p.Activity is SettlerActivity.AtTheTavern or SettlerActivity.ByTheFire);
            return Hour(f) > 0.95;
        }, Day(f));
    }

    [Fact]
    public void WinterEveningsAreLongerThanSummerOnes()
    {
        var f = Village(ages: [30]);
        double At(string season)
        {
            f.World.Creative.Season = f.World.Defs.Seasons.ToList().FindIndex(x => x.Id == season);
            return EveningRules.Begins(f.World, f.Sim.GameSeconds);
        }
        Assert.Equal(f.World.Defs.Population.Evening.From[0], At("winter"), 6);
        Assert.Equal(f.World.Defs.Population.Evening.From[1], At("summer"), 6);
    }

    [Fact]
    public void AnEveningSurvivesSavingAndRunsTheSame()
    {
        var sim = new GameSimulation(TestData.Defs, 5);
        var w = sim.World;
        for (var i = 0; i < 200_000 && !w.Settlers.Any(s => s.Evening is not null); i++) sim.StepOnce();
        w.EveningFire = new EveningFire(w.Map.StartPosition, w.Day + 0.9, true);
        w.Settlers.First().TavernDay = w.Day;
        var copy = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        Assert.Equal(w.EveningFire, copy.World.EveningFire);
        Assert.Contains(copy.World.Settlers, s => s.Evening is not null);
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }

    [Fact]
    public void WrongNumbersAreRefused()
    {
        var e = Assert.ThrowsAny<Exception>(() => Rules(x => x with { From = [0.7, 0.95] }));
        Assert.Contains("evening.from", e.Message);
        e = Assert.ThrowsAny<Exception>(() => Rules(x => x with { Mood = new() { ["dance"] = 0.1 } }));
        Assert.Contains("unknown kind 'dance'", e.Message);
        Assert.ThrowsAny<Exception>(() => Rules(x => x with { TaleLearning = 0.5 }));
    }
}
