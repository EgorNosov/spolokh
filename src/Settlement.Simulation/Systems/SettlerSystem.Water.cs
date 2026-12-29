using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Wells are cleared of mud, and people wash in the evenings (stage С6, Б2).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>To the nearest well with so much mud in it, unless somebody is at it already or the storm still brings more.</summary>
    private static bool PlanWellCleaning(SimContext c, Settler s, double from)
    {
        var w = c.World;
        var rules = w.Defs.Threats.Sickness.Silt;
        if (s.Disease is not null || s.Wound is not null || w.EnemyCount > 0 || w.WetChangePerDay > rules.Above) return false;
        foreach (var b in w.Buildings.Where(b => WaterRules.Silt(w, b.Id) >= from && w.IsComplete(b.Id)).OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
        {
            if (w.Settlers.Any(o => o.Id != s.Id && o.Plan.Skip(o.StepIndex).Any(p => p.Kind == StepKind.CleanWell && p.Building == b.Id))) continue;
            if (ReachableAccess(w, s, b.Id) is not { } door) continue;
            s.Plan.Add(Move(door, SettlerActivity.CleaningWell));
            s.Plan.Add(new TaskStep(StepKind.CleanWell) { Building = b.Id, Duration = rules.CleanTime, Activity = SettlerActivity.CleaningWell });
            return true;
        }
        return false;
    }

    private static bool ExecuteCleanWell(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (w.GetState(step.Building!.Value) is not { IsComplete: true } well) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt * SleepRules.Pace(w, s);
        if (s.Timer > 1e-9) return false;
        var bad = well.Foul;
        well.Silt = 0;
        well.Foul = WaterRules.IsFoul(w, step.Building.Value); // a pen by it spoils it all the same
        c.Events.Publish(new WellCleaned(step.Building.Value, s.Id, bad && !well.Foul));
        return Advance(s);
    }

    /// <summary>Whoever has not washed for some days goes to the bathhouse; a grown-up brings the wood if it is cold.</summary>
    private static bool PlanWash(SimContext c, Settler s)
    {
        var w = c.World;
        if (!EveningRules.GoesOut(s) || s.CleanUntil > w.Day + 1) return false;
        var reach = EveningRules.Reach(w, s, c.Tick * c.Dt);
        foreach (var b in w.Buildings.Where(b => w.Defs.Building(b.DefId).Bath is not null && w.IsComplete(b.Id)).OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
        {
            var bath = w.Defs.Building(b.DefId).Bath!;
            if (ReachableAccess(w, s, b.Id) is not { } door || door.DistanceTo(s.Position) > reach) continue;
            if (WaterRules.WellFor(w, bath, b.Footprint) is not { } well || WaterRules.IsFoul(w, well)) continue;
            bool Goes(Settler o, StepKind kind) => o.Id != s.Id && o.Plan.Skip(o.StepIndex).Any(p => p.Kind == kind && p.Building == b.Id);
            if (w.Settlers.Count(o => Goes(o, StepKind.Wash)) >= bath.Places) continue;
            if (!WaterRules.IsHot(w, b.Id, c.Tick) && !IsBeingHeated(w, b.Id))
            {
                if (FamilyRules.IsChild(w, s)) continue;
                if (w.StockTotal(bath.Fuel) < bath.Wood + EveningRules.Settings(w).FuelKept * w.SettlerCount) continue; // the homes come first
                var store = w.StoragesByDistance(s.Position).Select(x => (x.Building, x.Storage, Access: ReachableAccess(w, s, x.Building.Id)))
                    .FirstOrDefault(x => x.Access is not null && x.Storage.Available(bath.Fuel) >= bath.Wood);
                if (store.Access is not { } access || access.DistanceTo(s.Position) + access.DistanceTo(door) > reach) continue;
                store.Storage.ReserveOut(bath.Fuel, bath.Wood);
                s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Building.Id, Resource = bath.Fuel, Amount = bath.Wood });
                s.Plan.Add(Move(access, SettlerActivity.GettingSupplies));
                s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Building.Id, Resource = bath.Fuel, Amount = bath.Wood, Activity = SettlerActivity.GettingSupplies });
                s.Plan.Add(Move(door, SettlerActivity.HeatingBath));
                s.Plan.Add(new TaskStep(StepKind.HeatBath) { Building = b.Id, Duration = w.Defs.Population.ConsumeTime, Activity = SettlerActivity.HeatingBath });
            }
            else s.Plan.Add(Move(door, SettlerActivity.GoingOut));
            s.Plan.Add(new TaskStep(StepKind.Wash) { Building = b.Id, Duration = bath.Time, Activity = SettlerActivity.Washing });
            return true;
        }
        return false;
    }

    /// <summary>Somebody is on the way with the wood.</summary>
    private static bool IsBeingHeated(GameWorld w, BuildingId bath) =>
        w.Settlers.Any(o => o.Plan.Skip(o.StepIndex).Any(p => p.Kind == StepKind.HeatBath && p.Building == bath));

    private static bool ExecuteHeatBath(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.HasCargo || w.GetState(step.Building!.Value) is not { IsComplete: true } state || w.Defs.Building(w.GetBuilding(step.Building.Value)!.DefId).Bath is not { } bath) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        w.Stats.Consumed(s.CargoResource!, s.CargoAmount);
        DropCargo(s, s.CargoAmount);
        state.HearthUntil = Math.Max(state.HearthUntil, c.Tick + (long)Math.Ceiling(bath.HotDays * w.Defs.Calendar.SecondsPerDay / c.Dt));
        return Advance(s);
    }

    private static bool ExecuteWash(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!w.IsComplete(step.Building!.Value) || w.Defs.Building(w.GetBuilding(step.Building.Value)!.DefId).Bath is not { } bath) return Fail(c, s);
        if (!s.StepStarted)
        {
            // The others wait by the door until it is hot; it may also have cooled while one walked.
            if (!WaterRules.IsHot(w, step.Building.Value, c.Tick)) return !IsBeingHeated(w, step.Building.Value) && Fail(c, s);
            s.Timer = step.Duration;
            s.StepStarted = true;
        }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        s.CleanUntil = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay + bath.LastsDays;
        foreach (var (need, value) in bath.Needs) Satisfy(w, s, need, value);
        return Advance(s);
    }
}
