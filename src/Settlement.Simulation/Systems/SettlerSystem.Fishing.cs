using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Fishing from the bank (stage С5, Х3): like hunting, only that the fisher stands on dry ground and casts.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>Goes to a free place on the bank with the most fish before it; false when there is none worth the way.</summary>
    private static bool PlanFish(SimContext c, Settler s, BuildingId hut, Building building, HarvestDef harvest)
    {
        var w = c.World;
        var fish = WildlifeRules.Fish(w);
        if (fish.Life.Columns == 0) return false;
        var rng = new DeterministicRng(w.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)s.Id.Value) ^ 0xF15BUL);
        var amount = Math.Min(harvest.AmountPerTrip, w.CarryCapacityOf(hut));
        (int X, int Y, Vec2 Water, double Share)? best = null;
        var most = 0.0;
        foreach (var (x, y, water) in FishRules.Banks(w, building.Position, harvest.Radius, w.Nav.RegionOf(s.Position)))
        {
            if (w.Map.Deposits.IsReserved(x, y)) continue;
            var (wx, wy) = w.Map.CellOf(water);
            var square = WildlifeRules.SquareOf(w, wx, wy, fish);
            var share = WildlifeRules.ShareAt(w, square, fish);
            if (fish.Life.Stock[square] < amount || share <= fish.Rules.Leave) continue;
            var worth = share - 0.4 * w.Map.CellCenter(x, y).DistanceTo(building.Position) / harvest.Radius + 0.15 * rng.NextDouble() + 1;
            if (worth > most) (best, most) = ((x, y, water, share), worth);
        }
        if (best is not { } spot) return false;
        w.Map.Deposits.Reserve(spot.X, spot.Y);
        s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = spot.X, CellY = spot.Y });
        s.Plan.Add(Move(w.Map.CellCenter(spot.X, spot.Y), SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.Fish)
        {
            Building = hut, Point = spot.Water, CellX = spot.X, CellY = spot.Y, Resource = harvest.Resource, Amount = amount,
            Duration = WildlifeRules.HuntTime(w, harvest.WorkTime, spot.Share, fish) * (FishRules.IsUnderIce(w, spot.Water) ? fish.Rules.IceTime : 1), Activity = SettlerActivity.Fishing,
        });
        return true;
    }

    private static bool ExecuteFish(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, step.Building);
        if (s.Timer > 1e-9) return false;
        var (x, y) = w.Map.CellOf(step.Point);
        var fish = WildlifeRules.Fish(w);
        var taken = WildlifeRules.Take(w, WildlifeRules.SquareOf(w, x, y, fish), step.Amount, fish);
        Consume(w, s, ReservationKind.Deposit, null, null, x: step.CellX, y: step.CellY);
        if (taken > 0)
        {
            s.CargoResource = step.Resource;
            s.CargoAmount += taken;
            w.Stats.Produced(step.Resource!, taken);
        }
        return Advance(s);
    }
}
