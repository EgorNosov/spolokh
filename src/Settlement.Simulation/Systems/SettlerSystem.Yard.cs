using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Chores in the yard of one's own house (stage С5, Х5): slaughter in autumn, and what the yard gives to the stores.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>Grown-ups do it in the evening or when they are out of work, children when they help about the house (never with a knife).</summary>
    private static bool PlanYardChores(SimContext c, Settler s)
    {
        var w = c.World;
        if (s.Home is not { } id || w.GetBuilding(id) is not { } home || w.GetState(id) is not { IsComplete: true } state || ReachableAccess(w, s, id) is not { } door) return false;
        // One at a time.
        if (state.Residents.Any(o => o != s.Id && w.GetSettler(o) is { } mate && mate.Plan.Skip(mate.StepIndex).Any(p => p.Building == id && p.Kind is StepKind.Slaughter or StepKind.PickUp && (p.Kind == StepKind.Slaughter || p.Buffer == BufferKind.Output)))) return false;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        if (!FamilyRules.IsChild(w, s) && HerdGoods.IsSlaughterTime(w) && HerdRules.HerdOf(w, id).Any(a => YardRules.IsYard(w, a))
            && YardRules.Doomed(w, now).FirstOrDefault(a => a.Pen == id) is { } doomed)
        {
            var (meat, hides, tallow) = HerdGoods.Yield(w, doomed, now);
            if (YardRules.Larder(w, state).FreeSpace >= meat + hides + tallow)
            {
                s.Plan.Add(Move(door, SettlerActivity.GoingHome));
                s.Plan.Add(new TaskStep(StepKind.Slaughter) { Building = id, Amount = doomed.Id, Duration = w.Defs.Livestock.Slaughter.Time, Activity = SettlerActivity.Slaughtering });
                return true;
            }
        }
        return state.Output is { } larder && larder.Contents.Any(kv => larder.Available(kv.Key) >= YardRules.Settings(w).Carry) && PlanCarryOut(c, s, home, state, door);
    }
}
