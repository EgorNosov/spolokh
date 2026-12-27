using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Every morning the game of the forests breeds and wanders (stage «Перші кроки»).</summary>
public sealed class WildlifeSystem : ISimulationSystem
{
    public int Interval => 50;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.Wildlife.Day == w.Day) return;
        w.Wildlife.Day = w.Day;
        WildlifeRules.Morning(w);
    }
}
