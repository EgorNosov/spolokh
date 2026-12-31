using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Water made ready before a fire, and arrows pulled out of the walls after a fight (stage "New troops", Д3).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>True while this one fills buckets, or has just set out to.</summary>
    private static bool MakesWaterReady(SimContext c, Settler s)
    {
        var w = c.World;
        if (!ReadyWaterRules.IsNeeded(w)) return false;
        if (ReadyWaterRules.Fills(s)) return true;
        if (s.HasCargo || s.Disease is not null || s.Wound is not null || s.Embassy is not null || !FamilyRules.CanWork(w, s) || s.Reservations.Any(r => r.Kind == ReservationKind.Firefighting)) return false;
        if (ReadyWaterRules.WellFor(w, s) is not { } well || ReachableAccess(w, s, well.Id) is not { } door) return false;
        w.AbortPlan(s);
        s.Plan.Add(Move(door, SettlerActivity.FillingBuckets));
        s.Plan.Add(new TaskStep(StepKind.FillBucket) { Building = well.Id, Duration = ReadyWaterRules.Settings(w).FillTime, Activity = SettlerActivity.FillingBuckets });
        return true;
    }

    private static bool ExecuteFillBucket(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var (well, rules) = (w.GetState(step.Building!.Value)!, ReadyWaterRules.Settings(w));
        if (well.Buckets == 0) c.Events.Publish(new WaterReady(step.Building.Value));
        well.Buckets = Math.Min(rules.Buckets, well.Buckets + 1);
        well.BucketsUntil = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay + rules.Days;
        return Advance(s);
    }

    /// <summary>Draws water; whoever goes to a fire takes buckets that stand ready, without waiting, and puts out more.</summary>
    private static bool ExecuteFetchWater(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted && w.GetState(step.Building!.Value) is { Buckets: > 0 } well
            && s.Plan.FindIndex(s.StepIndex, p => p.Kind == StepKind.Extinguish) is >= 0 and var at)
        {
            well.Buckets--;
            s.Plan[at] = s.Plan[at] with { Value = s.Plan[at].Value * ReadyWaterRules.Settings(w).Worth };
            return Advance(s);
        }
        return ExecuteWait(c, s, step);
    }

    /// <summary>To the nearest walls with arrows in them, not far from home; one child at each.</summary>
    private static bool PlanPullArrows(GameWorld w, Settler s)
    {
        var rules = ArrowRules.Settings(w);
        if (s.Home is not { } home || w.GetBuilding(home) is not { } house) return false;
        foreach (var b in w.Buildings.Where(b => w.GetState(b.Id) is { Arrows: > 0, Burning: false } && b.Position.DistanceTo(house.Position) <= rules.ReachHome)
                     .OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
        {
            if (w.Settlers.Any(o => o.Id != s.Id && o.Plan.Skip(o.StepIndex).Any(p => p.Kind == StepKind.PullArrows && p.Building == b.Id)) || ReachableAccess(w, s, b.Id) is not { } door) continue;
            s.Plan.Add(Move(door, SettlerActivity.PullingArrows));
            s.Plan.Add(new TaskStep(StepKind.PullArrows) { Building = b.Id, Duration = rules.PullTime * w.GetState(b.Id)!.Arrows, Activity = SettlerActivity.PullingArrows });
            return true;
        }
        return false;
    }

    private static bool ExecutePullArrows(SimContext c, Settler s, TaskStep step)
    {
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var (w, rules) = (c.World, ArrowRules.Settings(c.World));
        var state = w.GetState(step.Building!.Value)!;
        w.ArrowsKept += state.Arrows;
        state.Arrows = 0;
        var goods = s.HasCargo ? 0 : w.ArrowsKept / rules.PerOne;
        if (goods > 0)
        {
            w.ArrowsKept -= goods * rules.PerOne;
            s.CargoResource = rules.Gives;
            s.CargoAmount = goods;
            w.Stats.Produced(rules.Gives, goods);
        }
        c.Events.Publish(new ArrowsGathered(step.Building.Value, s.Id, goods));
        return Advance(s);
    }
}
