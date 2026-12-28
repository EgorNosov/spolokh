using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Haycocks, the haymaking day of the whole village and hay on loan (stage С5, Х3).</summary>
public class HaymakingTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly Vec2 PenPos = new(70, 60), BarnPos = new(70, 80);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Barn) Farm(string season, int cows, int settlers, int hay = 0)
    {
        var f = new EconomyFixture(settlers: settlers, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 300, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 100, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        w.AddBuilding("house", new Vec2(48, 50), 0, complete: true);
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        w.GetState(pen)!.Paused = true;
        var barn = w.AddBuilding("haybarn", BarnPos, 0, complete: true).Id;
        w.GetState(barn)!.Storage!.Add("hay", hay);
        for (var i = 0; i < cows; i++)
        {
            var l = w.Livestock;
            l.Animals[l.NextId] = new Animal(l.NextId++, "cow", Sex.Female, -90, PenPos + new Vec2(i % 4, 2)) { Pen = pen };
        }
        Season(f, season);
        return (f, barn);
    }

    private static void Season(EconomyFixture f, string id)
    {
        f.World.Creative.Season = D.Seasons.ToList().FindIndex(s => s.Id == id);
        ClimateTests.SetClimate(f.World, id);
    }

    private static void Hold(EconomyFixture f, double seconds, string season, double wet = 0, Func<bool>? until = null)
    {
        for (var i = 0; i < seconds * f.Sim.Clock.TicksPerSecond && until?.Invoke() != true; i++)
        {
            if (i % 20 == 0) { ClimateTests.SetClimate(f.World, season, "clear"); f.World.Climate.Snow = 0; }
            f.World.Climate.Wet = wet;
            f.Sim.StepOnce();
        }
    }

    private static void SetDay(EconomyFixture f, double day)
    {
        f.World.Day = (long)day;
        f.Sim.Clock.RestoreTick((long)(day * Day * f.Sim.Clock.TicksPerSecond));
    }

    private static HayCock Cock(EconomyFixture f, int amount = 10, double dry = 0)
    {
        var l = f.World.Livestock;
        var cock = new HayCock(l.NextCock++, BarnPos + new Vec2(10 + l.NextCock * 2, 0), amount) { Dry = dry };
        return l.Cocks[cock.Id] = cock;
    }

    [Fact]
    public void MownGrassDriesInCocksAndIsThenCarriedIn()
    {
        var (f, _) = Farm("summer", cows: 3, settlers: 1);
        Hold(f, 60, "summer", until: () => f.World.Livestock.Cocks.Count > 0);
        Assert.NotEmpty(f.World.Livestock.Cocks);
        Assert.Equal(0, f.Stock("hay"));
        Assert.Equal(0, f.World.Stats.TotalProduced("hay"));
        Hold(f, Day * 2, "summer");
        Assert.True(f.Stock("hay") > 0);
        Assert.InRange(f.Stock("hay"), f.World.Stats.TotalProduced("hay") - 20, f.World.Stats.TotalProduced("hay")); // some is in hands
    }

    [Fact]
    public void ACockDriesInADayOfFairWeatherAndRotsInTheWet()
    {
        var (f, _) = Farm("summer", cows: 0, settlers: 0);
        var cock = Cock(f, 20);
        Hold(f, Day * 0.5, "summer");
        Assert.InRange(cock.Dry, 0.45, 0.55);
        Hold(f, Day * 0.4, "summer");
        Hold(f, Day * 0.1, "summer", wet: 0.9);
        Assert.InRange(cock.Dry, 0.65, 0.75); // what is not made yet has to dry out again
        Hold(f, Day * 0.35, "summer");
        Assert.Equal(1, cock.Dry);
        Assert.Equal(20, cock.Amount);
        Hold(f, Day, "summer", wet: 0.9);
        Assert.InRange(cock.Amount, 15, 18);
        Assert.Equal(1, cock.Dry); // the rain runs off a cock that is made
        Hold(f, Day, "summer");
        Assert.Contains(f.World.EventLog, e => e.Text.StartsWith("Дощ зіпсував сіно"));
        Hold(f, Day * 30, "summer", wet: 0.9);
        Assert.Empty(f.World.Livestock.Cocks);
    }

    [Fact]
    public void WhatIsDryIsCarriedInAfterTheSeasonToo()
    {
        var (f, barn) = Farm("winter", cows: 0, settlers: 1);
        Cock(f, 15, dry: 1);
        Hold(f, Day, "winter", until: () => f.Stock("hay") > 0);
        Assert.Equal(15, f.World.GetState(barn)!.Storage!.Amount("hay"));
        Assert.Empty(f.World.Livestock.Cocks);
    }

    [Fact]
    public void WhatLiesDryingCountsAsMade()
    {
        var (f, barn) = Farm("summer", cows: 1, settlers: 1);
        var before = HayRules.Of(f.World);
        Cock(f, 290);
        Assert.Equal(290, HayRules.Of(f.World).Drying);
        Assert.Equal(before.Have, HayRules.Of(f.World).Have);
        Assert.Equal(0, HayRules.Of(f.World).Missing);
        Hold(f, 60, "summer");
        Assert.Single(f.World.Livestock.Cocks); // nobody mows more
        Assert.Contains("Сохне в копицях на луці: 290", HayText.Explain(f.World, HayRules.Of(f.World)));
    }

    // ----- The haymaking day -----

    [Fact]
    public void OnceASummerTheWholeVillageMowsAndSitsByTheFire()
    {
        var (f, _) = Farm("summer", cows: 8, settlers: 9);
        var w = f.World;
        w.AddBuilding("woodcutter", new Vec2(56, 75), 0, complete: true);
        w.AddToStorages("wood", 40, EconomyFixture.StorePos);
        var most = 0;
        var fire = 0;
        // The calendar has to be on the right day of the summer too.
        var start = D.SeasonStartDay(1) + D.Livestock.Toloka.FromDay;
        SetDay(f, start - 1.5);
        for (var i = 0; i < 2; i++) w.AddBuilding("house", new Vec2(36 + i * 12, 38), 0, complete: true);
        Hold(f, Day * 2.2, "summer", until: () =>
        {
            if (!TolokaRules.IsToday(w)) return false;
            most = Math.Max(most, w.Settlers.Count(s => s.Activity is SettlerActivity.Mowing or SettlerActivity.GatheringHay || s.CurrentStep is not null && s.Plan.Any(p => p.Kind is StepKind.Mow or StepKind.GatherHay)));
            fire = Math.Max(fire, w.Settlers.Count(s => s is { Activity: SettlerActivity.ByTheFire, StepStarted: true }));
            return false;
        });
        Assert.True(w.Livestock.TolokaDay >= 0, "it is called");
        Assert.Contains(w.EventLog, e => e.Text.StartsWith("Толока"));
        Assert.True(most >= 6, $"{most} mow");
        Assert.True(fire >= 3, $"{fire} by the fire");
        var day = w.Livestock.TolokaDay;
        Hold(f, Day * 3, "summer");
        Assert.Equal(day, w.Livestock.TolokaDay); // once a year
    }

    [Theory]
    [InlineData("autumn", 9, 0.0)]
    [InlineData("summer", 3, 0.0)]
    [InlineData("summer", 9, 0.9)]
    public void ItIsNotCalledOutOfSeasonByAFewOrInTheWet(string season, int settlers, double wet)
    {
        var (f, _) = Farm(season, cows: 8, settlers: settlers);
        f.World.Day = D.SeasonStartDay(1) + 5;
        f.World.Climate.Wet = wet;
        Assert.False(TolokaRules.IsDue(f.World));
    }

    // ----- Hay on loan -----

    private static (EconomyFixture F, Faction Friend) Hungry(double attitude = 40)
    {
        var (f, _) = Farm("winter", cows: 4, settlers: 1, hay: 5);
        SetDay(f, D.SeasonStartDay(D.Seasons.ToList().FindIndex(s => s.Id == "winter")) + 0.1);
        var friend = f.World.Diplomacy.Get("lypova")!;
        friend.Attitude = attitude;
        return (f, friend);
    }

    [Fact]
    public void AFriendLendsHayInWinterAndGetsItBackWithInterest()
    {
        var (f, friend) = Hungry();
        var w = f.World;
        var offer = HayLoanRules.Offer(w, friend);
        Assert.InRange(offer, 20, D.Diplomacy.Deals.HayMax);
        f.Sim.Enqueue(new BorrowHayCommand("lypova"));
        f.Sim.StepOnce();
        Assert.NotNull(friend.Hay);
        Assert.False(friend.Hay.Arrived);
        Assert.Equal(0, HayLoanRules.Offer(w, friend)); // one at a time
        Assert.Contains(FactionWords.Deals(w, friend), t => t.StartsWith("Везе вам сіно"));
        Hold(f, Day * 6, "winter", until: () => friend.Hay.Arrived);
        Assert.True(friend.Hay.Arrived);
        Assert.Equal(HayLoanRules.Debt(w, offer), friend.Hay.Owed);
        Assert.True(HayLoanRules.Owed(w) > offer);
        Assert.Equal("autumn", D.Seasons[D.SeasonIndexOfDay(friend.Hay.Due)].Id);
        Assert.NotEqual("autumn", D.Seasons[D.SeasonIndexOfDay(friend.Hay.Due + 1)].Id);

        f.Sim.Enqueue(new ReturnHayCommand("lypova"));
        w.TakeFromStorages("hay", 1000, BarnPos);
        f.Sim.StepOnce();
        Assert.NotNull(friend.Hay); // nothing to give
        w.AddToStorages("hay", 200, BarnPos);
        var before = friend.Attitude;
        f.Sim.Enqueue(new ReturnHayCommand("lypova"));
        f.Sim.StepOnce();
        Assert.Null(friend.Hay);
        Assert.True(friend.Attitude > before);
    }

    [Theory]
    [InlineData(0, "winter")]
    [InlineData(40, "summer")]
    public void NoHayForStrangersNorWhileTheGrassGrows(double attitude, string season)
    {
        var (f, friend) = Hungry(attitude);
        Season(f, season);
        f.World.Day = D.SeasonStartDay(D.Seasons.ToList().FindIndex(s => s.Id == season));
        Assert.Equal(0, HayLoanRules.Offer(f.World, friend));
        f.Sim.Enqueue(new BorrowHayCommand("lypova"));
        f.Sim.StepOnce();
        Assert.Null(friend.Hay);
    }

    [Fact]
    public void HayNotGivenBackOffendsAndStopsTheCaravans()
    {
        var (f, friend) = Hungry(60);
        var due = f.World.Day + 1;
        friend.Hay = new HayLoan { Lent = 40, Owed = 50, Arrived = true, Due = due };
        Hold(f, Day * 2.2, "winter");
        Assert.Contains(friend.Deeds, d => d.Kind == DeedKind.LoanOverdue);
        Assert.Equal(1, friend.Deeds.Count(d => d.Kind == DeedKind.LoanOverdue));
        f.World.Day = due + D.Diplomacy.Deals.NoCaravansAfter;
        Assert.True(DealRules.KeepsCaravans(f.World, friend));
        var copy = SaveFile.Load(f.World.Defs, SaveFile.Write(new Settlement.Simulation.Engine.GameSimulation(D, 3) is var sim && Lend(sim) ? sim : throw new InvalidOperationException()));
        Assert.Equal(33, copy.World.Diplomacy.Get("lypova")!.Hay!.Owed);

        static bool Lend(Settlement.Simulation.Engine.GameSimulation sim)
        {
            sim.World.Diplomacy.Get("lypova")!.Hay = new HayLoan { Lent = 30, Owed = 33, Arrived = true, Due = 40 };
            return true;
        }
    }
}
