using Settlement.Core.Geometry;
using Settlement.Simulation.Population;
using Settlement.Simulation.Roads;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Cobbled roads are laid by people, load by load, from one end to the other (stage С5, Х5).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>A load of stones for the nearest unfinished road; the houses come first.</summary>
    private static bool PlanPaving(GameWorld w, Settler s)
    {
        foreach (var (road, work) in w.RoadWorks().OrderBy(x => x.Road.Start.DistanceTo(s.Position)).ThenBy(x => x.Road.Id.Value))
        {
            var (coming, people) = (0, 0);
            foreach (var o in w.Settlers)
                if (o.Id != s.Id && o.Plan.Skip(o.StepIndex).FirstOrDefault(p => p.Kind == StepKind.Pave && p.CellX == road.Id.Value) is { } load) (coming, people) = (coming + load.Amount, people + 1);
            var wanted = Math.Min(work.Needed - work.Laid - coming, w.Defs.Population.CarryCapacity);
            if (wanted <= 0 || people >= w.Defs.Population.MaxBuildersPerSite) continue;
            var place = road.Start + (road.End - road.Start) * ((work.Laid + coming + wanted * 0.5) / work.Needed);
            if (!w.Nav.IsWalkable(place) || w.Nav.RegionOf(place) != w.Nav.RegionOf(s.Position)) continue;
            foreach (var (store, storage) in w.StoragesByDistance(place))
            {
                var amount = Math.Min(wanted, storage.Available(work.Resource));
                if (amount <= 0 || ReachableAccess(w, s, store.Id) is not { } door) continue;
                storage.ReserveOut(work.Resource, amount);
                s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Id, Resource = work.Resource, Amount = amount });
                s.Plan.Add(Move(door, SettlerActivity.FetchingMaterials));
                s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Id, Resource = work.Resource, Amount = amount, Activity = SettlerActivity.FetchingMaterials });
                s.Plan.Add(Move(place, SettlerActivity.DeliveringMaterials));
                s.Plan.Add(new TaskStep(StepKind.Pave) { Point = place, CellX = road.Id.Value, Resource = work.Resource, Amount = amount, Duration = amount * w.Defs.Road(road.DefId).LayTime, Activity = SettlerActivity.Building });
                return true;
            }
        }
        return false;
    }

    private static bool ExecutePave(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var id = new RoadId(step.CellX);
        if (!s.HasCargo || w.GetRoadWork(id) is null) return Fail(c, s); // the stones go back to the stores
        if (SleepRules.WantsSleep(w, s, c.Tick * c.Dt)) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        Practise(c, s, null);
        s.Timer -= c.Dt * SleepRules.Pace(w, s) * DealRules.ConstructionFactor(w) * SkillRules.SpeedFactor(w, s, null);
        if (s.Timer > 1e-9) return false;
        w.Stats.Consumed(step.Resource!, step.Amount);
        DropCargo(s, step.Amount);
        c.Events.Publish(new RoadPaved(id, w.LayStones(id, step.Amount)));
        return Advance(s);
    }
}
