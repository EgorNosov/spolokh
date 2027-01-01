using Settlement.Core.Defs;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Stealing from the common stores by night, and eating what was hidden (stage С8).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>Out of bed, to the nearest store with food, and home with it. Whoever is disturbed on the way gives it up.</summary>
    private static bool PlanTheft(GameWorld w, Settler s)
    {
        if (!LawRules.IsThief(w, s)) return false;
        if (!w.Law.Begun && !s.HasCargo && s.Home is { } home && ReachableAccess(w, s, home) is { } door)
        {
            w.Law.Begun = true;
            var need = w.Defs.NeedSettings.FoodNeed;
            foreach (var (b, storage) in w.StoragesByDistance(s.Position))
            {
                var food = w.Defs.Resources.Where(r => r.Needs.ContainsKey(need) && storage.Available(r.Id) > 0)
                    .OrderByDescending(r => Math.Min(storage.Available(r.Id), w.Defs.Population.CarryCapacity) * r.Needs[need]).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
                if (food is null || ReachableAccess(w, s, b.Id) is not { } access) continue;
                var amount = LawRules.Takes(w, s, food, storage.Available(food.Id));
                storage.ReserveOut(food.Id, amount);
                s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = food.Id, Amount = amount });
                s.Plan.Add(Move(access, SettlerActivity.Sneaking));
                s.Plan.Add(new TaskStep(StepKind.Steal) { Building = b.Id, Resource = food.Id, Amount = amount, Activity = SettlerActivity.Sneaking });
                s.Plan.Add(Move(door, SettlerActivity.Sneaking));
                s.Plan.Add(new TaskStep(StepKind.HideFood) { Building = home, Activity = SettlerActivity.Sneaking });
                return true;
            }
        }
        LawRules.GiveUp(w);
        return false;
    }

    private static bool ExecuteSteal(SimContext c, Settler s, TaskStep step)
    {
        if (!LawRules.IsThief(c.World, s)) return Fail(c, s);
        if (c.World.GetState(step.Building!.Value)?.Storage is null) return Fail(c, s);
        LawRules.Take(c.World, s, step.Resource!, step.Amount);
        return ExecutePickUp(c, s, step);
    }

    private static bool ExecuteHideFood(SimContext c, Settler s, TaskStep step)
    {
        if (!s.HasCargo || !LawRules.IsThief(c.World, s)) return Fail(c, s);
        LawRules.Hide(c.World, step.Building!.Value, s.CargoResource!, s.CargoAmount);
        DropCargo(s, s.CargoAmount);
        return Advance(s);
    }

    /// <summary>Home, to what lies hidden there.</summary>
    private static bool PlanHoard(GameWorld w, Settler s, NeedDef need)
    {
        if (s.Home is not { } home || !w.IsComplete(home) || ReachableAccess(w, s, home) is not { } door) return false;
        var food = w.Defs.Resources.Where(r => r.Needs.ContainsKey(need.Id) && LawRules.HoardIn(w, home).ContainsKey(r.Id)).OrderByDescending(r => SpoilRules.Haste(w, r.Id)).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
        if (food is null) return false;
        s.Plan.Add(Move(door, SettlerActivity.GoingHome));
        s.Plan.Add(new TaskStep(StepKind.EatHidden) { Building = home, Resource = food.Id, Need = need.Id, Value = food.Needs[need.Id], Duration = w.Defs.Population.ConsumeTime, Activity = SettlerActivity.Eating });
        return true;
    }

    private static bool ExecuteEatHidden(SimContext c, Settler s, TaskStep step)
    {
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        if (!LawRules.TakeFromHoard(c.World, step.Building!.Value, step.Resource!)) return Fail(c, s);
        c.World.Stats.Consumed(step.Resource!, 1);
        Satisfy(c.World, s, step.Need!, step.Value);
        return Advance(s);
    }
}
