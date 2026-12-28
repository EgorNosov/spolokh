using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Dung, oxen, the plough, the cart, mud and cobbles, the calf of the newly wed (stage С5, Х4).</summary>
public class OxTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly LivestockSettings L = D.Livestock;
    private static readonly Vec2 PenPos = new(70, 60);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Pen) Farm(string season, int settlers = 1, int wood = 0)
    {
        var f = new EconomyFixture(settlers: settlers, wood: wood, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 40, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        w.AddBuilding("house", new Vec2(48, 50), 0, complete: true);
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        w.GetState(pen)!.Level = 2;
        w.GetState(w.AddBuilding("haybarn", new Vec2(70, 80), 0, complete: true).Id)!.Storage!.Add("hay", 250);
        w.Creative.Season = D.Seasons.ToList().FindIndex(s => s.Id == season);
        ClimateTests.SetClimate(w, season);
        return (f, pen);
    }

    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day;

    private static Animal Add(EconomyFixture f, BuildingId pen, Sex sex = Sex.Male, double age = 90, double? trained = null)
    {
        var l = f.World.Livestock;
        var a = new Animal(l.NextId++, "cow", sex, Now(f) - age, PenPos + new Vec2(l.NextId % 3, 2)) { Pen = pen, Name = "А" + l.NextId, Ox = trained is not null, Trained = trained ?? 0 };
        l.Animals[a.Id] = a;
        return a;
    }

    private static (Animal A, Animal B) Pair(EconomyFixture f, BuildingId pen)
    {
        var pair = (Add(f, pen, trained: 1), Add(f, pen, trained: 1));
        OxRules.MatchUp(f.World);
        return pair;
    }

    /// <summary>The herder has nothing to do: the test is about others.</summary>
    private static void NoHerder(EconomyFixture f, BuildingId pen) => f.World.GetState(pen)!.WorkerLimit = 0;

    private static FieldState Field(EconomyFixture f, Vec2 at, double soil)
    {
        var field = f.World.GetState(f.World.AddBuilding("field", at, 0, complete: true).Id)!.Field!;
        field.Soil = soil;
        return field;
    }

    // ----- Dung -----

    [Fact]
    public void DungGathersWhileTheHerdIsAtHomeUpToAFullHeap()
    {
        var (f, pen) = Farm("winter", settlers: 0);
        for (var i = 0; i < 4; i++) Add(f, pen);
        f.World.GetState(pen)!.Input!.Add("hay", 60);
        f.Run(Day * 2);
        Assert.InRange(f.World.GetState(pen)!.Dung, 4, 5);
        f.World.GetState(pen)!.Dung = 79.9;
        f.Run(Day);
        Assert.Equal(80, f.World.GetState(pen)!.Dung, 6);
    }

    [Fact]
    public void FarmersBringDungToTheWeakestFallowFieldAndItGrowsStronger()
    {
        var (f, pen) = Farm("autumn", settlers: 2);
        NoHerder(f, pen);
        f.World.GetState(pen)!.Dung = 50;
        var (weak, good) = (Field(f, new Vec2(60, 30), 0.5), Field(f, new Vec2(80, 30), 0.99));
        f.World.AddBuilding("farm", new Vec2(60, 45), 0, complete: true);
        f.Run(Day);
        Assert.InRange(f.World.GetState(pen)!.Dung, 0, 15);
        Assert.InRange(weak.Soil, 0.72, 0.9); // 35–50 units on 144 m² and the rest of a day
        Assert.InRange(good.Soil, 0.99, 1);
    }

    [Fact]
    public void AGrowingFieldGetsNoDung()
    {
        var (f, pen) = Farm("summer", settlers: 2);
        NoHerder(f, pen);
        f.World.GetState(pen)!.Dung = 50;
        var field = Field(f, new Vec2(60, 30), 0.5);
        (field.Stage, field.Growing) = (FieldStage.Growing, "grain");
        f.World.AddBuilding("farm", new Vec2(60, 45), 0, complete: true);
        f.Run(Day * 0.8);
        Assert.Equal(50, f.World.GetState(pen)!.Dung);
        Assert.Equal(0.5, field.Soil);
    }

    // ----- Oxen -----

    [Fact]
    public void ABullIsBrokenToTheYokeALessonADayAndFindsAMate()
    {
        var (f, pen) = Farm("winter");
        var (old, a) = (Add(f, pen, trained: 1), Add(f, pen));
        f.World.GetState(pen)!.Input!.Add("hay", 60);
        f.Sim.Enqueue(new TrainOxCommand(a.Id));
        f.Run(Day * 2.5);
        Assert.True(a.Ox);
        Assert.InRange(a.Trained, 0.2, 0.4);
        Assert.Null(old.Mate);
        a.Trained = 0.95;
        f.RunUntil(() => OxRules.IsReady(a), Day * 2);
        Assert.Equal(old, OxRules.MateOf(f.World, a));
        Assert.Contains(f.World.EventLog, e => e.EventId == "ox_trained");
    }

    [Fact]
    public void TheOnlyBullOfTheCowsIsNotTakenForAnOx()
    {
        var (f, pen) = Farm("winter");
        Add(f, pen, Sex.Female);
        var bull = Add(f, pen);
        Assert.Null(OxRules.Candidate(f.World, pen, Now(f)));
        f.Sim.Enqueue(new TrainOxCommand(bull.Id));
        f.Run(1);
        Assert.False(bull.Ox);
        var second = Add(f, pen, age: 60);
        Assert.Equal(second, OxRules.Candidate(f.World, pen, Now(f)));
        var calf = Add(f, pen, age: 10);
        Assert.False(OxRules.CanTrain(f.World, calf, Now(f)));
    }

    [Fact]
    public void WhoLosesItsMateStartsAnewWithAnother()
    {
        var (f, pen) = Farm("winter", settlers: 0);
        var (a, b) = Pair(f, pen);
        a.Bond = b.Bond = 0.8;
        var c = Add(f, pen, trained: 1);
        OxRules.MatchUp(f.World);
        Assert.Equal((b.Id, 0.8, (int?)null), (a.Mate, a.Bond, c.Mate));
        f.World.Livestock.Animals.Remove(b.Id);
        OxRules.MatchUp(f.World);
        Assert.Equal((c.Id, a.Id, 0.0, 0.0), (a.Mate!.Value, c.Mate!.Value, a.Bond, c.Bond));
    }

    [Fact]
    public void OxenSireNoCalvesAndAreSlaughteredLast()
    {
        var (f, pen) = Farm("autumn", settlers: 0);
        var (a, b) = Pair(f, pen);
        var cow = Add(f, pen, Sex.Female);
        f.World.GetState(pen)!.Keep["cow"] = 2;
        Assert.Equal([cow], HerdGoods.Surplus(f.World, pen, Now(f)));
        Assert.False(OxRules.IsSire(f.World, a, Now(f)) || OxRules.IsSire(f.World, b, Now(f)));
    }

    // ----- The plough -----

    private static (double Seconds, FieldState Field, Animal? Ox) Sow(bool oxen, double bond = 0)
    {
        var (f, pen) = Farm("spring");
        NoHerder(f, pen);
        f.World.AddToStorages("grain", 40, EconomyFixture.StorePos);
        Animal? ox = null;
        if (oxen)
        {
            var (a, b) = Pair(f, pen);
            a.Bond = b.Bond = bond;
            ox = a;
        }
        var field = Field(f, new Vec2(60, 30), 1);
        f.World.AddBuilding("farm", new Vec2(60, 45), 0, complete: true);
        bool Works() => f.World.Settlers.Any(s => s is { StepStarted: true, CurrentStep.Kind: StepKind.Sow });
        f.RunUntil(Works, Day);
        if (oxen) Assert.Single(f.World.Livestock.Teams);
        var time = f.RunUntil(() => field.Stage == FieldStage.Growing, Day);
        if (oxen) f.RunUntil(() => f.World.Livestock.Teams.Count == 0, 60); // let go when there is no more to plough
        return (time, field, ox);
    }

    [Fact]
    public void BehindThePloughAFieldIsSownFasterAndBearsMore()
    {
        var (hand, plough, used) = (Sow(false), Sow(true), Sow(true, bond: 1));
        Assert.Equal(L.Oxen.Plough, hand.Seconds / plough.Seconds, 0.1);
        Assert.Equal(L.Oxen.Plough * (1 + L.Oxen.Bond), hand.Seconds / used.Seconds, 0.15);
        Assert.Equal((1.0, L.Oxen.Yield), (hand.Field.Sown, plough.Field.Sown));
        Assert.True(plough.Ox!.Bond > 0, "they grow used to each other at work");
    }

    [Fact]
    public void ThePloughGoesUpAndDownTheField()
    {
        var land = new OrientedRect(new Vec2(50, 50), 12, 12, 0);
        var last = OxRules.Furrow(land, 0);
        for (var t = 0.0; t <= 1; t += 0.01)
        {
            var p = OxRules.Furrow(land, t);
            Assert.True(land.Contains(p), $"{t}: {p}");
            Assert.True(p.DistanceTo(last) < 0.6, $"{t}: a jump of {p.DistanceTo(last)}");
            last = p;
        }
    }

    // ----- The cart -----

    private static (EconomyFixture F, BuildingId Pen, BuildingId Shed) Cart(int wood = 0, bool oxen = true)
    {
        var (f, pen) = Farm("summer", settlers: 4, wood: wood);
        NoHerder(f, pen);
        foreach (var b in f.World.Buildings.Where(b => b.DefId == "haybarn")) f.World.GetState(b.Id)!.WorkerLimit = 0;
        var shed = f.World.AddBuilding("cart_shed", new Vec2(55, 75), 0, complete: true).Id;
        if (oxen) Pair(f, pen);
        return (f, pen, shed);
    }

    [Fact]
    public void ACartBringsAllMaterialsToASiteAtOnce()
    {
        var (f, _, _) = Cart(wood: 60);
        f.RunUntil(() => f.World.Buildings.Any(b => b.DefId == "cart_shed" && f.World.GetState(b.Id) is { Status: WorkStatus.NoLoads, Workers.Count: 1 }) && f.World.Settlers.Any(s => s.Workplace is not null && s.Activity == SettlerActivity.Waiting), Day);
        var site = f.World.AddBuilding("tavern", new Vec2(90, 40), 0, complete: false).Id;
        f.RunUntil(() => f.World.Settlers.Any(s => s is { CargoAmount: > 10, CurrentStep.Building: { } to } && to == site || s.CargoAmount > 10 && s.CurrentStep is { Kind: StepKind.MoveTo }), Day);
        var driver = f.World.Settlers.First(s => s.CargoAmount > 10);
        Assert.True(OxRules.TeamOf(f.World, driver)!.Cart);
        var loaded = driver.CargoAmount;
        f.RunUntil(() => !driver.HasCargo, Day);
        Assert.True(f.World.GetState(site) is { IsComplete: true } || f.World.GetState(site)!.Site!.Delivered["wood"] >= loaded);
    }

    [Fact]
    public void ACartGathersSeveralCocksOnOneWay()
    {
        var (f, _, _) = Cart();
        for (var i = 0; i < 4; i++) f.World.Livestock.Cocks[i + 1] = new HayCock(i + 1, new Vec2(90 + i * 5, 90), 9) { Dry = 1 };
        var before = f.Stock("hay");
        f.RunUntil(() => f.World.Settlers.Any(s => s.CargoAmount == 36), Day);
        Assert.Empty(f.World.Livestock.Cocks);
        f.RunUntil(() => f.Stock("hay") >= before + 36, Day);
    }

    [Fact]
    public void ACartTakesDungToTheFields()
    {
        var (f, pen, _) = Cart();
        f.World.GetState(pen)!.Dung = 60;
        var field = Field(f, new Vec2(90, 40), 0.4);
        f.RunUntil(() => field.Soil > 0.6, Day);
        Assert.InRange(field.Soil, 0.67, 0.7);
        Assert.InRange(f.World.GetState(pen)!.Dung, 19, 22);
    }

    [Fact]
    public void WithoutOxenTheCartStandsAndNobodyIsKeptThere()
    {
        var (f, _, shed) = Cart(wood: 60, oxen: false);
        f.World.AddBuilding("tavern", new Vec2(90, 40), 0, complete: false);
        f.Run(20);
        Assert.Equal(WorkStatus.NoOxen, f.World.GetState(shed)!.Status);
        Assert.Empty(f.World.GetState(shed)!.Workers);
    }

    [Fact]
    public void HungryOxenAreLeftToGraze()
    {
        var (f, pen, _) = Cart(wood: 60);
        foreach (var a in f.World.Livestock.Animals.Values) a.Satiety = 0.1;
        Assert.Null(OxRules.Free(f.World, f.World.Settlers.First(), double.MaxValue));
    }

    // ----- Mud and cobbles -----

    [Fact]
    public void MudHoldsACartOnDirtButNotOnCobbles()
    {
        var f = new EconomyFixture(settlers: 0, wood: 0, stone: 40, forest: false);
        var w = f.World;
        w.AddRoad("dirt_road", new Vec2(20, 30), new Vec2(60, 30));
        w.AddRoad("cobbled_road", new Vec2(20, 90), new Vec2(60, 90));
        var team = new OxTeam(1, 2) { Cart = true };
        double At(double y) => OxRules.Speed(w, team, new Vec2(40, y));
        w.Climate.Wet = 0;
        Assert.Equal((L.Oxen.Speed, L.Oxen.Speed, L.Oxen.Speed), (At(30), At(50), At(90)));
        w.Climate.Wet = 1;
        Assert.Equal(L.Oxen.Speed / (1 + L.Cart.MudRoad), At(30), 6);
        Assert.Equal(L.Oxen.Speed / (1 + L.Cart.MudOpen), At(50), 6);
        Assert.Equal(L.Oxen.Speed, At(90), 6);
        team.Cart = false;
        Assert.Equal(L.Oxen.Speed, At(50), 6);
    }

    [Fact]
    public void CobblesTakeStoneAndCoverADirtRoad()
    {
        var f = new EconomyFixture(settlers: 0, wood: 0, stone: 25, forest: false);
        var w = f.World;
        var (a, b) = (new Vec2(60, 30), new Vec2(100, 30));
        f.Sim.Enqueue(new PlaceRoadCommand("dirt_road", a, b));
        f.Run(1);
        Assert.Equal((1, 25), (w.RoadCount, f.Stock("stone")));
        f.Sim.Enqueue(new PlaceRoadCommand("cobbled_road", a, b));
        f.Run(1);
        Assert.Equal((2, 5), (w.RoadCount, f.Stock("stone")));
        Assert.True(w.RoadUnder(new Vec2(80, 30))!.Paved);
        Assert.Equal(PlacementError.NotEnoughResources, w.CheckRoadPlacement("cobbled_road", a, b));
        f.Sim.Enqueue(new DemolishRoadCommand(w.Roads.Last().Id));
        f.Run(1);
        Assert.Equal((1, 5 + (int)(20 * D.Population.DemolishRefund)), (w.RoadCount, f.Stock("stone")));
        Assert.False(w.RoadUnder(new Vec2(80, 30))!.Paved);
    }

    // ----- A calf for the newly wed -----

    [Fact]
    public void ACoupleGetsACalfAndIsSorryToLoseIt()
    {
        var (f, pen) = Farm("summer", settlers: 0);
        var w = f.World;
        var bride = w.AddSettler("human", new Vec2(40, 70), Sex.Female, [22, 22]);
        var groom = w.AddSettler("human", new Vec2(42, 70), Sex.Male, [24, 24]);
        (bride.Betrothed, groom.Betrothed) = (groom.Id.Value, bride.Id.Value);
        bride.WeddingDay = groom.WeddingDay = 1;
        var (cow, calf) = (Add(f, pen, Sex.Female), Add(f, pen, Sex.Female, age: 5));
        f.RunUntil(() => w.Wedding is not null, Day * 2);
        Assert.Equal(bride.Id.Value, calf.Owner);
        Assert.Null(cow.Owner);
        Assert.Equal([bride, groom], OxRules.OwnersOf(w, calf).OrderBy(s => s.Id.Value));
        Assert.Contains(w.EventLog, e => e.EventId == "calf_given");
        Assert.Null(OxRules.CalfFor(w, Now(f)));
        HerdGoods.Lose(w, calf, leavesHide: false);
        Assert.True(bride.Grief > 0 && groom.Grief > 0);
    }

    // ----- Saves -----

    [Fact]
    public void ATeamOnTheWayIsSavedAndGoesOnTheSame()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 7);
        var w = sim.World;
        for (var i = 0; i < 40; i++) sim.StepOnce();
        Vec2 Near(string def, double from)
        {
            for (var r = from; ; r += 3)
                for (var a = 0.0; a < 6.2; a += 0.5)
                    if (w.Map.StartPosition + new Vec2(Math.Cos(a), Math.Sin(a)) * r is var p && w.CheckBuildingPlacement(def, p, 0) == PlacementError.None) return p;
        }
        var pen = w.AddBuilding("pen", Near("pen", 15), 0, complete: true).Id;
        w.AddBuilding("cart_shed", Near("cart_shed", 15), 0, complete: true);
        w.GetState(pen)!.Dung = 12.5;
        for (var i = 0; i < 2; i++)
            w.Livestock.Animals[w.Livestock.NextId] = new Animal(w.Livestock.NextId++, "cow", Sex.Male, -90, w.GetBuilding(pen)!.Position) { Pen = pen, Ox = true, Trained = 1, Owner = 3 };
        OxRules.MatchUp(w);
        w.AddToStorages("wood", 60, w.Map.StartPosition);
        w.AddBuilding("tavern", Near("tavern", 15), 0, complete: false);
        for (var i = 0; i < 6000 && !w.Livestock.Teams.Values.Any(t => t.Cart); i++) sim.StepOnce();
        Assert.Single(w.Livestock.Teams);
        var copy = SaveFile.Load(D, SaveFile.Write(sim));
        Assert.Single(copy.World.Livestock.Teams);
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }
}
