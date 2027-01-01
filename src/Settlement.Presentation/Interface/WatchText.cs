using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the panels say about the night watch (realism stage С4).</summary>
public static class WatchText
{
    /// <summary>For the panel of a belfry; empty where there are no nights.</summary>
    public static string Of(GameWorld w, BuildingId bell)
    {
        if (!Applies(w) || w.GetState(bell) is not { IsComplete: true } state) return "";
        if (state.Workers.Count == 0) return "Нічної сторожі немає: уночі дзвін мовчить, ворога чи пожежу помітять пізно";
        var rules = WatchRules.Settings(w);
        var ringer = state.Workers.Select(w.GetSettler).OfType<Settler>().FirstOrDefault(s => WatchRules.IsRinger(w, s));
        var walkers = state.Workers.Select(w.GetSettler).OfType<Settler>().Where(s => s != ringer).Select(s => s.Name).ToList();
        return $"Уночі біля дзвона вартує {ringer?.Name ?? "ніхто"} (бачить на {rules.Bell:0} м)"
            + (walkers.Count > 0 ? $", із вогнем обходить хати {string.Join(", ", walkers)} (бачить на {rules.Torch:0} м)" : "; обходити хати нікому") + ". Удень сторожа спить";
    }

    /// <summary>For the panel of a person.</summary>
    public static string Of(GameWorld w, Settler s) => WatchRules.Keeps(w, s) ? "Нічна сторожа: уночі вартує, удень спить" : "";

    /// <summary>For the list of squads: who sleeps at the post now.</summary>
    public static string Of(GameWorld w, Squad squad) =>
        squad.Members.Count(id => w.GetSettler(id) is { Soldier.Resting: true }) is > 0 and var n ? $", сплять по черзі: {n}" : "";

    private static bool Applies(GameWorld w) => WatchRules.Settings(w).Enabled && SleepRules.Settings(w).Enabled;
}
