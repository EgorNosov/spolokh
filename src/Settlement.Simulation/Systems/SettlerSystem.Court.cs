using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The court by the fire, the stockade and the road out of the settlement (stage С8, Л2).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>To one's place around the accused; the first to come sees to the fire.</summary>
    private static bool PlanCourt(SimContext c, Settler s)
    {
        var w = c.World;
        if (w.Law.Court is not { Sits: true } t || !CourtRules.Comes(w, s)) return false;
        var region = w.Nav.RegionOf(s.Position);
        if (region < 0 || w.Nav.RegionOf(t.Place) != region) return false;
        if (s.Id.Value != t.Accused && !EveningRules.IsKindled(w) && PlanBonfire(c, s, SettlerActivity.AtCourt)) return true;
        var accused = s.Id.Value == t.Accused;
        var activity = accused ? SettlerActivity.StandingTrial : SettlerActivity.AtCourt;
        s.Plan.Add(Move(CourtRules.Spot(w, t, s), activity));
        s.Plan.Add(new TaskStep(StepKind.Court) { Point = t.Place, Activity = activity });
        return true;
    }

    /// <summary>They stand there until it is over.</summary>
    private static bool ExecuteCourt(SimContext c, Settler s)
    {
        s.StepStarted = true;
        return c.World.Law.Court is not { Sits: true } && Advance(s);
    }

    /// <summary>To the stockade, and there until the term is over; others bring food and water.</summary>
    private static bool PlanJail(SimContext c, Settler s)
    {
        var w = c.World;
        if (CourtRules.JailOf(w, s) is not { } prison) return false;
        if (ReachableAccess(w, s, prison) is not { } door) { Wait(c, s, SettlerActivity.Waiting); return true; }
        if (s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.LedToJail));
        s.Plan.Add(SleepRules.WantsSleep(w, s, c.Tick * c.Dt) ? new TaskStep(StepKind.Sleep) { Building = prison, Duration = SleepRules.Settings(w).Nap, Activity = SettlerActivity.Sleeping }
            : new TaskStep(StepKind.Wait) { Building = prison, Duration = w.Defs.Population.IdleWait, Activity = SettlerActivity.Imprisoned });
        return true;
    }

    /// <summary>Out of the settlement for ever; <see cref="CourtSystem"/> lets them go at the edge.</summary>
    private static bool PlanDeparture(SimContext c, Settler s)
    {
        if (!CourtRules.IsLeaving(c.World, s)) return false;
        var to = c.World.Law.Leaving[s.Id.Value].To;
        if (s.Position.DistanceTo(to) > 1) s.Plan.Add(Move(to, SettlerActivity.Banished));
        else Wait(c, s, SettlerActivity.Banished);
        return true;
    }
}
