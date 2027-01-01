using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The night shift (realism stage С4): what it does before its hours and where its light comes from.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>
    /// What a worker of the night shift does instead of its work: before its hours it helps the builders, like the watch;
    /// in the dark it brings wood and lights a fire. False when it can get to work.
    /// </summary>
    private static bool PlanNightWork(SimContext c, Settler s, Building shop, BuildingState state)
    {
        var w = c.World;
        if (!NightWorkRules.IsShift(w, c.Tick * c.Dt))
        {
            if (!PlanConstruction(c, s)) PlanIdle(c, s);
            return true;
        }
        if (NightWorkRules.HasLight(w, shop.Id, c.Tick))
        {
            if (state.Status == WorkStatus.NoLight) state.Status = WorkStatus.Ok;
            return false;
        }
        // One brings the wood, the others wait for it.
        if (state.Workers.Any(id => id != s.Id && w.GetSettler(id) is { } mate && mate.Plan.Skip(mate.StepIndex).Any(p => p.Kind == StepKind.LightUp)))
        {
            Wait(c, s, SettlerActivity.Waiting);
            return true;
        }
        var (light, amount) = NightWorkRules.Light(w);
        if (NightWorkRules.MayBurn(w) && ReachableAccess(w, s, shop.Id) is { } door
            && w.StoragesByDistance(shop.Position).Select(x => (x.Building, x.Storage, Access: ReachableAccess(w, s, x.Building.Id)))
                .FirstOrDefault(x => x.Access is not null && x.Storage.Available(light) >= amount) is { Access: { } access } store)
        {
            if (state.Status == WorkStatus.NoLight) state.Status = WorkStatus.Ok;
            store.Storage.ReserveOut(light, amount);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Building.Id, Resource = light, Amount = amount });
            s.Plan.Add(Move(access, SettlerActivity.GettingSupplies));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Building.Id, Resource = light, Amount = amount, Activity = SettlerActivity.GettingSupplies });
            s.Plan.Add(Move(door, SettlerActivity.GoingToWork));
            s.Plan.Add(new TaskStep(StepKind.LightUp) { Building = shop.Id, Duration = w.Defs.Population.ConsumeTime, Activity = SettlerActivity.LightingUp });
            return true;
        }
        state.Status = WorkStatus.NoLight;
        Wait(c, s, SettlerActivity.Waiting);
        return true;
    }

    private static bool ExecuteLightUp(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.HasCargo || w.GetState(step.Building!.Value) is not { } state) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        w.Stats.Consumed(s.CargoResource!, s.CargoAmount);
        state.Candlelight = s.CargoResource == NightWorkRules.Settings(w).Candles.Resource;
        DropCargo(s, s.CargoAmount);
        state.LightUntil = c.Tick + (long)Math.Round(NightWorkRules.Settings(w).LightDays * w.Defs.Calendar.SecondsPerDay / c.Dt);
        return Advance(s);
    }
}
