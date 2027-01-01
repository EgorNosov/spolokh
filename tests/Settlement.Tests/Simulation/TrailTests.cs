using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Roads;
using Settlement.Simulation.Systems;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Paths people tread, buildings on dirt roads, and the warning about closed ways.</summary>
public class TrailTests
{
    private static EconomyFixture Empty() => new(0, forest: false, defs: TestData.Lossless);

    private static void Tread(EconomyFixture f, Vec2 at, double wear)
    {
        var (x, y) = f.World.Nav.CellOf(at);
        f.World.Tread(x, y, wear / f.World.Defs.Trails.Tread);
    }

    private static void NextDay(EconomyFixture f, int days = 1)
    {
        f.World.Trails.Day = f.World.Day - days;
        new TrailSystem().Tick(new SimContext(f.World, new(), 10, 0.1));
    }

    private static readonly Vec2 Spot = new(20.5, 20.5);

    [Fact]
    public void AWayWalkedOftenBecomesAPathAndThenARoad()
    {
        var f = Empty();
        var w = f.World;
        var (x, y) = w.Nav.CellOf(Spot);
        var plain = w.Nav.Cost(x, y);
        Tread(f, Spot, 0.4);
        Assert.Equal(plain, w.Nav.Cost(x, y)); // looked at once a day
        NextDay(f);
        Assert.Equal(1, w.TrailAt(Spot).Stage);
        Assert.Equal(plain / w.Defs.Trails.Speed[0], w.Nav.Cost(x, y), 3);
        Tread(f, Spot, 0.6);
        NextDay(f);
        Assert.Equal(2, w.TrailAt(Spot).Stage);
        Assert.Equal(plain / w.Defs.Trails.Speed[1], w.Nav.Cost(x, y), 3);
        w.Climate.SnowStage = 2;
        w.RefreshCover();
        Assert.Equal(plain / w.Defs.Trails.Speed[1], w.Nav.Cost(x, y), 3); // snow is trodden down there
    }

    [Fact]
    public void AnUnusedPathGrowsOverButNotInWinter()
    {
        var f = Empty();
        var w = f.World;
        Tread(f, Spot, 0.5);
        w.Climate.Season = w.Defs.Seasons.ToList().FindIndex(s => s.Id == "winter");
        NextDay(f, 10);
        Assert.Equal(0.5, w.TrailAt(Spot).Wear, 6);
        w.Climate.Season = w.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer");
        NextDay(f, 5);
        Assert.InRange(w.TrailAt(Spot).Wear, 0.3, 0.45);
        NextDay(f, 40);
        Assert.Empty(w.Trails.All);
    }

    [Fact]
    public void AStageIsKeptALittleBelowItsLimit()
    {
        var rules = TestData.Lossless.Trails;
        Assert.Equal(0, TrailSystem.StageOf(rules, 0.27, 0));
        Assert.Equal(1, TrailSystem.StageOf(rules, 0.27, 1));
        Assert.Equal(0, TrailSystem.StageOf(rules, 0.2, 1));
        Assert.Equal(2, TrailSystem.StageOf(rules, 0.7, 2));
        Assert.Equal(1, TrailSystem.StageOf(rules, 0.7, 1));
    }

    [Fact]
    public void PeopleGoingAboutTheirDayTreadTheGround()
    {
        var f = new EconomyFixture(4, forest: false);
        f.World.AddBuilding("well", new Vec2(70, 40), 0, complete: true);
        f.Run(400);
        Assert.NotEmpty(f.World.Trails.All);
        Assert.All(f.World.Trails.All, t => Assert.True(f.World.CanBeTrodden(t.Key)));
    }

    [Fact]
    public void RoadsAndBuildingsAreNotTrodden()
    {
        var f = Empty();
        f.World.AddRoad("dirt_road", new Vec2(10, 20), new Vec2(30, 20));
        Tread(f, new Vec2(20.5, 20.5), 1);
        Assert.Empty(f.World.Trails.All);
        Tread(f, new Vec2(20.5, 30.5), 1);
        f.World.AddBuilding("house", new Vec2(20, 30), 0, complete: true);
        Assert.Equal(0, f.World.TrailAt(new Vec2(20.5, 30.5)).Stage);
        NextDay(f);
        Assert.Empty(f.World.Trails.All);
    }

