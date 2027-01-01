using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Hunting: a gatherer's work, only that the game moves and breeds (stage «Перші кроки»).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>Places looked at before setting out.</summary>
    private const int HuntSamples = 60;

    /// <summary>Goes to a place in the forest where the most game is left; false when it is nowhere worth the way.</summary>
    private static bool PlanHunt(SimContext c, Settler s, BuildingId lodge, Building building, HarvestDef harvest)
    {
        var w = c.World;
        if (w.Wildlife.Columns == 0) return false;
        var rng = new DeterministicRng(w.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)s.Id.Value));
        var region = w.Nav.RegionOf(s.Position);
        var amount = Math.Min(harvest.AmountPerTrip, w.CarryCapacityOf(lodge));
        (int X, int Y)? best = null;
        var most = 0.0;
        for (var i = 0; i < HuntSamples; i++)
        {
            var (angle, away) = (rng.NextDouble() * Math.Tau, Math.Sqrt(rng.NextDouble()) * harvest.Radius);
            var (x, y) = w.Map.CellOf(building.Position + new Vec2(Math.Cos(angle), Math.Sin(angle)) * away);
            if (!w.Map.InBounds(x, y) || !WildlifeRules.IsForest(w, x, y) || w.Map.Deposits.IsReserved(x, y) || region < 0 || w.Nav.RegionOf(x, y) != region) continue;
            var square = WildlifeRules.SquareOf(w, x, y);
            if (w.Wildlife.Stock[square] < amount || WildlifeRules.ShareAt(w, square) is var share && share <= Math.Max(most, WildlifeRules.Settings(w).Leave)) continue;
            (best, most) = ((x, y), share);
        }
        if (best is not { } target) return false;
        if (w.GetState(lodge)!.WolfHunt && WorgRules.With(w, s) is null && WorgRules.Free(w) is { } wolf) wolf.Hunter = s.Id.Value;
        w.Map.Deposits.Reserve(target.X, target.Y);
        s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = target.X, CellY = target.Y });
        s.Plan.Add(Move(w.Map.CellCenter(target.X, target.Y), SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.Hunt)
        {
            Building = lodge, CellX = target.X, CellY = target.Y, Resource = harvest.Resource, Amount = amount,
            Duration = WildlifeRules.HuntTime(w, harvest.WorkTime, most), Activity = SettlerActivity.Hunting,
        });
        return true;
    }

    private static bool ExecuteHunt(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, step.Building);
        if (s.Timer > 1e-9) return false;
        var most = step.Amount;
        // A great wolf beside the hunter drives the game to him.
        if (WorgRules.With(w, s) is { } wolf && wolf.Position.DistanceTo(s.Position) <= WorgRules.Settings(w).Hunt.Near)
        {
            most = Math.Max(most, Math.Min((int)Math.Round(most * WorgRules.Settings(w).Hunt.Yield), w.CarryCapacityOf(step.Building!.Value)));
            wolf.HuntedDay = w.Day;
        }
        var taken = WildlifeRules.Take(w, WildlifeRules.SquareOf(w, step.CellX, step.CellY), most);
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
