using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Cows, sheep, their grass and the wandering herder (stage С5, Х1).</summary>
public class LivestockTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly Vec2 PenPos = new(70, 60);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Pen) Farm(int cows = 2, int bulls = 0, int sheep = 0, int settlers = 1, double age = 60)
    {
        var f = new EconomyFixture(settlers: settlers, wood: 0, stone: 0, forest: false);
        f.World.AddToStorages("bread", 200, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        if (settlers > 0) f.World.AddBuilding("house", new Vec2(48, 50), 0, complete: true);
        var pen = f.World.AddBuilding("pen", PenPos, 0, complete: true).Id;
        for (var i = 0; i < cows; i++) Add(f, "cow", Sex.Female, pen, age);
        for (var i = 0; i < bulls; i++) Add(f, "cow", Sex.Male, pen, age);
        for (var i = 0; i < sheep; i++) Add(f, "sheep", Sex.Female, pen, age);
        return (f, pen);
    }

    private static Animal Add(EconomyFixture f, string kind, Sex sex, BuildingId? pen, double age, Vec2? at = null)
    {
        var l = f.World.Livestock;
        var a = new Animal(l.NextId++, kind, sex, f.Sim.GameSeconds / Day - age, at ?? PenPos) { Pen = pen, StraysSince = f.Sim.GameSeconds / Day };
        l.Animals[a.Id] = a;
        return a;
    }

    private static bool InPen(EconomyFixture f, BuildingId pen, Animal a) => f.World.GetBuilding(pen)!.Footprint.Contains(a.Position);
    private static IEnumerable<Animal> Herd(EconomyFixture f) => f.World.Livestock.Animals.Values;
    private static double Grass(EconomyFixture f) => f.World.Livestock.Grass.Sum();

    [Fact]
    public void ByDayTheHerdGrazesByItsHerderAndByNightItLiesInThePen()
    {
        var (f, pen) = Farm(cows: 3, sheep: 2);
        foreach (var a in Herd(f)) a.Satiety = 0.4;
        f.RunUntil(() => Herd(f).All(a => !InPen(f, pen, a) && a.Position.DistanceTo(f.World.Settlers.Single().Position) < 14 && a.Activity == AnimalActivity.Grazing || a.Satiety > 0.9), 150);
        var herder = f.World.Settlers.Single();
        Assert.Equal(SettlerActivity.Herding, herder.Activity);
        Assert.All(Herd(f), a => Assert.InRange(a.Position.DistanceTo(herder.Position), 0, 25));
        var full = f.World.Livestock.Room.Sum();
        f.Run(60);
        Assert.True(Grass(f) < full, "they eat the grass");
        Assert.All(Herd(f), a => Assert.True(a.Satiety > 0.5, $"{a.Kind} {a.Satiety:0.00}"));
        f.RunUntil(() => f.World.Night, Day);
        f.RunUntil(() => Herd(f).All(a => a.Activity == AnimalActivity.Lying), 60, fail: false); // the last ones turn round a while
        Assert.All(Herd(f), a => Assert.True(InPen(f, pen, a) && a.Activity == AnimalActivity.Lying, $"{a.Kind} {a.Activity} {a.Position}"));
    }

    [Fact]
    public void WithoutAHerderTheyStayInThePenAndStarve()
    {
        var (f, pen) = Farm(cows: 2, settlers: 0);
        var end = D.Animal("cow").HungerDays + D.Livestock.StarveDays;
        f.Run(Day * (end - 1));
        Assert.Equal(2, Herd(f).Count());
        Assert.All(Herd(f), a => Assert.True(InPen(f, pen, a) && a.Health < 0.5));
        Assert.Contains(f.World.EventLog, e => e.EventId == Chronicle.HungryHerd && e.Text.Contains("пастух"));
        f.Run(Day * 2);
        Assert.Empty(Herd(f));
        Assert.Contains(f.World.EventLog, e => e.EventId == "animal_lost:hunger" && e.Count == 2);
    }

    [Fact]
    public void AHerdedHerdLivesAndFeedsItself()
    {
        var (f, _) = Farm(cows: 4, sheep: 4);
        f.Run(Day * 8);
        Assert.Equal(8, Herd(f).Count());
        Assert.All(Herd(f), a => Assert.True(a.Satiety > 0.2 && a.Health > 0.95, $"{a.Kind}: {a.Satiety:0.00} {a.Health:0.00}"));
    }

    [Fact]
    public void GrassGrowsBackSlowlyAndNotInWinterNorUnderHouses()
    {
        var (f, pen) = Farm(cows: 0, settlers: 0);
        f.Run(1);
        var w = f.World;
        Assert.Equal(0, HerdRules.ShareAt(w, HerdRules.SquareAt(w, PenPos)));
        var l = w.Livestock;
        var square = HerdRules.SquareAt(w, new Vec2(100, 100));
        l.Grass[square] = 0;
        ClimateTests.SetClimate(w, "winter");
        for (var i = 0; i < 10; i++) HerdRules.GrowGrass(w);
        Assert.Equal(0, l.Grass[square]);
        ClimateTests.SetClimate(w, "summer");
        for (var i = 0; i < 6; i++) HerdRules.GrowGrass(w);
        Assert.InRange(HerdRules.ShareAt(w, square), 0.05, 0.6);
        for (var i = 0; i < 60; i++) HerdRules.GrowGrass(w);
        Assert.InRange(HerdRules.ShareAt(w, square), 0.95, 1);
        Assert.Equal(0, HerdRules.Bite(w, PenPos, 1));
    }

    [Fact]
    public void TooManyHeadsGrazeTheMeadowsBare()
    {
        // The rule of thumb the player is told: about so many live well, three times as many do not.
        var (f, _) = Farm(cows: 1);
        f.Run(1);
        var w = f.World;
        var feeds = HerdRules.Feeds(w, PenPos, 70, D.Animal("cow"));
        Assert.InRange(feeds, 5, 25);
        double Left(int heads)
        {
            var (g, pen) = Farm(cows: heads);
            ClimateTests.SetClimate(g.World, "summer");
            g.Run(Day * 6);
            var (grass, room) = HerdRules.Around(g.World, PenPos, 70);
            return grass / room;
        }
        var (many, few) = (Left(feeds * 3), Left(2));
        Assert.True(many < few - 0.15, $"feeds {feeds}: {many:0.00} of the grass left by three times as many, {few:0.00} by two");
    }

    [Fact]
    public void WithAMaleTheyBreedInSeasonAndWithoutOneNever()
    {
        int Born(int bulls, string season)
        {
            var (f, _) = Farm(cows: 3, bulls: bulls);
            ClimateTests.SetClimate(f.World, season);
            for (var i = 0; i < 14; i++) { Morning(f); }
            return Herd(f).Count(a => a.Due is not null);
        }
        Assert.True(Born(1, "summer") >= 2);
        Assert.Equal(0, Born(0, "summer"));
        Assert.Equal(0, Born(1, "spring"));
    }

    /// <summary>One morning, without the rest of the day.</summary>
    private static void Morning(EconomyFixture f)
    {
        f.World.Livestock.Day = -2;
        f.Sim.StepOnce();
    }

    [Fact]
    public void TheYoungIsBornInTimeAndGrowsUp()
    {
        var (f, pen) = Farm(cows: 1, bulls: 1);
        var cow = Herd(f).First();
        cow.Due = f.Sim.GameSeconds / Day;
        Morning(f);
        Assert.Null(cow.Due);
        var calf = Herd(f).Last();
        Assert.Equal(pen, calf.Pen);
        Assert.NotNull(calf.Name);
        var now = f.Sim.GameSeconds / Day;
        Assert.False(HerdRules.IsAdult(f.World, calf, now));
        Assert.True(HerdRules.Size(f.World, calf, now) < 0.5);
        Assert.True(HerdRules.IsAdult(f.World, calf, now + 41));
        Assert.Contains(f.World.EventLog, e => e.EventId == "animal_born:cow");
    }

    [Fact]
    public void AFullPenBreedsNoMore()
    {
        var (f, pen) = Farm(cows: 9, bulls: 1);
        ClimateTests.SetClimate(f.World, "summer");
        for (var i = 0; i < 14; i++) Morning(f);
        Assert.DoesNotContain(Herd(f), a => a.Due is not null);
        Assert.False(HerdRules.HasRoom(f.World, pen, D.Animal("sheep")));
    }

    [Fact]
    public void OldAnimalsDie()
    {
        var (f, _) = Farm(cows: 1, age: 300);
        Morning(f);
        Assert.Empty(Herd(f));
        Assert.Contains(f.World.EventLog, e => e.EventId == "animal_lost:age");
    }

    [Fact]
    public void WithoutAPenTheyStrayAndANewPenTakesThemIn()
    {
        var (f, pen) = Farm(cows: 2);
        f.Sim.Enqueue(new DemolishBuildingCommand(pen));
        f.Run(Day);
        Assert.All(Herd(f), a => Assert.Null(a.Pen));
        var other = f.World.AddBuilding("pen", new Vec2(70, 90), 0, complete: true).Id;
        f.Run(1);
        Assert.All(Herd(f), a => Assert.Equal(other, a.Pen));
        f.Sim.Enqueue(new DemolishBuildingCommand(other));
        f.Run(Day * (D.Livestock.StrayDays + 0.2));
        Assert.Empty(Herd(f));
    }

    [Fact]
    public void TheDroverComesInSummerSellsAndGoes()
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 100, EconomyFixture.StorePos);
        w.AddToStorages("coins", 30, EconomyFixture.StorePos);
        w.AddToStorages("grain", 20, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        w.Livestock.LastDroverYear = -1;
        f.Run(Day * 2);
        Assert.Null(w.Livestock.Drover);
        f.RunUntil(() => w.Livestock.Drover is { Phase: DroverPhase.Staying }, Day * 14);
        Assert.InRange(w.Day, D.Livestock.Drover.Days[0], D.Livestock.Drover.Days[1]);
        var offers = w.Livestock.Drover!.Offers;
        Assert.Equal(D.Livestock.Drover.Offers.Count, offers.Count);
        Assert.Contains(w.EventLog, e => e.EventId == Chronicle.DroverHere && e.Text.Contains("потрібен загін"));
        var cow = offers.First(o => o.Animal is { Kind: "cow", Sex: Sex.Female });
        // No pen: nowhere to put it.
        Assert.Equal(PlacementError.NotAvailable, HerdRules.CanBuy(w, cow, "coins"));
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        Assert.Equal(PlacementError.None, HerdRules.CanBuy(w, cow, "coins"));
        Assert.Equal(PlacementError.NotEnoughResources, HerdRules.CanBuy(w, cow, "grain"));
        Assert.Equal(PlacementError.UnknownDefinition, HerdRules.CanBuy(w, cow, "bread"));
        f.Sim.Enqueue(new BuyAnimalCommand(cow.Animal.Id, "coins"));
        var ewe = offers.First(o => o.Animal.Kind == "sheep");
        f.Sim.Enqueue(new BuyAnimalCommand(ewe.Animal.Id, "grain"));
        f.Run(1);
        Assert.Equal((30 - cow.Coins, 20 - ewe.Grain), (w.StockTotal("coins"), w.StockTotal("grain")));
        Assert.Equal(2, Herd(f).Count());
        Assert.All(Herd(f), a => Assert.Equal(pen, a.Pen));
        f.RunUntil(() => w.Livestock.Drover is null, Day * 5);
        Assert.Equal(2, Herd(f).Count());
        Assert.Equal(0, w.Livestock.LastDroverYear);
    }

    [Fact]
    public void ACreativePlayerMayCallTheDrover()
    {
        var f = new EconomyFixture(settlers: 1, forest: false);
        f.Sim.Enqueue(new CallDroverCommand());
        f.Run(10);
        Assert.Null(f.World.Livestock.Drover);
        f.World.Creative.Enabled = true;
        f.Sim.Enqueue(new CallDroverCommand());
        f.Run(10);
        Assert.NotNull(f.World.Livestock.Drover);
    }

    [Fact]
    public void TheFirstOutingOfTheSpringCheersTheVillage()
    {
        var (f, _) = Farm(cows: 3, settlers: 2);
        var need = D.NeedIndex(D.Livestock.Outing.Need);
        foreach (var s in f.World.Settlers) s.Needs[need] = 0.5;
        f.RunUntil(() => f.World.Livestock.LastOutingYear == 0, 120);
        Assert.All(f.World.Settlers, s => Assert.True(s.Needs[need] > 0.6));
        f.Run(Day * 1.5);
        Assert.Single(f.World.EventLog, e => e.EventId == "outing");
    }

    [Fact]
    public void InDeepSnowTheHerdStaysHome()
    {
        var (f, pen) = Farm(cows: 2);
        ClimateTests.SetClimate(f.World, "winter");
        f.World.Climate.Snow = 0.9;
        Assert.False(HerdRules.MayGraze(f.World, Day * 0.2));
        foreach (var a in Herd(f)) a.Satiety = 0.3;
        for (var i = 0; i < 300; i++) { f.World.Climate.Snow = 0.9; f.Sim.StepOnce(); }
        Assert.All(Herd(f), a => Assert.True(InPen(f, pen, a)));
    }

    [Fact]
    public void ASaveKeepsTheHerdAndGoesOnTheSame()
    {
        var (f, _) = Farm(cows: 2, bulls: 1, sheep: 2);
        Herd(f).First().Due = 3.5;
        f.World.Creative.Enabled = true;
        f.Sim.Enqueue(new CallDroverCommand());
        f.Run(70);
        Assert.NotNull(f.World.Livestock.Drover);
        // The fixture has a hand-made map, so the state is compared through the snapshot's own model.
        var file = SaveFile.ReadModel(SaveFile.Write(f.Sim)).World.Livestock;
        Assert.Equal(5, file.Animals.Count);
        Assert.Equal(D.Livestock.Drover.Offers.Count, file.Drover!.Offers.Count);

        var sim = new GameSimulation(D, 777, creative: true);
        sim.Enqueue(new CallDroverCommand());
        sim.Enqueue(new SetInfiniteResourcesCommand(false));
        for (var i = 0; i < 1500; i++) sim.StepOnce();
        var copy = SaveFile.Load(D, SaveFile.Write(sim));
        for (var i = 0; i < 600; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }

    [Fact]
    public void AnAnimalGetsOutOfTheWayOfANewHouse()
    {
        var (f, pen) = Farm(cows: 1, settlers: 0);
        var cow = Herd(f).Single();
        cow.Position = new Vec2(100, 30);
        f.World.AddBuilding("house", new Vec2(100, 30), 0, complete: true);
        f.RunUntil(() => InPen(f, pen, cow), 120);
        Assert.True(f.World.Nav.IsWalkable(cow.Position));
    }

    [Fact]
    public void AnEmptyPenNeedsNobody()
    {
        var (f, pen) = Farm(cows: 0);
        f.Run(5);
        Assert.Empty(f.World.GetState(pen)!.Workers);
        Assert.Equal(WorkStatus.NoHerd, f.World.GetState(pen)!.Status);
        Add(f, "cow", Sex.Female, pen, 60);
        f.Run(5);
        Assert.Single(f.World.GetState(pen)!.Workers);
    }

    [Fact]
    public void BrokenLivestockIsRefused()
    {
        var l = D.Livestock;
        void Refused(LivestockSettings broken, string what) =>
            Assert.Contains(Assert.Throws<DefValidationException>(() => new DefDatabase(D.Set with { Livestock = broken })).Errors, e => e.Contains(what));
        Refused(l with { StarveDays = 0 }, "livestock");
        Refused(l with { Grass = l.Grass with { Terrain = ["moon"] } }, "moon");
        Refused(l with { Kinds = [l.Kinds[0] with { BreedSeason = "never" }, l.Kinds[1]] }, "never");
        Refused(l with { Drover = l.Drover with { Barter = "gold" } }, "gold");
        Refused(l with { Drover = l.Drover with { Offers = [new() { Kind = "goat", AgeDays = 1, Coins = 1, Grain = 1 }] } }, "goat");
        Refused(new(), "a pen, but");
    }
}