    [Fact]
    public void PathsAreSavedAndOldSavesHaveNone()
    {
        var sim = new GameSimulation(TestData.Defs, 5);
        for (var i = 0; i < 4000; i++) sim.StepOnce();
        var w = sim.World;
        var most = w.Trails.All.First(t => w.CanBeTrodden(t.Key)).Key;
        var (x, y) = (most % w.Map.Width, most / w.Map.Width);
        w.Tread(x, y, 0.5 / w.Defs.Trails.Tread);
        w.Trails.Day = w.Day - 1;
        new TrailSystem().Tick(new SimContext(w, new(), 10, 0.1));
        Assert.Equal(1, w.TrailAt(x, y).Stage);
        var back = SaveFile.Load(TestData.Defs, SaveFile.Write(sim)).World;
        Assert.Equal(w.Trails.All, back.Trails.All);
        Assert.Equal(w.Nav.Cost(x, y), back.Nav.Cost(x, y));
        var old = new System.Text.Json.Nodes.JsonObject { ["World"] = new System.Text.Json.Nodes.JsonObject { ["Day"] = 9L } };
        SaveFile.Migrate(42, old);
        Assert.Equal(9L, old["World"]!["Trails"]!["Day"]!.GetValue<long>());
    }

    [Fact]
    public void ADirtRoadNobodyWalksGrowsOverSlowlyAndCobblesDoNot()
    {
        var f = Empty();
        var w = f.World;
        var dirt = w.AddRoad("dirt_road", new Vec2(10, 20), new Vec2(30, 20)).Id;
        var paved = w.AddRoad("cobbled_road", new Vec2(10, 60), new Vec2(30, 60)).Id;
        var gone = new List<RoadOvergrown>();
        var (x, y) = w.Nav.CellOf(new Vec2(20.5, 20.5));
        var fresh = w.Nav.Cost(x, y);
        var bus = new Settlement.Core.Events.EventBus();
        bus.Subscribe<RoadOvergrown>(gone.Add);
        void Days(int n) { for (var i = 0; i < n; i++) { w.Trails.Day = w.Day - 1; new TrailSystem().Tick(new SimContext(w, bus, 10, 0.1)); } bus.Flush(); }
        var life = (int)Math.Ceiling(1 / w.Defs.Trails.RoadFade);
        w.Climate.Season = w.Defs.Seasons.ToList().FindIndex(s => s.Id == "winter");
        Days(10);
        Assert.Equal(1, w.RoadUse(dirt));
        w.Climate.Season = w.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer");
        Days(life * 7 / 10);
        Assert.True(w.OvergrownStage(dirt) >= 1);
        Assert.True(w.Nav.Cost(x, y) > fresh);
        Assert.Equal(1, w.RoadUse(paved));
        // Feet keep it.
        var before = w.RoadUse(dirt);
        for (var i = 0; i < 400; i++) w.Tread(x, y);
        Assert.True(w.RoadUse(dirt) > before);
        Assert.InRange(before, 0.1, 0.4);
        Days(life * 2);
        Assert.Null(w.RoadUnder(new Vec2(20.5, 20.5)));
        Assert.Equal(dirt, gone.Single().Id);
        Assert.NotNull(w.RoadUnder(new Vec2(20.5, 60.5)));
    }

    [Fact]
    public void HowMuchARoadIsUsedIsSaved()
    {
        var sim = new GameSimulation(TestData.Defs, 5);
        var w = sim.World;
        var c = w.Map.StartPosition;
        var road = w.AddRoad("dirt_road", c + new Vec2(-12, 14), c + new Vec2(12, 14)).Id;
        w.GrowOverRoads(0.7);
        Assert.Equal(0.3, w.RoadUse(road), 6);
        var back = SaveFile.Load(TestData.Defs, SaveFile.Write(sim)).World;
        Assert.Equal(0.3, back.RoadUse(road), 6);
        Assert.Equal(w.OvergrownStage(road), back.OvergrownStage(road));
    }

    [Fact]
    public void AHerdTreadsItsWayToThePasture()
    {
        // The pasture is another one each day here, all around; still the ways by the gate are trodden bare.
        int Trodden(int cows)
        {
            var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
            var w = f.World;
            w.ThreatsEnabled = false;
            w.AddToStorages("bread", 50, EconomyFixture.StorePos);
            w.AddBuilding("well", new Vec2(30, 74), 0, complete: true);
            w.AddBuilding("house", new Vec2(46, 84), 0, complete: true);
            ClimateTests.SetClimate(w, "summer", "clear");
            var pen = w.AddBuilding("pen", new Vec2(80, 60), 0, complete: true).Id;
            for (var i = 0; i < cows; i++)
            {
                var l = w.Livestock;
                l.Animals[l.NextId] = new Settlement.Simulation.Livestock.Animal(l.NextId, "cow", Settlement.Core.Defs.Sex.Female, -40, w.AccessPoint(pen)!.Value) { Pen = pen, Satiety = 0.5 };
                l.NextId++;
            }
            for (var d = 0; d < 8; d++) { f.Run(300); ClimateTests.SetClimate(w, "summer", "clear"); }
            return w.Trails.All.Count(t => t.Value.Stage > 0);
        }
        Assert.True(Trodden(6) > 0);
        Assert.Equal(0, Trodden(1));
    }

