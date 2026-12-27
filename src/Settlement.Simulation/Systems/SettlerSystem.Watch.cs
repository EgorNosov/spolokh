using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The night watch (realism stage С4): by the bell and on the rounds.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>
    /// By night the eldest of the watch sits by the bell and the other goes round the houses with a torch; whoever sees a
    /// thief goes for it. What is left of the day after their sleep they spend at building sites, like free hands.
    /// </summary>
    private static void PlanWatch(SimContext c, Settler s, Building bell)
    {
        var w = c.World;
        var rules = WatchRules.Settings(w);
        if (!w.Night)
        {
            if (!PlanConstruction(c, s)) PlanIdle(c, s);
            return;
        }
        var thief = w.EnemyCount == 0 ? null : w.Enemies
            .Where(e => WatchRules.IsThief(w, e) && !WatchRules.IsUnseen(w, e) && !(e.Leaving && e.LootAmount == 0) && e.Position.DistanceTo(s.Position) <= rules.Chase
                && w.Nav.RegionOf(e.Position) == w.Nav.RegionOf(s.Position))
            .OrderBy(e => e.Position.DistanceTo(s.Position)).ThenBy(e => e.Id).FirstOrDefault();
        if (thief is not null && thief.Position.DistanceTo(s.Position) > 1)
        {
            s.Plan.Add(Move(thief.Position, SettlerActivity.Patrolling));
            return;
        }
        if (!WatchRules.IsRinger(w, s) && WatchRules.NextStop(w, s, bell) is { } next && next.DistanceTo(s.Position) > w.Defs.Population.InteractDistance)
        {
            s.Plan.Add(Move(next, SettlerActivity.Patrolling));
            s.Plan.Add(new TaskStep(StepKind.Wait) { Duration = rules.Stop, Activity = SettlerActivity.Patrolling });
            return;
        }
        if (ReachableAccess(w, s, bell.Id) is { } door && s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.KeepingWatch));
        s.Plan.Add(new TaskStep(StepKind.Wait) { Building = bell.Id, Duration = rules.Stop, Activity = SettlerActivity.KeepingWatch });
    }

    /// <summary>On watch one does not run home: one bars the door of the belfry and rings.</summary>
    private static Building? WatchPost(GameWorld w, Settler s) =>
        WatchRules.IsOnWatch(w, s) && w.GetBuilding(s.Workplace!.Value) is { } bell && ReachableAccess(w, s, bell.Id) is not null ? bell : null;
}
