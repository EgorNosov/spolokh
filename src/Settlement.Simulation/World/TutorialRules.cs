using Settlement.Core.Defs;

namespace Settlement.Simulation.World;

/// <summary>The first game, step by step (stage «Перші кроки»): what the present step asks for and how far it has got. Pure functions of the state.</summary>
public static class TutorialRules
{
    /// <summary>The step the player is at; null = no tutorial, or it is over.</summary>
    public static TutorialStepDef? Current(GameWorld w) =>
        w.TutorialStep is { } i && i >= 0 && i < w.Defs.Tutorial.Steps.Count ? w.Defs.Tutorial.Steps[i] : null;

    public static int Have(GameWorld w, TutorialGoalDef goal) => goal.Kind switch
    {
        TutorialGoalKind.Placed => w.Buildings.Count(b => b.DefId == goal.Id),
        TutorialGoalKind.Built => w.Buildings.Count(b => b.DefId == goal.Id && w.IsComplete(b.Id)),
        TutorialGoalKind.Staffed => w.Buildings.Count(b => b.DefId == goal.Id && w.IsComplete(b.Id) && w.GetState(b.Id)!.Workers.Count > 0),
        TutorialGoalKind.Produced => (int)Math.Min(int.MaxValue, w.Stats.TotalProduced(goal.Id)),
        _ => w.StockTotal(goal.Id),
    };

    public static bool IsMet(GameWorld w, TutorialGoalDef goal) => Have(w, goal) >= goal.Count;

    /// <summary>All that the step asks for is there; never so for a step that waits for the button.</summary>
    public static bool IsDone(GameWorld w, TutorialStepDef step) => step.Goals.Count > 0 && step.Goals.All(g => IsMet(w, g));

    /// <summary>The next step, or the end: then the dangers of the ordinary game begin.</summary>
    internal static void Next(GameWorld w)
    {
        if (w.TutorialStep is not { } i) return;
        if (i + 1 < w.Defs.Tutorial.Steps.Count) w.TutorialStep = i + 1;
        else End(w);
    }

    internal static void End(GameWorld w)
    {
        if (w.TutorialStep is null) return;
        w.TutorialStep = null;
        w.ThreatsEnabled = w.Defs.Threats.Enabled;
    }
}
