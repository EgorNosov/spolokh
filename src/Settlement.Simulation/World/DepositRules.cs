using Settlement.Core.Geometry;

namespace Settlement.Simulation.World;

/// <summary>What of a resource lies around a place.</summary>
/// <param name="Amount">Units the workers could bring.</param>
/// <param name="Cells">Centres of the cells it lies in.</param>
/// <param name="CutOff">Units as near that nobody can walk to: behind water or cliffs.</param>
public sealed record DepositsAround(int Amount, IReadOnlyList<Vec2> Cells, int CutOff);

/// <summary>Deposits in reach of a workplace, by the rules its workers look for them. Pure function of the state.</summary>
public static class DepositRules
{
    public static DepositsAround Around(GameWorld w, Vec2 centre, double radius, string resource)
    {
        var deposits = w.Map.Deposits;
        var from = w.Settlers.FirstOrDefault(s => s.Embassy is null)?.Position ?? w.Map.StartPosition;
        var region = w.Nav.RegionOf(from);
        var index = -1;
        for (var i = 0; i < w.Defs.Resources.Count; i++)
            if (w.Defs.Resources[i].Id == resource) index = i;
        var (x0, y0) = w.Map.CellOf(centre - new Vec2(radius, radius));
        var (x1, y1) = w.Map.CellOf(centre + new Vec2(radius, radius));
        var cells = new List<Vec2>();
        var (amount, cutOff) = (0, 0);
        for (var y = Math.Max(0, y0); y <= Math.Min(w.Map.Height - 1, y1); y++)
        for (var x = Math.Max(0, x0); x <= Math.Min(w.Map.Width - 1, x1); x++)
        {
            if (!deposits.HasDeposit(x, y) || deposits.ResourceAt(x, y) != index) continue;
            var at = w.Map.CellCenter(x, y);
            if (at.DistanceTo(centre) > radius) continue;
            if (region < 0 || w.Nav.RegionOf(x, y) != region) { cutOff += deposits.AmountAt(x, y); continue; }
            amount += deposits.AmountAt(x, y);
            cells.Add(at);
        }
        return new DepositsAround(amount, cells, cutOff);
    }
}
