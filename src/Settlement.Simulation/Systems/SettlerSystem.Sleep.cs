using Settlement.Core.Geometry;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Going to bed and getting up (realism stage С4).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>
    /// To bed at its hour, or wherever there is a wall to lie by for those with no home. What would wake
    /// them before the morning was seen to first (<see cref="PlanUrgentNeed"/>).
    /// </summary>
    private static bool PlanSleep(SimContext c, Settler s)
    {
        var w = c.World;
        var rules = SleepRules.Settings(w);
        if (!SleepRules.WantsSleep(w, s, c.Tick * c.Dt) || CalledAtNight(w, s)) return false;
        if (SleepRules.HasBed(w, s) && ReachableAccess(w, s, s.Home!.Value) is { } door)
        {
            if (s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.GoingHome));
            s.Plan.Add(new TaskStep(StepKind.Sleep) { Duration = rules.Nap, Activity = SettlerActivity.Sleeping });
            return true;
        }
        if (Shelter(w, s) is { } spot && s.Position.DistanceTo(spot) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(spot, SettlerActivity.GoingHome));
        s.Plan.Add(new TaskStep(StepKind.Sleep) { Duration = rules.Nap, Activity = SettlerActivity.SleepingRough });
        return true;
    }

    /// <summary>It is its time to sleep: only those it lives with may wake it.</summary>
    private static bool AsleepNow(SimContext c, Settler s) => SleepRules.WantsSleep(c.World, s, c.Tick * c.Dt);

    /// <summary>By the wall of the nearest store, each on a place of its own.</summary>
    private static Vec2? Shelter(GameWorld w, Settler s)
    {
        foreach (var (b, _) in w.StoragesByDistance(s.Position))
            if (ReachableAccess(w, s, b.Id) is { } door)
            {
                var angle = s.Id.Value * 2.39996;
                var spot = door + new Vec2(Math.Cos(angle), Math.Sin(angle)) * (1.5 + s.Id.Value % 3 * 0.8);
                return w.Nav.IsWalkable(spot) && w.Nav.RegionOf(spot) == w.Nav.RegionOf(s.Position) ? spot : door;
            }
        return null;
    }

    /// <summary>The healer gets up for the wounded, not for every cough.</summary>
    private static bool CalledAtNight(GameWorld w, Settler s) =>
        s.Rest > SleepRules.Settings(w).Collapse && s.Workplace is { } job && w.IsComplete(job) && w.GetBuilding(job) is { } at && w.Defs.Building(at.DefId).Healing is not null
        && w.Settlers.Any(o => o.Wound is not null && o.Id != s.Id && WoundRules.NeedsHealer(o));

    /// <summary>Sleeps on, nap after nap, until the morning or until something wakes it.</summary>
    private static bool ExecuteSleep(SimContext c, Settler s, TaskStep step)
    {
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var w = c.World;
        if (SleepRules.IsUp(w, s, c.Tick * c.Dt) || LawRules.IsThief(w, s) || CalledAtNight(w, s) || WoundRules.NeedsHealer(s) && (s.Wound is { Treated: false } || !s.Cared) || IsParched(w, s)
            || step.Activity == SettlerActivity.Sleeping && !SleepRules.HasBed(w, s)) return Advance(s);
        s.Timer = step.Duration;
        return false;
    }

    /// <summary>Thirst, hunger or cold that wakes one up; what nothing in the stores can help is slept through.</summary>
    private static bool IsParched(GameWorld w, Settler s)
    {
        for (var i = 0; i < w.Defs.Needs.Count; i++)
            if (w.Defs.Needs[i] is { Kind: Core.Defs.NeedKind.Consume or Core.Defs.NeedKind.Visit } need && (need.Vital || need.AtHome) && s.Needs[i] < SleepRules.Settings(w).WakesBelow
                && (need.Kind == Core.Defs.NeedKind.Visit || w.StockValueFor(need.Id) > 0)) return true;
        return false;
    }
}
