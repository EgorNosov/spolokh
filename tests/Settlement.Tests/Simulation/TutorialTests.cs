using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The first game, the advice and what a building is for (stage «Перші кроки»).</summary>
public class TutorialTests
{
    private static GameSimulation New()
    {
        var t = TestData.Defs.Tutorial;
        return new GameSimulation(TestData.Defs, t.Seed, race: t.Race, difficulty: t.Difficulty, tutorial: true);
    }

    private static void Steps(GameSimulation sim, int ticks) { for (var i = 0; i < ticks; i++) sim.StepOnce(); }

    [Fact]
    public void ItBeginsInPeaceAndWaitsForTheButton()
    {
        var sim = New();
        Assert.False(sim.World.ThreatsEnabled);
        var first = TutorialRules.Current(sim.World)!;
        Assert.Empty(first.Goals);
        Steps(sim, 50);
        Assert.Equal(first, TutorialRules.Current(sim.World));
        sim.Enqueue(new NextTutorialStepCommand());
        Steps(sim, 1);
        Assert.Equal("houses", TutorialRules.Current(sim.World)!.Id);
        // The button does not help over a step that asks for something.
        sim.Enqueue(new NextTutorialStepCommand());
        Steps(sim, 10);
        Assert.Equal("houses", TutorialRules.Current(sim.World)!.Id);
    }

    [Fact]
    public void AStepIsOverWhenItsGoalsAreMet()
    {
        var sim = New();
        sim.Enqueue(new NextTutorialStepCommand());
        Steps(sim, 1);
        var start = sim.World.Map.StartPosition;
        sim.World.AddBuilding("house", start + new Vec2(-14, 14), 0, complete: true);
        Steps(sim, 10);
        Assert.Equal("houses", TutorialRules.Current(sim.World)!.Id);
        sim.World.AddBuilding("house", start + new Vec2(-4, 14), 0, complete: true);
        Steps(sim, 10);
        Assert.Equal("wood", TutorialRules.Current(sim.World)!.Id);
    }

    [Fact]
    public void LeavingItBringsTheDangersBack()
    {
        var sim = New();
        sim.Enqueue(new EndTutorialCommand());
        Steps(sim, 1);
        Assert.Null(TutorialRules.Current(sim.World));
        Assert.True(sim.World.ThreatsEnabled);
    }

    [Fact]
    public void AnOrdinaryGameHasNoTutorialAndTheStepIsSaved()
    {
        Assert.Null(TutorialRules.Current(new GameSimulation(TestData.Defs, 3).World));
        var sim = New();
        sim.Enqueue(new NextTutorialStepCommand());
        Steps(sim, 5);
        var copy = SaveFile.Load(TestData.Defs, SaveFile.Write(sim));
        Assert.Equal("houses", TutorialRules.Current(copy.World)!.Id);
        Assert.False(copy.World.ThreatsEnabled);
    }

    /// <summary>Somebody who only does what is asked, at the first place that will do, gets to the end before the first winter.</summary>
    [Fact]
    public void WhoeverDoesWhatItSaysReachesTheEnd()
    {
        var sim = New();
        var w = sim.World;
        var reached = new List<string>();
        for (var i = 0; i < 36 * 3000 && TutorialRules.Current(w) is { } step; i += 50)
        {
            if (reached.LastOrDefault() != step.Id) reached.Add(step.Id);
            if (step.Goals.Count == 0) sim.Enqueue(new NextTutorialStepCommand());
            foreach (var g in step.Goals.Where(g => g.OfBuilding))
                if (w.Buildings.Count(b => b.DefId == g.Id) < g.Count && Spot(w, g.Id) is { } at) sim.Enqueue(new PlaceBuildingCommand(g.Id, at, 0));
            Steps(sim, 50);
        }
        Assert.True(TutorialRules.Current(w) is null, $"day {w.Day}, stuck at {reached.Last()}: wood {w.StockTotal("wood")}, stone {w.StockTotal("stone")}, grain {w.StockTotal("grain")}, {string.Join(", ", w.Buildings.Select(b => $"{b.DefId} {w.IsComplete(b.Id)} {w.GetState(b.Id)!.Status}"))}");
        Assert.Equal(w.Defs.Tutorial.Steps.Select(s => s.Id), reached);
        Assert.True(w.SettlerCount >= 8, $"{w.SettlerCount} people");
        Assert.InRange(w.Day, 1, 30);
    }

    private static Vec2? Spot(GameWorld w, string id)
    {
        var harvest = w.Defs.Building(id).Harvest;
        for (var ring = 14.0; ring < 160; ring += 4)
        for (var k = 0; k < 24; k++)
        {
            var p = w.Map.StartPosition + new Vec2(Math.Cos(k * Math.Tau / 24), Math.Sin(k * Math.Tau / 24)) * ring;
            if (w.CheckBuildingPlacement(id, p, 0) != PlacementError.None || w.Buildings.Any(b => b.Position.DistanceTo(p) < 13)) continue;
            if (harvest is { Hunting: true } hunt ? WildlifeRules.Around(w, p, hunt.Radius).Stock > 40 : harvest is null || Deposits(w, p, harvest.Resource, harvest.Radius * 0.7) >= 6) return p;
        }
        return null;
    }

