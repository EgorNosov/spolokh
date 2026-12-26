using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Counts how rested people are (realism stage С4): waking hours tire, sleep restores, the better the bed. Whoever hid
/// from enemies may have nightmares for some nights. What tiredness costs is counted by <see cref="NeedsSystem"/>.
/// </summary>
public sealed class SleepSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        var rules = SleepRules.Settings(w);
        if (!rules.Enabled) return;
        var days = c.Dt * Interval / w.Defs.Calendar.SecondsPerDay;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        foreach (var s in w.Settlers)
        {
            // TEMP: soldiers under orders neither tire nor rest; watches by day and by night come with step Н3 of С4.
            if (s.Soldier is { OnDuty: true }) continue;
            if (s.Hiding && w.EnemyCount > 0 && s.BadDreamsUntil <= now && SleepRules.TakesFright(w, s)) s.BadDreamsUntil = now + rules.NightmareDays;
            if (s.Nursed) s.Rest = 1;
            else if (SleepRules.IsAsleep(s) || SleepRules.LiesDown(s)) s.Rest = Math.Min(1, s.Rest + rules.SleepPerDay * SleepRules.Quality(w, s, now) * days);
            else s.Rest = Math.Max(0, s.Rest - rules.TirePerDay * days);
        }
    }
}
