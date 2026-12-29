using System.Text.Json;
using System.Text.Json.Nodes;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The hunter and the game of the forests (stage «Перші кроки»).</summary>
public class HuntingTests
{
    private static readonly Vec2 LodgePos = new(70, 60);

    private static (EconomyFixture F, BuildingId Lodge) Village(bool forest = true)
    {
        var f = new EconomyFixture(settlers: 2, wood: 0, stone: 0, forest: forest);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        return (f, f.World.AddBuilding("hunter", LodgePos, 0, complete: true).Id);
    }

    private static double Game(EconomyFixture f) => f.World.Wildlife.Stock.Sum();

    /// <summary>Lets mornings pass without the rest of the world.</summary>
    private static void Mornings(EconomyFixture f, int days)
    {
        for (var i = 0; i < days; i++) WildlifeRules.Morning(f.World);
    }

    [Fact]
    public void HuntersBringMeatAndTheForestHasLessGame()
    {
        var (f, _) = Village();
        f.Run(5);
        var before = Game(f);
        Assert.True(before > 0, "a forest is full of game at first");
        f.RunUntil(() => f.World.StockTotal("meat") > 0, 200);
        Assert.True(f.World.Stats.TotalProduced("meat") > 0);
        Assert.Equal(before - f.World.Stats.TotalProduced("meat"), Game(f), 6);
    }

    [Fact]
    public void WithoutAForestThereIsNothingToHunt()
    {
        var (f, lodge) = Village(forest: false);
        f.Run(60);
        Assert.Equal(WorkStatus.NoDeposits, f.World.GetState(lodge)!.Status);
        Assert.Equal(0, f.World.Stats.TotalProduced("meat"));
        Assert.Contains("потрібен ліс", WildlifeText.Around(f.World, LodgePos, 80));
    }

    [Fact]
    public void HuntersSpareTheLastOfTheGame()
    {
        var (f, lodge) = Village();
        f.Run(6);
        var w = f.World;
        var leave = WildlifeRules.Settings(w).Leave;
        for (var i = 0; i < w.Wildlife.Stock.Length; i++) w.Wildlife.Stock[i] = w.Wildlife.Room[i] * leave * 0.9;
        f.Run(60);
        Assert.Equal(WorkStatus.NoDeposits, w.GetState(lodge)!.Status);
        Assert.Contains("майже немає", WildlifeText.Around(w, LodgePos, 80));
    }

    [Fact]
    public void GameBreedsInSummerAndNotInWinter()
    {
        var (f, _) = Village();
        f.Run(6);
        var w = f.World;
        void Halve() { for (var i = 0; i < w.Wildlife.Stock.Length; i++) w.Wildlife.Stock[i] = w.Wildlife.Room[i] / 2; }
        Halve();
        var half = Game(f);
        ClimateTests.SetClimate(w, "winter");
        Mornings(f, 12);
        Assert.Equal(half, Game(f), 6);
        ClimateTests.SetClimate(w, "summer");
        Mornings(f, 12);
        Assert.InRange(Game(f) / w.Wildlife.Room.Sum(), 0.7, 1);
        Mornings(f, 200);
        Assert.True(Game(f) <= w.Wildlife.Room.Sum() + 1e-6, "never more than the forest feeds");
    }

    [Fact]
    public void AFelledForestFeedsNobody()
    {
        var (f, _) = Village();
        f.Run(6);
        var w = f.World;
        for (var y = 0; y < w.Map.Height; y++)
        for (var x = 0; x < w.Map.Width; x++) w.Map.Deposits.Clear(x, y);
        Mornings(f, 1);
        Assert.Equal(0, Game(f));
    }

    [Fact]
    public void AHuntTakesLongerWhereLittleIsLeft()
    {
        var w = Village().F.World;
        Assert.Equal(10, WildlifeRules.HuntTime(w, 10, 1), 6);
        Assert.Equal(20, WildlifeRules.HuntTime(w, 10, 0.5), 6);
        Assert.Equal(10 / WildlifeRules.Settings(w).SlowestHunt, WildlifeRules.HuntTime(w, 10, 0.01), 6);
    }

    [Fact]
    public void TheGameIsSavedAndGoesOnTheSame()
    {
        var sim = new GameSimulation(TestData.Defs, 7);
        var w = sim.World;
        for (var i = 0; i < 60; i++) sim.StepOnce();
        // By the forest nearest to the start.
        var at = Enumerable.Range(0, w.Map.Width * w.Map.Height).Select(i => (X: i % w.Map.Width, Y: i / w.Map.Width))
            .Where(p => WildlifeRules.IsForest(w, p.X, p.Y)).Select(p => w.Map.CellCenter(p.X, p.Y)).MinBy(p => p.DistanceTo(w.Map.StartPosition));
        var spot = w.Map.StartPosition + (at - w.Map.StartPosition) * 0.7;
        w.AddBuilding("hunter", spot, 0, complete: true);
        for (var i = 0; i < 400; i++) sim.StepOnce();
        var copy = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        Assert.Equal(w.Wildlife.Stock, copy.World.Wildlife.Stock);
        for (var i = 0; i < 4000; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.True(w.Stats.TotalProduced("meat") > 0, "somebody hunts");
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }

    /// <summary>Deposits count resources by number, and meat came in between: a mine of an older game must still give ore.</summary>
    [Fact]
    public void DepositsOfAnOlderGameStayWhatTheyWere()
    {
        var sim = new GameSimulation(TestData.Defs, 7);
        var map = sim.World.Map;
        string?[] Kinds(TerrainMap m) => [.. Enumerable.Range(0, m.Width * m.Height).Select(i => m.Deposits.ResourceAt(i % m.Width, i / m.Width) is >= 0 and var r ? TestData.Defs.Resources[r].Id : null)];
        var before = Kinds(map);
        Assert.Contains("iron_ore", before);

        var model = JsonNode.Parse(SaveFile.ToJson(Snapshot.Capture(sim)))!.AsObject();
        var world = model["World"]!.AsObject();
        world.Remove("ResourceOrder");
        string[] old = [.. TestData.Defs.Resources.Select(r => r.Id).Where(id => id is not ("meat" or "hay" or "fish" or "smoked" or "milk" or "cheese" or "warm_clothes" or "wool" or "hides" or "salt" or "eggs" or "tallow" or "candles" or "herbs"))];
        world["DepositResources"] = Convert.ToBase64String([.. before.Select(id => id is null ? (byte)0 : (byte)(Array.IndexOf(old, id) + 1))]);
        SaveFile.Migrate(33, model);
        var copy = Snapshot.Restore(TestData.Defs, model.Deserialize<SaveModel>(SaveFile.Json)!);
        Assert.Equal(before, Kinds(copy.World.Map));
    }

    [Fact]
    public void MeatIsFood()
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0);
        f.World.AddToStorages("meat", 10, EconomyFixture.StorePos);
        var s = f.World.Settlers.First();
        s.Needs[f.World.Defs.NeedIndex("food")] = 0.2;
        f.RunUntil(() => s.Needs[f.World.Defs.NeedIndex("food")] > 0.5, 100);
        Assert.True(f.World.StockTotal("meat") < 10);
    }
}