    [Fact]
    public void ABuildingTakesOnlyThePartOfADirtRoadUnderIt()
    {
        var f = Empty();
        var w = f.World;
        w.AddRoad("dirt_road", new Vec2(10, 20), new Vec2(70, 20));
        var cut = 0;
        f.Sim.Events.Subscribe<RoadsCut>(_ => cut++);
        var plot = w.BuildingFootprint(w.Defs.Building("house"), new Vec2(40, 21), 0.4);
        Assert.Contains("Дорогу", PassageText.Roads(w, w.Defs.Building("house"), plot));
        f.Sim.Enqueue(new PlaceBuildingCommand("house", new Vec2(40, 21), 0.4));
        f.Run(1);
        Assert.Equal(1, cut);
        Assert.Equal(2, w.RoadCount);
        Assert.All(w.Roads, r => Assert.False(r.Footprint.Intersects(plot)));
        Assert.InRange(60 - w.Roads.Sum(r => r.Start.DistanceTo(r.End)), 6, 14); // the rest of it lies on
        Assert.NotNull(w.RoadUnder(new Vec2(12, 20)));
        Assert.NotNull(w.RoadUnder(new Vec2(68, 20)));
    }

    [Fact]
    public void AShortPieceIsNotLeftAndARoadBesideStays()
    {
        var f = Empty();
        var w = f.World;
        w.AddRoad("dirt_road", new Vec2(36, 20), new Vec2(60, 20));
        w.AddRoad("dirt_road", new Vec2(10, 40), new Vec2(70, 40));
        w.CutRoads(w.Defs.Building("house"), w.BuildingFootprint(w.Defs.Building("house"), new Vec2(40, 20), 0));
        Assert.Equal(2, w.RoadCount);
        Assert.Contains(w.Roads, r => r.Start == new Vec2(10, 40) && r.End == new Vec2(70, 40));
    }

    [Fact]
    public void WallsStopAtARoadAndAGateStandsOverIt()
    {
        var w = Empty().World;
        w.AddRoad("cobbled_road", new Vec2(10, 20), new Vec2(70, 20));
        w.AddRoad("dirt_road", new Vec2(10, 90), new Vec2(70, 90));
        var wall = w.Defs.Buildings.First(b => b.Wall && !b.Gate);
        var gate = w.Defs.Buildings.First(b => b.Gate);
        foreach (var d in (Settlement.Core.Defs.BuildingDef[])[wall, gate]) if (d.RequiresTech is { } tech) w.Research.Done.Add(tech);
        Assert.Equal(PlacementError.OverlapsRoad, w.CheckBuildingPlacement(wall.Id, new Vec2(41, 91), 0));
        Assert.Equal(PlacementError.None, w.CheckBuildingPlacement(gate.Id, new Vec2(41, 91), 0));
        Assert.Equal(PlacementError.None, w.CheckBuildingPlacement(gate.Id, new Vec2(41, 21), 0));
        Assert.False(w.CutRoads(gate, w.BuildingFootprint(gate, new Vec2(41, 91), 0)));
    }

    [Fact]
    public void ClosingTheOnlyWayOutIsForetold()
    {
        var f = Empty();
        var w = f.World;
        // A house in a yard of storehouses, open only below.
        var house = w.AddBuilding("house", new Vec2(40, 100), 0, complete: true);
        var d = w.Defs.Building("house");
        double sx = d.Width, sy = d.Depth;
        foreach (var (x, y) in ((double, double)[])[(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (1, 1)])
            w.AddBuilding("house", new Vec2(40 + x * sx, 100 + y * sy + (y > 0 ? 4 : 0)), 0, complete: true);
        w.AddBuilding("house", new Vec2(40 - 2 * sx, 100 + sy), 0, complete: true);
        w.AddBuilding("house", new Vec2(40 + 2 * sx, 100 + sy), 0, complete: true);
        Assert.NotNull(w.AccessPoint(house.Id));
        var lid = w.BuildingFootprint(d, new Vec2(40, 100 + sy + 4), 0);
        var (closed, _) = PassageRules.Check(w, d, lid);
        Assert.Contains(closed, b => b.Id == house.Id);
        Assert.Contains("Закриє прохід", PassageText.Placement(w, d, lid));
        Assert.Equal("", PassageText.Placement(w, d, w.BuildingFootprint(d, new Vec2(90, 20), 0)));
        // A field can be walked over: it closes nothing.
        var field = w.Defs.Buildings.First(b => b.Walkable);
        Assert.Empty(PassageRules.Check(w, field, lid).Closed);
    }
}
