using Settlement.Core.Events;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>What the tutorial asked for is done (stage «Перші кроки»).</summary>
public sealed record TutorialStepDone(string Step) : IDomainEvent;

/// <summary>Goes on to the next step of the tutorial once the present one is done.</summary>
public sealed class TutorialSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        if (TutorialRules.Current(c.World) is not { } step || !TutorialRules.IsDone(c.World, step)) return;
        TutorialRules.Next(c.World);
        c.Events.Publish(new TutorialStepDone(step.Id));
    }
}
