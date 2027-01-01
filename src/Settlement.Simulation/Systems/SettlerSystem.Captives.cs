using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Captives as work (stage С7, К3): leading them to a stockade, feeding and guarding them.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>Goes for the nearest enemy who yielded and leads him to a stockade with room. Soldiers, free hands and the warder at once, those at work after a while.</summary>
    private static bool PlanEscort(SimContext c, Settler s)
    {
        var w = c.World;
        if (w.Captives.Count == 0 || !w.Captives.Any(x => x is { State: CaptiveState.Yielded, Taker: null }) || !HealingRules.IsFit(s) || s.HasCargo || !CaptiveRules.IsOver(w, s.Position)) return false;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        var region = w.Nav.RegionOf(s.Position);
        var free = s.Workplace is not { } job || CaptiveRules.Cells(w, job) > 0;
        var captive = w.Captives.Where(x => x is { State: CaptiveState.Yielded, Taker: null } && (free || now - x.Since >= CaptiveRules.Settings(w).WorkersAfterDays) && region >= 0 && w.Nav.RegionOf(x.Position) == region && CaptiveRules.IsOver(w, x.Position))
            .OrderBy(x => x.Position.DistanceTo(s.Position)).ThenBy(x => x.Id).FirstOrDefault();
        if (captive is null) return false;
        var prison = w.Buildings.Where(b => CaptiveRules.Room(w, b.Id) > 0 && ReachableAccess(w, s, b.Id) is not null)
            .OrderBy(b => b.Position.DistanceTo(captive.Position)).ThenBy(b => b.Id.Value).FirstOrDefault();
        if (prison is null) return false;
        (captive.Taker, captive.Prison) = (s.Id.Value, prison.Id);
        s.Reservations.Add(new Reservation(ReservationKind.Captive) { Amount = captive.Id });
        s.Plan.Add(Move(captive.Position, SettlerActivity.LeadingCaptive));
        s.Plan.Add(new TaskStep(StepKind.TakeCaptive) { Amount = captive.Id, Activity = SettlerActivity.LeadingCaptive });
        s.Plan.Add(Move(ReachableAccess(w, s, prison.Id)!.Value, SettlerActivity.LeadingCaptive));
        s.Plan.Add(new TaskStep(StepKind.LockUp) { Building = prison.Id, Amount = captive.Id, Activity = SettlerActivity.LeadingCaptive });
        return true;
    }

    private static bool ExecuteTakeCaptive(SimContext c, Settler s, TaskStep step)
    {
        if (CaptiveRules.Find(c.World, step.Amount) is not { State: CaptiveState.Yielded } captive || captive.Taker != s.Id.Value) return Fail(c, s);
        captive.State = CaptiveState.Led;
        return Advance(s);
    }

    private static bool ExecuteLockUp(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (CaptiveRules.Find(w, step.Amount) is not { State: CaptiveState.Led } captive || captive.Taker != s.Id.Value) return Fail(c, s);
        (captive.State, captive.Taker, captive.HeldSince, captive.Night) = (CaptiveState.Held, null, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay, w.Day);
        s.Reservations.RemoveAll(r => r.Kind == ReservationKind.Captive);
        c.Events.Publish(new CaptiveLocked(captive.Id, step.Building!.Value));
        return Advance(s);
    }

    /// <summary>The warder: food first, then he sits by the door.</summary>
    private static void PlanWarder(SimContext c, Settler s, Building prison)
    {
        var w = c.World;
        if (!CaptiveRules.In(w, prison.Id).Any()) { PlanIdle(c, s); return; }
        if (PlanFeedCaptives(c, s, prison)) return;
        if (ReachableAccess(w, s, prison.Id) is { } door && s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.GuardingCaptives));
        s.Plan.Add(new TaskStep(StepKind.Wait) { Building = prison.Id, Duration = w.Defs.Population.IdleWait, Activity = SettlerActivity.GuardingCaptives });
    }

    /// <summary>The keeper of the great wolves (Д7) stays by the kennel: feeding and taming go by the day.</summary>
    private static void PlanKeeper(SimContext c, Settler s, Building kennel)
    {
        var w = c.World;
        if (ReachableAccess(w, s, kennel.Id) is { } door && s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.Wait) { Building = kennel.Id, Duration = w.Defs.Population.IdleWait * 3, Activity = SettlerActivity.Herding });
    }

    /// <summary>Brings the hungry something of what there is most of. Without a warder there, whoever is free does it.</summary>
    private static bool PlanFeedCaptives(SimContext c, Settler s, Building? own)
    {
        var w = c.World;
        if (w.Captives.Count == 0 || s.HasCargo || !HealingRules.IsFit(s)) return false;
        var (rules, food) = (CaptiveRules.Settings(w), w.Defs.NeedSettings.FoodNeed);
        var hungriest = w.Captives.Where(x => x is { State: CaptiveState.Held, Prison: { } p } && x.Food < rules.FeedBelow
                && (own is null ? !CaptiveRules.HasWarder(w, p) : p == own.Id) && !QuarantineRules.IsServed(w, p, food))
            .OrderBy(x => x.Food).ThenBy(x => x.Id).FirstOrDefault();
        if (hungriest?.Prison is not { } prison || ReachableAccess(w, s, prison) is not { } door) return false;
        var mouths = CaptiveRules.In(w, prison).Count(x => x.Food < rules.FeedBelow);
        foreach (var (b, storage) in w.StoragesByDistance(w.GetBuilding(prison)!.Position))
        {
            var dish = w.Defs.Resources.Where(r => r.Needs.ContainsKey(food) && storage.Available(r.Id) > 0).OrderByDescending(r => storage.Available(r.Id)).FirstOrDefault();
            if (dish is null || ReachableAccess(w, s, b.Id) is not { } access) continue;
            var amount = Math.Clamp((int)Math.Ceiling(mouths * (1 - hungriest.Food) / dish.Needs[food]), 1, Math.Min(storage.Available(dish.Id), w.Defs.Population.CarryCapacity));
            storage.ReserveOut(dish.Id, amount);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = dish.Id, Amount = amount });
            s.Plan.Add(Move(access, SettlerActivity.FeedingCaptives));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = b.Id, Resource = dish.Id, Amount = amount, Activity = SettlerActivity.FeedingCaptives });
            s.Plan.Add(Move(door, SettlerActivity.FeedingCaptives));
            s.Plan.Add(new TaskStep(StepKind.FeedCaptives) { Building = prison, Resource = dish.Id, Duration = rules.FeedTime, Activity = SettlerActivity.FeedingCaptives });
            s.Reservations.Add(new Reservation(ReservationKind.Care) { Building = prison, Resource = food });
            return true;
        }
        return false;
    }

    private static bool ExecuteFeedCaptives(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.HasCargo) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var worth = w.Defs.Resource(step.Resource!).Needs[w.Defs.NeedSettings.FoodNeed];
        // One piece each in turn, the hungriest first, till all have enough or it is gone.
        while (s.HasCargo && CaptiveRules.In(w, step.Building!.Value).Where(x => x.Food < 1 - worth / 2).OrderBy(x => x.Food).ThenBy(x => x.Id).FirstOrDefault() is { } eater)
        {
            eater.Food = Math.Min(1, eater.Food + worth);
            w.Stats.Consumed(step.Resource!, 1);
            DropCargo(s, 1);
        }
        s.Reservations.RemoveAll(r => r.Kind == ReservationKind.Care);
        return Advance(s);
    }
}
