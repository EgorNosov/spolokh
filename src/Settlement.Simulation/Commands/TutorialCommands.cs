using Settlement.Simulation.World;

namespace Settlement.Simulation.Commands;

/// <summary>The player has read a step of the tutorial that asks for nothing else.</summary>
public sealed record NextTutorialStepCommand : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (TutorialRules.Current(c.World) is { Goals.Count: 0 }) TutorialRules.Next(c.World);
    }
}

/// <summary>Leaves the tutorial: the same village goes on as an ordinary game.</summary>
public sealed record EndTutorialCommand : IGameCommand
{
    public void Execute(CommandContext c) => TutorialRules.End(c.World);
}
