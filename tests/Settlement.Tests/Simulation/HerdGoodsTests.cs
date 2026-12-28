using System.Text.Json;
using System.Text.Json.Nodes;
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

/// <summary>What the herd gives, warm clothes, fish, the smokehouse and the dairy (stage С5, Х3).</summary>
public class HerdGoodsTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly LivestockSettings L = D.Livestock;
    private static readonly Vec2 PenPos = new(70, 60);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Pen) Farm(string season, int settlers = 1, int level = 1)
    {
        var f = new EconomyFixture(settlers: settlers, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 80, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 40, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        w.AddBuilding("house", new Vec2(48, 50), 0, complete: true);
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        w.GetState(pen)!.Level = level;
        w.GetState(w.AddBuilding("haybarn", new Vec2(70, 80), 0, complete: true).Id)!.Storage!.Add("hay", 250);
        Season(f, season);
        return (f, pen);
    }

    private static void Season(EconomyFixture f, string id)
    {
        f.World.Creative.Season = D.Seasons.ToList().FindIndex(s => s.Id == id);
        ClimateTests.SetClimate(f.World, id);
    }

    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day;

    private static Animal Add(EconomyFixture f, BuildingId pen, string kind = "cow", Sex sex = Sex.Female, double age = 90, double milkDays = 0, double fleece = 0)
    {
        var l = f.World.Livestock;
        var a = new Animal(l.NextId++, kind, sex, Now(f) - age, PenPos + new Vec2(l.NextId % 3, 2)) { Pen = pen, MilkUntil = Now(f) + milkDays, Fleece = fleece };
        l.Animals[a.Id] = a;
        return a;
    }

    private static int Herd(EconomyFixture f) => f.World.Livestock.Animals.Count;

    // ----- Milk and wool -----

    [Fact]
    public void ACowInMilkIsMilkedAndTheMilkIsCarriedToTheStores()
    {
        var (f, pen) = Farm("summer");
        Add(f, pen, milkDays: 20);
        Add(f, pen); // dry: gives nothing
        f.Run(Day * 2);
        var milk = f.World.Stats.TotalProduced("milk");
        Assert.InRange(milk, 2, 8);
        f.RunUntil(() => f.Stock("milk") > 0, Day);
    }

    [Fact]
    public void ADryCowGivesNoMilk()
    {
        var (f, pen) = Farm("summer");
        Add(f, pen);
        f.Run(Day * 2);
        Assert.Equal(0, f.World.Stats.TotalProduced("milk"));
    }

    [Theory]
    [InlineData("spring", 4)]
    [InlineData("summer", 0)]
    [InlineData("winter", 0)]
    public void SheepAreShornInTheirSeasonsOnly(string season, int wool)
    {
        var (f, pen) = Farm(season);
        var sheep = Add(f, pen, "sheep", fleece: 1);
        f.Run(Day * 1.5);
        Assert.Equal(wool, f.World.Stats.TotalProduced("wool"));
        Assert.Equal(wool > 0, HerdGoods.IsShorn(f.World, sheep));
    }

    // ----- Slaughter -----

    [Fact]
    public void WhatIsOverTheNumberToKeepIsSlaughteredInAutumn()
    {
        var (f, pen) = Farm("autumn");
        for (var i = 0; i < 3; i++) Add(f, pen, milkDays: i == 0 ? 20 : 0);
        var (old, bull) = (Add(f, pen, sex: Sex.Male, age: 200), Add(f, pen, sex: Sex.Male, age: 100));
        f.Sim.Enqueue(new SetHerdKeepCommand(pen, "cow", 2));
        f.RunUntil(() => Herd(f) == 2, Day * 4);
        f.Run(Day);
        Assert.Equal(2, Herd(f));
        Assert.False(f.World.Livestock.Animals.ContainsKey(old.Id));
        Assert.True(f.World.Livestock.Animals.ContainsKey(bull.Id), "the best male stays");
        Assert.InRange(f.World.Stats.TotalProduced("meat"), 70, 90);
        Assert.Equal(9, f.World.Stats.TotalProduced("hides"));
        Assert.Contains(f.World.EventLog, e => e.Text.StartsWith("Зарізано"));
        f.RunUntil(() => f.Stock("meat") > 0 && f.Stock("hides") > 0, Day * 3, fail: false); // the meat first, and by day he is out with the herd
        Assert.True(f.Stock("meat") > 0 && f.Stock("hides") > 0, string.Join(",", f.World.GetState(pen)!.Output!.Contents) + " / " + f.Stock("meat") + " " + f.Stock("hides") + " " + f.World.Settlers.First().Activity);
    }

    [Fact]
    public void NobodyIsSlaughteredInSummerOrWithoutTheWordOfThePlayer()
    {
        var (f, pen) = Farm("summer");
        for (var i = 0; i < 3; i++) Add(f, pen);
        f.Sim.Enqueue(new SetHerdKeepCommand(pen, "cow", 1));
        f.Run(Day);
        Assert.Equal(3, Herd(f));
        Assert.Equal(2, HerdGoods.Surplus(f.World, pen, Now(f)).Count);
        f.Sim.Enqueue(new SetHerdKeepCommand(pen, "cow", null));
        Season(f, "autumn");
        f.Run(Day);
        Assert.Equal(3, Herd(f));
    }

    [Fact]
    public void HeadsThatWillNotSeeTheWinterNeedNoHay()
    {
        var (f, pen) = Farm("summer");
        for (var i = 0; i < 4; i++) Add(f, pen);
        var all = HayRules.Of(f.World).Need;
        f.World.GetState(pen)!.Keep["cow"] = 2;
        Assert.Equal(all / 2.0, HayRules.Of(f.World).Need, 1.0);
        Assert.Contains("Зайвих голів: 2", LivestockText.Herd(f.World, f.World.GetBuilding(pen)!, D.Building("pen").Herding!, Now(f)));
    }

    [Fact]
    public void OneDeadInThePenLeavesItsHideButNoMeat()
    {
        var (f, pen) = Farm("summer");
        HerdGoods.Lose(f.World, Add(f, pen), leavesHide: true);
        Assert.Equal(3, f.World.GetState(pen)!.Output!.Amount("hides"));
        Assert.Equal(0, f.World.GetState(pen)!.Output!.Amount("meat"));
    }

    [Fact]
    public void ACommandForAnotherBuildingIsRefused()
    {
        var (f, pen) = Farm("summer");
        f.Sim.Enqueue(new SetHerdKeepCommand(f.Store, "cow", 1));
        f.Sim.Enqueue(new SetHerdKeepCommand(pen, "dragon", 1));
        f.Sim.StepOnce();
        Assert.Empty(f.World.GetState(f.Store)!.Keep);
        Assert.Empty(f.World.GetState(pen)!.Keep);
    }

    // ----- Several recipes in one building -----

    [Theory]
    [InlineData("tailor", "flax", 20, "clothes")]
    [InlineData("tailor", "wool", 9, "warm_clothes")]
    [InlineData("tailor", "hides", 6, "warm_clothes")]
    [InlineData("dairy", "milk", 15, "cheese")]
    public void AWorkshopMakesWhatItHasTheGoodsFor(string building, string of, int amount, string made)
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        f.World.AddToStorages(of, amount, EconomyFixture.StorePos);
        f.World.AddBuilding(building, new Vec2(56, 60), 0, complete: true);
        f.RunUntil(() => f.World.Stats.TotalProduced(made) > 0, Day * 2);
        f.RunUntil(() => f.Stock(made) > 0, Day);
    }

    [Theory]
    [InlineData("fish")]
    [InlineData("meat")]
    public void TheSmokehouseSmokesNothingWithoutSalt(string of)
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        f.World.AddToStorages("firewood", 20, EconomyFixture.StorePos);
        f.World.AddToStorages(of, 60, EconomyFixture.StorePos);
        var house = f.World.AddBuilding("smokehouse", new Vec2(56, 60), 0, complete: true).Id;
        f.Run(60);
        Assert.Equal(0, f.World.Stats.TotalProduced("smoked"));
        Assert.Equal(WorkStatus.NoInputs, f.World.GetState(house)!.Status);
        f.World.AddToStorages("salt", 10, EconomyFixture.StorePos);
        f.RunUntil(() => f.World.Stats.TotalProduced("smoked") > 0, Day * 2);
    }

    // ----- Warm clothes -----

    [Fact]
    public void WarmClothesKeepTheWarmthAndArePreferredInTheCold()
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        w.AddToStorages("clothes", 5, EconomyFixture.StorePos);
        w.AddToStorages("warm_clothes", 5, EconomyFixture.StorePos);
        Season(f, "winter");
        var s = w.Settlers.First();
        s.Needs[D.NeedIndex("clothing")] = 0.1;
        f.RunUntil(() => s.Wears is not null, Day);
        Assert.Equal("warm_clothes", s.Wears);
        Assert.Equal(4, f.Stock("warm_clothes"));
        var warm = w.NeedFactor(s, "warmth");
        s.Wears = null;
        Assert.Equal(w.NeedFactor(s, "warmth") * D.Resource("warm_clothes").Slows["warmth"], warm, 6);
    }

    // ----- Fish -----

    private static (EconomyFixture F, BuildingId Hut) Shore(string season = "summer", bool lake = true)
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        if (lake) TestData.Paint(f.World, "shallow_water", 40, 20, 52, 40);
        f.World.RefreshNavigation();
        var hut = f.World.AddBuilding("fisher", new Vec2(70, 60), 0, complete: true).Id;
        Season(f, season);
        return (f, hut);
    }

    [Fact]
    public void FishersCatchFromTheBankAndTheWaterHasLess()
    {
        var (f, _) = Shore();
        f.Run(5);
        var before = f.World.Fish.Stock.Sum();
        Assert.True(before > 0);
        f.RunUntil(() => f.World.Settlers.Any(s => s is { Activity: SettlerActivity.Fishing, StepStarted: true }), 100);
        var s = f.World.Settlers.First();
        var (x, y) = f.World.Map.CellOf(s.CurrentStep!.Point);
        Assert.True(WildlifeRules.IsWater(f.World, x, y));
        Assert.True(f.World.Nav.IsGround(s.Position));
        f.RunUntil(() => f.Stock("fish") > 0, 200);
        Assert.Equal(before - f.World.Stats.TotalProduced("fish"), f.World.Fish.Stock.Sum(), 6);
        Assert.StartsWith("Риби довкола:", WildlifeText.Fish(f.World, new Vec2(70, 60), 45));
    }

    [Fact]
    public void WithoutWaterThereIsNothingToFish()
    {
        var (f, hut) = Shore(lake: false);
        f.Run(30);
        Assert.Equal(WorkStatus.NoDeposits, f.World.GetState(hut)!.Status);
        Assert.Contains("потрібна річка", WildlifeText.Fish(f.World, new Vec2(70, 60), 45));
    }

    // ----- Saves -----

    [Fact]
    public void AllOfItIsSavedAndGoesOnTheSame()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 7);
        var w = sim.World;
        for (var i = 0; i < 40; i++) sim.StepOnce();
        var pen = w.AddBuilding("pen", w.Map.StartPosition + new Vec2(24, 10), 0, complete: true).Id;
        w.GetState(pen)!.Keep["cow"] = 1;
        for (var i = 0; i < 3; i++)
            w.Livestock.Animals[w.Livestock.NextId] = new Animal(w.Livestock.NextId++, i == 2 ? "sheep" : "cow", Sex.Female, -90, w.GetBuilding(pen)!.Position) { Pen = pen, MilkUntil = 30, Milk = 1.5, Fleece = 0.7 };
        w.Settlers.First().Wears = "warm_clothes";
        w.Livestock.Cocks[5] = new HayCock(5, w.Map.StartPosition, 9) { Dry = 0.4, Rotten = 0.2 };
        (w.Livestock.NextCock, w.Livestock.TolokaDay) = (6, 0);
        for (var i = 0; i < 300; i++) sim.StepOnce();
        var copy = SaveFile.Load(D, SaveFile.Write(sim));
        Assert.Equal(1, copy.World.GetState(pen)!.Keep["cow"]);
        Assert.Equal("warm_clothes", copy.World.Settlers.First().Wears);
        Assert.Equal(w.Fish.Stock, copy.World.Fish.Stock);
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }

    [Fact]
    public void HerdsOfFormat36GiveMilkAndGetALarder()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 7);
        var w = sim.World;
        sim.StepOnce();
        var pen = w.AddBuilding("pen", w.Map.StartPosition + new Vec2(24, 10), 0, complete: true).Id;
        w.Livestock.Animals[1] = new Animal(1, "cow", Sex.Female, -90, w.GetBuilding(pen)!.Position) { Pen = pen };
        var model = JsonNode.Parse(SaveFile.ToJson(Snapshot.Capture(sim)))!.AsObject();
        foreach (var b in model["World"]!["Buildings"]!.AsArray().OfType<JsonObject>().Where(b => b["Def"]!.GetValue<string>() == "pen")) b["Output"] = null;
        model["World"]!.AsObject().Remove("Fish");
        SaveFile.Migrate(36, model);
        var old = Snapshot.Restore(D, model.Deserialize<SaveModel>(SaveFile.Json)!).World;
        Assert.True(HerdGoods.InMilk(old, old.Livestock.Animals[1], old.Day));
        Assert.Equal(D.Building("pen").Herding!.Larder, old.GetState(pen)!.Output!.Capacity);
    }
}
