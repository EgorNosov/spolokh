using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The bonfire of the evening (realism stage С4) burns down at bedtime, and at once when the weather turns.</summary>
public sealed class EveningSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.EveningFire is { } fire && (EveningRules.KeepsIndoors(w) || c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay >= fire.Until)) w.EveningFire = null;
    }
}
