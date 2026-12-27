using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Engine;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>What the player is told of the deposits around a place before building there (version 0.2.1).</summary>
public class DepositReachTests
{
    [Fact]
    public void TellsWhatTheWorkersWouldFind()
    {
        var w = new GameSimulation(TestData.Defs, 777).World;
        var harvest = w.Defs.Building("quarry").Harvest!;
        var stone = Enumerable.Range(0, w.Map.Width * w.Map.Height).Select(i => (X: i % w.Map.Width, Y: i / w.Map.Width))
            .Where(c => w.Map.Deposits.HasDeposit(c.X, c.Y) && w.Defs.Resources[w.Map.Deposits.ResourceAt(c.X, c.Y)].Id == "stone").ToList();
        var region = w.Nav.RegionOf(w.Settlers.First().Position);
        var near = w.Map.CellCenter(stone.First(c => w.Nav.RegionOf(c.X, c.Y) == region).X, stone.First(c => w.Nav.RegionOf(c.X, c.Y) == region).Y);
        var around = DepositRules.Around(w, near, harvest.Radius, "stone");
        var all = stone.Where(c => w.Map.CellCenter(c.X, c.Y).DistanceTo(near) <= harvest.Radius).ToList();
        Assert.Equal(all.Sum(c => w.Map.Deposits.AmountAt(c.X, c.Y)), around.Amount + around.CutOff);
        Assert.Equal(all.Count(c => w.Nav.RegionOf(c.X, c.Y) == region), around.Cells.Count);
        Assert.True(around.Amount > 0);
        Assert.Contains($"{around.Amount}", ReachText.Of(w, harvest, around));
        // Over the edge of the map nothing breaks and nothing is found.
        Assert.Equal(0, DepositRules.Around(w, new Vec2(-500, -500), harvest.Radius, "stone").Amount);
    }

    [Fact]
    public void SaysWhenThereIsLittleOrItCannotBeReached()
    {
        var w = new GameSimulation(TestData.Defs, 777).World;
        var harvest = w.Defs.Building("quarry").Harvest!;
        Assert.Contains("мало", ReachText.Of(w, harvest, new DepositsAround(harvest.AmountPerTrip, [], 0)));
        Assert.DoesNotContain("мало", ReachText.Of(w, harvest, new DepositsAround(5000, [], 0)));
        Assert.Contains("немає", ReachText.Of(w, harvest, new DepositsAround(0, [], 0)));
        Assert.Contains("дійти не можна", ReachText.Of(w, harvest, new DepositsAround(0, [], 400)));
    }
}
