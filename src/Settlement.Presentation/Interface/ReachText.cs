using Settlement.Core.Defs;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of the deposits around a workplace, standing or still to be placed.</summary>
public static class ReachText
{
    /// <summary>With less than so many trips' worth around it is hardly worth building there.</summary>
    private const int FewTrips = 40;

    public static string Of(GameWorld w, HarvestDef harvest, DepositsAround around)
    {
        var name = w.Defs.Resource(harvest.Resource).Name;
        if (around.Amount == 0) return around.CutOff > 0 ? $"{name}: поруч є, але дійти не можна" : $"{name}: поруч немає";
        return $"{name} поруч: {around.Amount}" + (around.Amount < harvest.AmountPerTrip * FewTrips ? " (мало)" : "");
    }
}
