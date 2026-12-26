using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the panels say about sleep and tiredness (realism stage С4).</summary>
public static class SleepText
{
    /// <summary>How the want of sleep weighs on somebody and what keeps them from sleep; empty when all is well.</summary>
    /// <param name="now">Game days.</param>
    public static string Of(GameWorld w, Settler s, double now)
    {
        if (!SleepRules.Settings(w).Enabled || s.Nursed) return "";
        var lines = new List<string>();
        var burden = SleepRules.Burden(w, s);
        if (burden > 0)
        {
            var rules = SleepRules.Settings(w);
            lines.Add($"Не висипається: робота повільніша на {(1 - rules.TiredWork) * burden * 100:0}%, настрій −{SleepRules.MoodLoss(w, s) * 100:0}%");
        }
        var why = Troubles(w, s, now);
        if (why.Count > 0) lines.Add("Погано спить: " + string.Join(", ", why));
        return string.Join("\n", lines);
    }

    private static List<string> Troubles(GameWorld w, Settler s, double now)
    {
        var why = new List<string>();
        if (!SleepRules.HasBed(w, s)) why.Add("немає дому");
        else if (SleepRules.IsCold(w, s)) why.Add("у хаті холодно");
        if (s.Grief > 0) why.Add("жалоба");
        if (s.BadDreamsUntil > now) why.Add($"кошмари (ще ≈{Math.Ceiling(s.BadDreamsUntil - now):0} дн.)");
        return why;
    }

    /// <summary>For the statistics: how many are asleep and how many want for sleep; empty while sleep is off.</summary>
    public static string Count(GameWorld w)
    {
        if (!SleepRules.Settings(w).Enabled || w.SettlerCount == 0) return "";
        var tired = w.Settlers.Count(s => !s.Nursed && SleepRules.Burden(w, s) > 0);
        return $"Сплять: {w.Settlers.Count(SleepRules.IsAsleep)}, невиспаних: {tired}";
    }
}