    private static int Deposits(GameWorld w, Vec2 at, string resource, double radius)
    {
        var (n, reach) = (0, (int)(radius / w.Map.CellSize));
        var (cx, cy) = w.Map.CellOf(at);
        for (var y = cy - reach; y <= cy + reach; y++)
        for (var x = cx - reach; x <= cx + reach; x++)
            if (w.Map.InBounds(x, y) && w.Map.Deposits.HasDeposit(x, y) && w.Defs.Resources[w.Map.Deposits.ResourceAt(x, y)].Id == resource && w.Map.CellCenter(x, y).DistanceTo(at) <= radius) n++;
        return n;
    }

    [Fact]
    public void TheAdviceNamesTheMostPressingWant()
    {
        var sim = new GameSimulation(TestData.Defs, 777);
        var w = sim.World;
        Assert.Equal("homes", Advisor.Of(w)!.Id);
        // Once it is being built, the next thing comes.
        w.AddBuilding("house", w.Map.StartPosition + new Vec2(-14, 14), 0);
        Assert.Equal("wood", Advisor.Of(w)!.Id);
        w.Creative.Enabled = true;
        Assert.Null(Advisor.Of(w));
    }

    [Fact]
    public void BeforeWinterItSpeaksOfFirewood()
    {
        var f = new EconomyFixture(settlers: 6, wood: 100, forest: true);
        var w = f.World;
        foreach (var (id, x) in new[] { ("well", 20.0), ("woodcutter", 70.0), ("gatherer", 60.0) }) w.AddBuilding(id, new Vec2(x, 40), 0, complete: true);
        w.AddBuilding("house", new Vec2(20, 80), 0, complete: true);
        w.AddBuilding("house", new Vec2(32, 80), 0, complete: true);
        w.AddToStorages("bread", 390 - w.StockTotal("wood") - w.StockTotal("stone"), EconomyFixture.StorePos);
        w.AddBuilding("storehouse", new Vec2(40, 100), 0, complete: true);
        w.AddToStorages("bread", 300, new Vec2(40, 100));
        f.Run(20);
        Assert.NotEqual("firewood", Advisor.Of(w)?.Id);
        w.Day = 30;
        var advice = Advisor.Of(w);
        Assert.True(advice is { Id: "firewood", Building: "woodshed" }, $"{advice}");
        Assert.Contains("До зими", advice.Text);
        w.AddToStorages("firewood", 200, EconomyFixture.StorePos);
        Assert.NotEqual("firewood", Advisor.Of(w)?.Id);
    }

    [Fact]
    public void InAFamineItSpeaksOfTheSeed()
    {
        var f = new EconomyFixture(settlers: 6, wood: 100, forest: true);
        var w = f.World;
        w.AddBuilding("well", new Vec2(20, 40), 0, complete: true);
        w.AddBuilding("field", new Vec2(70, 80), 0, complete: true);
        w.AddBuilding("mill", new Vec2(20, 80), 0, complete: true);
        w.AddToStorages("grain", 20, EconomyFixture.StorePos);
        f.Sim.Enqueue(new SetFieldCropCommand(w.Buildings.Single(b => b.DefId == "field").Id, "wheat"));
        f.Run(1);
        Assert.True(SoilRules.SeedKept(w, "grain") > 0);
        Assert.NotEqual("seed-eat", Advisor.Of(w)?.Id);
        w.Famine = true;
        var advice = Advisor.Of(w);
        Assert.True(advice is { Id: "seed-eat", Building: null }, $"{advice}");
        Assert.Contains($"{Math.Min(20, SoilRules.SeedKept(w, "grain"))}", advice.Text);
        w.EatSeed = true;
        Assert.NotEqual("seed-eat", Advisor.Of(w)?.Id);
        w.Famine = false;
        Assert.NotEqual("seed-keep", Advisor.Of(w)?.Id); // there is hardly any food yet
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        Assert.Equal("seed-keep", Advisor.Of(w)?.Id);
        w.EatSeed = false;
        Assert.NotEqual("seed-keep", Advisor.Of(w)?.Id);
    }

    [Fact]
    public void TheOnlyMillGoesBeforeOtherSitesWhenBreadRunsOut()
    {
        var f = new EconomyFixture(settlers: 4, wood: 100, forest: true);
        var w = f.World;
        foreach (var (id, x) in new[] { ("well", 20.0), ("woodcutter", 70.0), ("gatherer", 60.0) }) w.AddBuilding(id, new Vec2(x, 40), 0, complete: true);
        w.AddBuilding("house", new Vec2(20, 80), 0, complete: true);
        w.AddToStorages("grain", 100, EconomyFixture.StorePos);
        f.Run(1);
        var mill = w.AddBuilding("mill", new Vec2(40, 100), 0);
        Assert.NotEqual("chain", Advisor.Of(w)?.Id); // nothing else is being built
        w.AddBuilding("tavern", new Vec2(90, 90), 0);
        Assert.True(Advisor.Of(w) is { Id: "chain" } a && a.Text.Contains("Млин"), $"{Advisor.Of(w)}");
        w.GetState(mill.Id)!.Priority = BuildingState.MaxPriority;
        Assert.NotEqual("chain", Advisor.Of(w)?.Id);
    }

