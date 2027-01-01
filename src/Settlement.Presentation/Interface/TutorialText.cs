using Settlement.Core.Defs;

namespace Settlement.Presentation.Interface;

/// <summary>A goal of the tutorial in the player's words.</summary>
public static class TutorialText
{
    public static string Of(DefDatabase defs, TutorialGoalDef goal) => goal.Kind switch
    {
        TutorialGoalKind.Placed => $"{defs.Building(goal.Id).Name}: поставлено",
        TutorialGoalKind.Built => $"{defs.Building(goal.Id).Name}: збудовано",
        TutorialGoalKind.Staffed => $"{defs.Building(goal.Id).Name}: збудовано, є працівник",
        TutorialGoalKind.Produced => $"{defs.Resource(goal.Id).Name}: зроблено",
        _ => $"{defs.Resource(goal.Id).Name}: на складі",
    };
}
