using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The risk of working by a fire (realism stage С4): now and then a spark sets the workshop alight. Whoever works there sees it at once.</summary>
public sealed class NightWorkSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (NightWorkRules.Settings(w).FirePerDay <= 0) return;
        var days = c.Dt * Interval / w.Defs.Calendar.SecondsPerDay;
        DeterministicRng? rng = null; // its own stream, so that a village without night work fares as before
        foreach (var s in w.Settlers)
        {
            if (!NightWorkRules.IsWorking(w, s) || !NightWorkRules.HasLight(w, s.Workplace!.Value, c.Tick)) continue;
            rng ??= new DeterministicRng(w.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)(c.Tick + 1)) ^ 0x4C16487UL);
            if (rng.NextDouble() >= NightWorkRules.FireChance(w, s, days) || !w.Ignite(s.Workplace.Value)) continue;
            var b = w.GetBuilding(s.Workplace.Value)!;
            var state = w.GetState(b.Id)!;
            (state.FireUnseen, state.LightUntil) = (false, 0);
            c.Events.Publish(new FireStarted(b.Id));
            w.Log(LogEntry.NightWorkFire, $"Від світла нічної зміни зайнялась будівля: {w.Defs.Building(b.DefId).Name}. Помітили одразу: {s.Name}.", new EventPlace(b.Position, b.Id), bad: true, major: true);
        }
    }
}