    [Fact]
    public void TheHerderIsAnnouncedInTime()
    {
        var f = new EconomyFixture(settlers: 10, wood: 100, forest: true);
        var w = f.World;
        foreach (var (id, x) in new[] { ("well", 20.0), ("woodcutter", 70.0), ("gatherer", 60.0) }) w.AddBuilding(id, new Vec2(x, 40), 0, complete: true);
        for (var i = 0; i < 3; i++) w.AddBuilding("house", new Vec2(20 + 12 * i, 80), 0, complete: true);
        var store = new Vec2(40, 104);
        w.AddBuilding("storehouse", store, 0, complete: true);
        w.AddToStorages("bread", 400, store);
        w.AddBuilding("storehouse", new Vec2(60, 104), 0, complete: true);
        w.AddToStorages("cheese", 300, new Vec2(60, 104));
        f.Run(20);
        Assert.NotEqual("pen-early", Advisor.Of(w)?.Id);
        w.Day = TestData.Defs.Livestock.Drover.Days[0] - 3;
        w.AddToStorages("firewood", 100, EconomyFixture.StorePos);
        Assert.True(Advisor.Of(w) is { Id: "pen-early", Building: "pen" } a && a.Text.Contains("за 3"), $"{Advisor.Of(w)}");
        w.AddBuilding("pen", new Vec2(100, 100), 0);
        Assert.NotEqual("pen-early", Advisor.Of(w)?.Id);
    }

    [Fact]
    public void RepairsThatWaitForStoneAreTold()
    {
        var f = new EconomyFixture(settlers: 4, wood: 100, forest: true);
        var w = f.World;
        foreach (var (id, x) in new[] { ("well", 20.0), ("woodcutter", 70.0), ("gatherer", 60.0) }) w.AddBuilding(id, new Vec2(x, 40), 0, complete: true);
        w.AddBuilding("house", new Vec2(20, 80), 0, complete: true);
        var store = w.AddBuilding("storehouse", new Vec2(40, 100), 0, complete: true);
        w.AddToStorages("bread", 200, new Vec2(40, 100));
        while (w.StockTotal("stone") > 0) Assert.True(w.TakeFromStorages("stone", w.StockTotal("stone"), EconomyFixture.StorePos) > 0);
        f.Run(1);
        Assert.NotEqual("stone", Advisor.Of(w)?.Id);
        w.GetState(store.Id)!.Wear = 0.7;
        f.Run(3);
        Assert.NotNull(w.GetState(store.Id)!.Repair);
        Assert.True(Advisor.Of(w) is { Id: "stone", Building: "quarry" }, $"{Advisor.Of(w)}");
        // One that has nothing to dig is no help; one that works is.
        var quarry = w.AddBuilding("quarry", new Vec2(90, 90), 0, complete: true);
        w.GetState(quarry.Id)!.Status = WorkStatus.NoDeposits;
        Assert.Contains("не має звідки", Advisor.Of(w)!.Text);
        w.GetState(quarry.Id)!.Status = WorkStatus.Ok;
        Assert.NotEqual("stone", Advisor.Of(w)?.Id);
        w.AddToStorages("stone", 5, EconomyFixture.StorePos);
        Assert.NotEqual("stone", Advisor.Of(w)?.Id);
    }

    [Fact]
    public void EveryBuildingTellsWhatItIsFor()
    {
        var defs = TestData.Defs;
        Assert.All(defs.Buildings, b => Assert.False(string.IsNullOrWhiteSpace(b.About), b.Id));
        var mill = PurposeText.Chain(defs, defs.Building("mill"));
        Assert.Contains("Бере: Зерно (Ферма)", mill);
        Assert.Contains("Віддає: Борошно → Пекарня", mill);
        Assert.Contains("Хліб → людям", PurposeText.Chain(defs, defs.Building("bakery")));
        Assert.Contains("М'ясо → людям", PurposeText.Chain(defs, defs.Building("hunter")));
        Assert.All(PurposeText.Wrap(defs.Building("farm").About, 40).Split('\n'), l => Assert.True(l.Length <= 40, l));
    }

    [Fact]
    public void TheTutorialOnlyAsksForWhatCanBeBuiltAtOnce()
    {
        var defs = TestData.Defs;
        foreach (var g in defs.Tutorial.Steps.SelectMany(s => s.Goals).Where(g => g.OfBuilding)) Assert.Null(defs.Building(g.Id).RequiresTech);
    }
}
