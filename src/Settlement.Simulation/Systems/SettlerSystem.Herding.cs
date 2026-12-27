using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The herder's day (stage С5): out with the herd to the best grass, on when it is grazed off.</summary>
public sealed partial class SettlerSystem
{
    private const double HerdLook = 15;

    private static void PlanHerding(SimContext c, Settler s, Building pen, BuildingState state, HerdingDef herding)
    {
        var w = c.World;
        var seconds = c.Tick * c.Dt;
        if (!HerdRules.HerdOf(w, pen.Id).Any()) { state.Status = WorkStatus.NoHerd; Wait(c, s, SettlerActivity.Waiting); return; }
        if (!HerdRules.MayGraze(w, seconds))
        {
            state.Status = HerdRules.IsSnowedIn(w) ? WorkStatus.OutOfSeason : WorkStatus.Ok;
            PlanIdle(c, s);
            return;
        }
        var now = HerdRules.Out(w, pen.Id, seconds)?.Place;
        var place = now is { } here && HerdRules.IsWorthStaying(w, here) && w.Nav.RegionOf(here) == w.Nav.RegionOf(s.Position) ? here : HerdRules.BestPasture(w, pen.Position, herding.Radius);
        if (place is not { } to || w.Nav.RegionOf(to) != w.Nav.RegionOf(s.Position))
        {
            state.Status = WorkStatus.NoGrass;
            Wait(c, s, SettlerActivity.Waiting);
            return;
        }
        state.Status = WorkStatus.Ok;
        if (to != now)
        {
            // From the pen they go together; from one meadow to the next the herd follows him.
            if (now is null && ReachableAccess(w, s, pen.Id) is { } gate && s.Position.DistanceTo(gate) > pen.Footprint.Width) s.Plan.Add(Move(gate, SettlerActivity.GoingToWork));
        }
        s.Plan.Add(new TaskStep(StepKind.Herd) { Building = pen.Id, Point = to, Duration = HerdLook, Activity = SettlerActivity.Herding });
    }

    /// <summary>Leads the herd to the place and stands by it.</summary>
    private static bool ExecuteHerd(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (step.Building is not { } pen || !w.IsComplete(pen)) return Fail(c, s);
        if (s.Position.DistanceTo(step.Point) > 1.5)
        {
            if (s.Path is null || NextWaypointBlocked(w.Nav, s))
            {
                (s.Path, s.PathIndex, s.StepStarted) = (Navigation.Pathfinder.FindPath(w.Nav, s.Position, step.Point), 0, false);
                if (s.Path is null) return Fail(c, s);
            }
            Pasture(c, pen, step);
            var budget = Math.Min(w.Defs.Population.WalkSpeed, 1.2) * w.WalkSpeedFactor * WoundRules.WalkSpeed(w, s) * AgeRules.WalkSpeed(w, s) * c.Dt; // at the pace of the herd
            (s.Position, s.PathIndex) = Navigation.Walker.Walk(w.Nav, s.Position, s.Path, s.PathIndex, budget);
            if (s.PathIndex < s.Path.Count) return false;
        }
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        Pasture(c, pen, step);
        s.Timer -= WorkProgress(c, s, pen);
        return s.Timer <= 1e-9 && Advance(s);
    }

    private static void Pasture(SimContext c, BuildingId pen, TaskStep step)
    {
        var w = c.World;
        var state = w.Livestock;
        var seconds = c.Tick * c.Dt;
        var first = HerdRules.Out(w, pen, seconds) is null;
        state.Pastures[pen.Value] = new Pasture(step.Point, seconds + w.Defs.Livestock.HerderLeaves);
        var feast = w.Defs.Livestock.Outing;
        var year = w.Day / w.Defs.Calendar.DaysPerYear;
        if (!first || feast.Heads <= 0 || state.LastOutingYear >= year || w.Season.Id != feast.Season || !HerdRules.MayGraze(w, seconds) || HerdRules.HerdOf(w, pen).Count() < feast.Heads) return;
        state.LastOutingYear = year;
        var need = w.Defs.NeedIndex(feast.Need);
        foreach (var s in w.Settlers) s.Needs[need] = Math.Min(1, s.Needs[need] + feast.Value);
        c.Events.Publish(new SpringOuting(pen, step.Point));
    }
}
