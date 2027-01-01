using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Pigs, hens and dogs about the houses, candles, cobbles laid by people, old oxen (stage С5, Х5).</summary>
public class YardTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly LivestockSettings L = D.Livestock;
    private static readonly Vec2 HomePos = new(60, 64);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Home) Farm(string season, int settlers = 1, int bread = 60)
    {
        var f = new EconomyFixture(settlers: 0, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        if (bread > 0) w.AddToStorages("bread", bread, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 40, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(50, 76), 0, complete: true);
        var home = w.AddBuilding("house", HomePos, 0, complete: true).Id;
        for (var i = 0; i < settlers; i++) w.AddSettler("human", new Vec2(50 + i, 70), null, [28, 28]);
        w.Creative.Season = D.Seasons.ToList().FindIndex(s => s.Id == season);
        ClimateTests.SetClimate(w, season);
        return (f, home);
    }

    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day;

    private static Animal Add(EconomyFixture f, BuildingId home, string kind, Sex sex = Sex.Female, double? age = null, double satiety = 0.8)
    {
        var l = f.World.Livestock;
        var def = L.Kinds.First(k => k.Id == kind);
        var a = new Animal(l.NextId, kind, sex, Now(f) - (age ?? def.AdultDays + 5), f.World.AccessPoint(home) ?? HomePos) { Pen = home, Name = def.Names.Count > 0 ? "Д" + l.NextId : null, Satiety = satiety };
        l.Animals[l.NextId++] = a;
        return a;
    }

    // ----- Homes -----

    [Fact]
    public void AnimalsOfTheYardAreBoughtForAHouseWithRoom()
    {
        var (f, home) = Farm("summer");
        var w = f.World;
        w.AddToStorages("grain", 100, EconomyFixture.StorePos);
        w.Livestock.LastDroverYear = -1;
        w.Livestock.DroverCalled = true;
        f.RunUntil(() => w.Livestock.Drover is { Phase: DroverPhase.Staying }, Day * 2);
        var offers = w.Livestock.Drover!.Offers;
        Assert.Equal(PlacementError.NotAvailable, HerdRules.CanBuy(w, offers.First(o => o.Animal.Kind == "cow"), "grain")); // no pen
        foreach (var kind in new[] { "hen", "hen", "hen", "pig", "dog" })
        {
            var offer = offers.First(o => o.Animal.Kind == kind);
            Assert.Equal(PlacementError.None, HerdRules.CanBuy(w, offer, "grain"));
            f.Sim.Enqueue(new BuyAnimalCommand(offer.Animal.Id, "grain"));
            f.Run(0.2);
        }
        Assert.Equal(5, YardRules.All(w).Count());
        Assert.All(YardRules.All(w), a => Assert.Equal(home, a.Pen));
        Assert.Equal(PlacementError.NotAvailable, HerdRules.CanBuy(w, offers.First(o => o.Animal.Kind == "dog"), "grain")); // one dog for three houses
        Assert.Contains("Курка", YardText.Of(w, home, Now(f)));
        Assert.Contains("Щеня", YardText.Of(w, home, Now(f)));
        // They come from the store to the house by themselves.
        f.RunUntil(() => YardRules.All(w).All(a => a.Position.DistanceTo(HomePos) < 12), Day);
    }

    [Fact]
    public void TheyDoNotTakePlacesInPensNorEatHay()
    {
        var (f, home) = Farm("winter");
        var pen = f.World.AddBuilding("pen", new Vec2(80, 40), 0, complete: true).Id;
        Add(f, home, "pig");
        Assert.Equal(0, HayRules.Of(f.World).Need);
        Assert.Equal(0, HerdRules.PlacesTaken(f.World, pen));
        Assert.DoesNotContain("Свиня", LivestockText.Herd(f.World, f.World.GetBuilding(pen)!, D.Building("pen").Herding!, Now(f)));
        Assert.Null(YardRules.HomeFor(f.World, L.Kinds.First(k => k.Id == "dog") with { Yard = 0 }, HomePos));
    }

    // ----- Food -----

    [Fact]
    public void MealsLeaveScrapsAndTheYardLivesOnThem()
    {
        var (f, home) = Farm("winter", settlers: 4);
        var pig = Add(f, home, "pig", satiety: 0.6);
        f.World.GetState(home)!.Scraps = 0;
        f.Run(Day * 6);
        Assert.True(f.World.Livestock.Animals.ContainsKey(pig.Id));
        Assert.True(pig.Satiety > 0.4, $"{pig.Satiety}");
        Assert.True(pig.Health > 0.95);
    }

    [Fact]
    public void AnEmptyYardStarvesUnlessThereIsGrainToSpare()
    {
        double After(int grain)
        {
            var (f, home) = Farm("winter", settlers: 0, bread: 0);
            if (grain > 0) f.World.AddToStorages("grain", grain, EconomyFixture.StorePos);
            var pig = Add(f, home, "pig", satiety: 0.3);
            f.Run(Day * 4);
            return pig.Health * 10 + pig.Satiety;
        }
        Assert.True(After(0) < 9);
        Assert.True(After(30) > 10.2);
        // What people may need is not given.
        var (g, h) = Farm("winter", settlers: 4);
        g.World.AddToStorages("grain", (int)(L.Yard.GrainKept * 4), EconomyFixture.StorePos);
        Assert.False(YardRules.MaySpareGrain(g.World));
        g.World.AddToStorages("grain", 2, EconomyFixture.StorePos);
        Assert.True(YardRules.MaySpareGrain(g.World));
    }

    [Fact]
    public void SpoiltFoodGoesToTheYards()
    {
        var (f, home) = Farm("summer", settlers: 0, bread: 0);
        Add(f, home, "hen");
        var before = f.World.GetState(home)!.Scraps;
        YardRules.ThrowOut(f.World, "berries", 10);
        Assert.Equal(before + 10 * D.FoodWorth("berries") * L.Yard.Spoilt, f.World.GetState(home)!.Scraps, 6);
        YardRules.ThrowOut(f.World, "stone", 10);
        YardRules.ThrowOut(f.World, "berries", 1000);
        Assert.Equal(L.Yard.Holds, f.World.GetState(home)!.Scraps);
    }

    // ----- What they give -----

    [Fact]
    public void HensLayAndPeopleCarryTheEggsToTheStores()
    {
        var (f, home) = Farm("summer", settlers: 2);
        for (var i = 0; i < 3; i++) Add(f, home, "hen");
        f.RunUntil(() => f.Stock("eggs") > 0, Day * 5);
        Assert.True(f.World.Stats.TotalProduced("eggs") >= f.Stock("eggs"));
    }

    [Fact]
    public void AHelpingChildCarriesThemToo()
    {
        var (f, home) = Farm("summer", settlers: 1);
        var w = f.World;
        w.Settlers.Single().Workplace = null;
        var child = w.AddSettler("human", new Vec2(52, 70), Sex.Female, [9, 9]);
        f.Run(5);
        child.Home ??= home;
        YardRules.Larder(w, w.GetState(home)!).Add("eggs", 6);
        f.RunUntil(() => child.CargoResource == "eggs" || f.Stock("eggs") > 0, Day * 2);
    }

    [Fact]
    public void InAutumnTheSpareOnesAreSlaughteredAndTheBreedersStay()
    {
        var (f, home) = Farm("autumn", settlers: 2);
        var w = f.World;
        var other = w.AddBuilding("house", new Vec2(60, 90), 0, complete: true).Id;
        var boar = Add(f, home, "pig", Sex.Male, age: 25);
        var spare = Add(f, home, "pig", Sex.Male, age: 40);
        var (sow, piglet) = (Add(f, other, "pig"), Add(f, other, "pig", age: 6));
        Assert.Equal([spare], YardRules.Doomed(w, Now(f)));
        Assert.True(HerdGoods.IsDoomed(w, spare, Now(f)));
        f.RunUntil(() => !w.Livestock.Animals.ContainsKey(spare.Id), Day * 3);
        f.RunUntil(() => f.Stock("tallow") > 0 && f.Stock("meat") > 0, Day * 3);
        Assert.All(new[] { boar, sow, piglet }, a => Assert.True(w.Livestock.Animals.ContainsKey(a.Id)));
        Assert.Contains(w.EventLog, e => e.EventId == "slaughtered" && e.Text.Contains("лій"));
    }

    [Fact]
    public void TheyBreedWhileThereIsRoomAndTheYoungFindOtherHouses()
    {
        var (f, home) = Farm("spring", settlers: 4);
        var w = f.World;
        var other = w.AddBuilding("house", new Vec2(60, 90), 0, complete: true).Id;
        for (var i = 0; i < 3; i++) Add(f, home, "hen", satiety: 1);
        Add(f, home, "hen", Sex.Male, satiety: 1);
        f.RunUntil(() => HerdRules.HerdOf(w, other).Any(a => a.Kind == "hen"), Day * 30);
        Assert.True(HerdRules.HerdOf(w, home).Count() <= L.Kinds.First(k => k.Id == "hen").Yard);
        Assert.Contains(w.EventLog, e => e.EventId == "animal_born:hen");
    }

    [Fact]
    public void AtNightTheySleepIndoorsAndTheDogBeforeTheDoor()
    {
        var (f, home) = Farm("summer", settlers: 1);
        var (hen, dog) = (Add(f, home, "hen"), Add(f, home, "dog"));
        f.RunUntil(() => f.World.DayPosition(f.Sim.GameSeconds) > 0.95, Day);
        Assert.True(YardRules.IsIndoors(f.World, hen), $"{hen.Activity}");
        Assert.False(YardRules.IsIndoors(f.World, dog));
        Assert.Equal(AnimalActivity.Lying, dog.Activity);
        Assert.True(dog.Position.DistanceTo(f.World.AccessPoint(home)!.Value) < 2.5);
        f.RunUntil(() => hen.Activity == AnimalActivity.Grazing, Day);
        Assert.True(hen.Position.DistanceTo(HomePos) < L.Yard.Range * 1.6);
    }

    // ----- The dog -----

    [Fact]
    public void ADogHearsStrangersByNightFartherThanPeople()
    {
        var (f, home) = Farm("summer", settlers: 1);
        var dog = Add(f, home, "dog", Sex.Male);
        var guards = L.Kinds.First(k => k.Id == "dog").Guards;
        Assert.Same(dog, YardRules.Guard(f.World, dog.Position + new Vec2(guards - 1, 0), Now(f)));
        Assert.Null(YardRules.Guard(f.World, dog.Position + new Vec2(guards + 1, 0), Now(f)));
        Assert.True(guards > D.Threats.Watch.Asleep && guards > D.Threats.Watch.Awake);
        var pup = Add(f, home, "dog", age: 3);
        f.World.Livestock.Animals.Remove(dog.Id);
        Assert.Null(YardRules.Guard(f.World, pup.Position, Now(f)));
    }

    [Fact]
    public void ItsBarkingGivesAThiefAway()
    {
        foreach (var guarded in new[] { false, true })
        {
            var (f, home) = Farm("summer", settlers: 1);
            var dog = guarded ? Add(f, home, "dog", Sex.Male) : null;
            f.RunUntil(() => f.World.DayPosition(f.Sim.GameSeconds) > 0.95, Day);
            var raid = f.World.StartRaid("theft", "thief", HomePos + new Vec2(22, 0), 1, f.Sim.GameSeconds, quiet: true);
            Assert.True(raid.Unseen);
            f.Run(1.5);
            Assert.Equal(!guarded, raid.Unseen);
            Assert.Equal(guarded, f.World.EventLog.Any(e => e.Text.Contains($"Загавкав {dog?.Name ?? "?"}")));
        }
    }

    [Fact]
    public void TheHouseGrievesForItsDog()
    {
        var (f, home) = Farm("summer", settlers: 2);
        f.RunUntil(() => f.World.GetState(home)!.Residents.Count > 0, Day);
        var dog = Add(f, home, "dog", age: 5000); // very old
        f.RunUntil(() => !f.World.Livestock.Animals.ContainsKey(dog.Id), Day * 2);
        Assert.All(f.World.GetState(home)!.Residents, id => Assert.True(f.World.GetSettler(id)!.Grief > 0));
    }

    // ----- Candles -----

    [Fact]
    public void CandlesAreTakenBeforeWoodAndWorkGoesFaster()
    {
        var (f, _) = Farm("summer", settlers: 0);
        var w = f.World;
        Assert.Equal("firewood", NightWorkRules.Light(w).Resource);
        w.AddToStorages("candles", 5, EconomyFixture.StorePos);
        Assert.Equal(("candles", NightWorkRules.Settings(w).Candles.Amount), NightWorkRules.Light(w));
        var shop = w.AddBuilding("tailor", new Vec2(76, 76), 0, complete: true).Id;
        w.AddToStorages("flax", 60, EconomyFixture.StorePos);
        for (var i = 0; i < 2; i++) w.AddSettler("human", new Vec2(52 + i, 70), null, [30, 30]);
        w.AddBuilding("house", new Vec2(60, 90), 0, complete: true);
        f.Sim.Enqueue(new SetNightShiftCommand(shop, true));
        f.RunUntil(() => w.GetState(shop)!.Candlelight, Day * 3);
        Assert.True(f.Stock("candles") < 5);
        var worker = w.Settlers.Single(s => s.NightShift);
        Assert.Equal(NightWorkRules.Settings(w).Candles.WorkSpeed, NightWorkRules.WorkSpeed(w, worker));
        Assert.Contains("свічки", NightWorkText.Of(w, shop));
    }

    [Fact]
    public void TheChandlerDipsCandlesFromTallow()
    {
        var (f, _) = Farm("summer", settlers: 1);
        f.World.AddToStorages("tallow", 6, EconomyFixture.StorePos);
        f.World.AddBuilding("chandler", new Vec2(76, 60), 0, complete: true);
        f.RunUntil(() => f.Stock("candles") > 0, Day * 3);
    }

    // ----- Cobbles -----

    [Fact]
    public void PeopleBringTheStonesAndLayTheRoad()
    {
        var (f, _) = Farm("summer", settlers: 2);
        var w = f.World;
        w.AddToStorages("stone", 30, EconomyFixture.StorePos);
        var (a, b) = (new Vec2(30, 40), new Vec2(70, 40));
        f.Sim.Enqueue(new PlaceRoadCommand("cobbled_road", a, b));
        f.Run(0.2);
        var road = w.Roads.Single();
        Assert.Equal((30, 20, 0), (f.Stock("stone"), w.GetRoadWork(road.Id)!.Needed, w.GetRoadWork(road.Id)!.Laid));
        Assert.False(w.RoadUnder(new Vec2(50, 40))!.Paved);
        Assert.Contains("0 з 20", YardText.Paving(w));
        f.RunUntil(() => w.GetRoadWork(road.Id)?.Laid is > 0 and < 20, Day);
        Assert.False(w.RoadUnder(new Vec2(50, 40))!.Paved);
        f.RunUntil(() => w.GetRoadWork(road.Id) is null, Day * 2);
        Assert.True(w.RoadUnder(new Vec2(50, 40))!.Paved);
        Assert.Null(YardText.Paving(w));
        Assert.Equal(10, f.Stock("stone") + w.Settlers.Where(s => s.CargoResource == "stone").Sum(s => s.CargoAmount));
        Assert.Contains(w.EventLog, e => e.EventId == "road_paved");
    }

    [Fact]
    public void AnUnfinishedRoadWaitsForStoneAndGivesBackOnlyWhatLies()
    {
        var (f, _) = Farm("summer", settlers: 1);
        var w = f.World;
        w.AddToStorages("stone", 6, EconomyFixture.StorePos);
        f.Sim.Enqueue(new PlaceRoadCommand("cobbled_road", new Vec2(30, 40), new Vec2(70, 40)));
        f.RunUntil(() => w.RoadWorks().Any(x => x.Work.Laid == 6), Day * 2);
        f.Run(Day * 0.3);
        Assert.Equal(6, w.RoadWorks().Single().Work.Laid);
        f.Sim.Enqueue(new DemolishRoadCommand(w.Roads.Single().Id));
        f.Run(0.2);
        Assert.Equal((0, (int)(6 * D.Population.DemolishRefund)), (w.RoadCount, f.Stock("stone")));
        Assert.Empty(w.RoadWorks());
        // Creative players get it at once and for nothing.
        w.Creative.Enabled = true;
        f.Sim.Enqueue(new PlaceRoadCommand("cobbled_road", new Vec2(30, 40), new Vec2(70, 40)));
        f.Run(0.2);
        Assert.True(w.RoadUnder(new Vec2(50, 40))!.Paved);
    }

    [Fact]
    public void AMasonWhoseRoadIsGoneBringsTheStonesBack()
    {
        var (f, _) = Farm("summer", settlers: 1);
        var w = f.World;
        w.AddToStorages("stone", 30, EconomyFixture.StorePos);
        f.Sim.Enqueue(new PlaceRoadCommand("cobbled_road", new Vec2(30, 40), new Vec2(70, 40)));
        f.RunUntil(() => w.Settlers.Single().CargoResource == "stone", Day);
        f.Sim.Enqueue(new DemolishRoadCommand(w.Roads.Single().Id));
        f.RunUntil(() => f.Stock("stone") == 30, Day);
    }

    // ----- The old ox -----

    [Fact]
    public void AnOldOxRestsAndNobodySlaughtersIt()
    {
        var (f, _) = Farm("autumn", settlers: 1);
        var w = f.World;
        var pen = w.AddBuilding("pen", new Vec2(80, 40), 0, complete: true).Id;
        w.GetState(w.AddBuilding("haybarn", new Vec2(80, 56), 0, complete: true).Id)!.Storage!.Add("hay", 200);
        Animal Ox(double age) => Add2(f, pen, age);
        var def = L.Kinds.First(k => k.Id == "cow");
        var (old, a, b) = (Ox(def.LifeDays * 0.95 * L.Oxen.Retire * 1.2), Ox(90), Ox(90));
        f.Run(Day * 1.1);
        Assert.True(old.Retired);
        Assert.False(OxRules.IsReady(old));
        Assert.Null(old.Mate);
        Assert.Equal(b.Id, a.Mate);
        Assert.Contains("на спочинку", OxText.Of(w, old));
        Assert.Contains(w.EventLog, e => e.EventId == "ox_retired");
        w.GetState(pen)!.Keep["cow"] = 0;
        Assert.DoesNotContain(old, HerdGoods.Surplus(w, pen, Now(f)));
        Assert.Contains(a, HerdGoods.Surplus(w, pen, Now(f)));

        static Animal Add2(EconomyFixture f, BuildingId pen, double age)
        {
            var l = f.World.Livestock;
            var o = new Animal(l.NextId, "cow", Sex.Male, Now(f) - age, new Vec2(80, 42)) { Pen = pen, Name = "В" + l.NextId, Ox = true, Trained = 1 };
            l.Animals[l.NextId++] = o;
            return o;
        }
    }

    // ----- Saves and data -----

    [Fact]
    public void TheYardIsSavedAndGoesOnTheSame()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 7);
        var w = sim.World;
        for (var i = 0; i < 600; i++) sim.StepOnce();
        var tries = Enumerable.Range(0, 6000).Select(i => w.Map.StartPosition + new Vec2(i % 100 - 50, i / 100 - 30)).ToList();
        var at = tries.First(p => w.CheckBuildingPlacement("house", p, 0) == PlacementError.None);
        var house = w.AddBuilding("house", at, 0, complete: true).Id;
        var l = w.Livestock;
        foreach (var kind in new[] { "hen", "pig", "dog" })
            l.Animals[l.NextId] = new Animal(l.NextId++, kind, Sex.Female, -30, w.AccessPoint(house) ?? at) { Pen = house, Satiety = 0.6 };
        var pen = w.AddBuilding("pen", tries.First(p => w.CheckBuildingPlacement("pen", p, 0) == PlacementError.None), 0, complete: true).Id;
        l.Animals[l.NextId] = new Animal(l.NextId++, "cow", Sex.Male, -190, at) { Pen = pen, Ox = true, Retired = true, Trained = 1 };
        var road = tries.First(p => w.CheckRoadPlacement("cobbled_road", p, p + new Vec2(12, 0)) == PlacementError.None);
        sim.Enqueue(new PlaceRoadCommand("cobbled_road", road, road + new Vec2(12, 0)));
        sim.StepOnce();
        var work = w.RoadWorks().Single();
        w.LayStones(work.Road.Id, 2);
        (w.GetState(house)!.Candlelight, w.GetState(house)!.Scraps) = (true, 1.5);
        var old = l.Animals[l.NextId - 1];

        var copy = SaveFile.Load(D, SaveFile.Write(sim, "t"));
        Assert.True(copy.World.Livestock.Animals[old.Id].Retired);
        Assert.True(copy.World.GetState(house)!.Candlelight);
        Assert.Equal((2, 6), (copy.World.RoadWorks().Single().Work.Laid, copy.World.RoadWorks().Single().Work.Needed));
        for (var i = 0; i < 3000; i++) { sim.StepOnce(); copy.StepOnce(); }
        static string State(GameWorld w) => string.Join(";", w.Livestock.Animals.Values.Select(a => (a.Id, a.Position, a.Satiety, a.Milk))) + string.Join(";", w.Buildings.Select(b => w.GetState(b.Id)!.Scraps))
            + string.Join(";", w.RoadWorks().Select(x => x.Work.Laid));
        Assert.Equal(State(w), State(copy.World));
        // Older games have no such roads: all of theirs are done.
        var model = System.Text.Json.Nodes.JsonNode.Parse(SaveFile.ToJson(Snapshot.Capture(sim)))!.AsObject();
        SaveFile.Migrate(38, model);
    }

    [Fact]
    public void WrongYardsAreRefused()
    {
        var hen = L.Kinds.First(k => k.Id == "hen");
        void Refused(LivestockSettings l, string part) => Assert.Contains(part, Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Livestock = l })).Message);
        LivestockSettings Instead(AnimalDef k) => L with { Kinds = [.. L.Kinds.Select(x => x.Id == k.Id ? k : x)] };
        Refused(Instead(hen with { Milk = 1 }), "come from pens");
        Refused(Instead(hen with { Forage = new() { ["never"] = 0.5 } }), "never");
        Refused(L with { Yard = L.Yard with { Eggs = "stones" } }, "stones");
        Refused(L with { Oxen = L.Oxen with { Retire = 0 } }, "retire");
    }
}
