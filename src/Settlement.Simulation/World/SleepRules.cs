using Settlement.Core.Defs;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// Day and night in people's lives (realism stage С4): when they go to bed, how well they sleep and what the want of
/// sleep costs. Pure functions of the state; <see cref="Systems.SleepSystem"/> counts the rest, going to bed is up to <see cref="Systems.SettlerSystem"/>.
/// </summary>
public static class SleepRules
{
    public static SleepSettings Settings(GameWorld w) => w.Defs.Population.Sleep;

    /// <summary>Hours of this day (0..1, midnight = 0) at which the village goes to bed and gets up: they follow the sun within bounds.</summary>
    public static (double Bed, double Wake) Hours(GameWorld w, double seconds)
    {
        var s = Settings(w);
        var (rise, set) = w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day));
        return (Math.Clamp(set, s.Bed[0], s.Bed[1]), Math.Clamp(rise, s.Wake[0], s.Wake[1]));
    }

    /// <summary>Whether it is this one's time to be in bed; everybody has slightly different habits.</summary>
    public static bool IsBedtime(GameWorld w, Settler s, double seconds)
    {
        var (bed, wake) = Hours(w, seconds);
        var habit = Habit(w, s);
        // A cock gets them up earlier (С5, Х6); they go to bed as ever.
        if (s.Home is { } home && w.GetState(home) is { HearsCock: true }) wake -= w.Defs.Livestock.Crow.Earlier;
        var now = w.DayPosition(seconds);
        if (SleepsByDay(w, s)) return now >= wake + habit && now < wake + habit + (1 - bed + wake);
        return now >= bed + habit || now < wake + habit;
    }

    /// <summary>The watch and the night shifts.</summary>
    public static bool SleepsByDay(GameWorld w, Settler s) => WatchRules.Keeps(w, s) || NightWorkRules.Keeps(w, s);

    /// <summary>How much sooner or later than the others somebody keeps the hours of the day.</summary>
    public static double Habit(GameWorld w, Settler s) => Settings(w).Spread * (2 * BirthRoll.Unit(w.Seed, s.Id.Value, 0x5_1EE_0001UL) - 1);

    /// <summary>Would lie down now: it is night, or it cannot stand any longer. A night that a creative player holds still is slept through once.</summary>
    public static bool WantsSleep(GameWorld w, Settler s, double seconds)
    {
        if (!Settings(w).Enabled || s.Nursed) return false;
        if (s.Embassy is not null)
        {
            if (!CampaignRules.Gathers(w, s)) return false;
            if (s.Rest < Settings(w).TiredBelow) return true; // before a march the tired lie down at any hour
        }
        if (s.Rest <= Settings(w).Collapse) return true;
        return IsBedtime(w, s, seconds) && (w.Creative.TimeOfDay is null || s.Rest < Settings(w).GetsUp);
    }

    /// <summary>Has slept enough to get up: it is morning and it is not too tired still.</summary>
    public static bool IsUp(GameWorld w, Settler s, double seconds) =>
        IsBedtime(w, s, seconds) ? w.Creative.TimeOfDay is not null && s.Rest >= 1 : s.Rest >= Settings(w).GetsUp;

    /// <summary>What must be left of a need at bedtime for it not to wake one up in the longest night; pleasures can wait for the day.</summary>
    public static double LastsTheNight(GameWorld w, NeedDef need) =>
        need.Vital || need.AtHome ? Settings(w).WakesBelow + need.DecayPerDay * Settings(w).NeedDecay.GetValueOrDefault(need.Id, 1) * (1 - Settings(w).Bed[0] + Settings(w).Wake[1]) : 0;

    public static bool IsAsleep(Settler s) => s is { CurrentStep.Kind: StepKind.Sleep, StepStarted: true } or { Soldier: { OnDuty: true, Resting: true } };

    /// <summary>How fast a need falls in somebody asleep or lying ill (1 = on their feet).</summary>
    public static double NeedDecay(GameWorld w, Settler s, string need) =>
        Settings(w) is { Enabled: true } rules && (IsAsleep(s) || LiesDown(s)) ? rules.NeedDecay.GetValueOrDefault(need, 1) : 1;

    /// <summary>In bed for another reason: that is rest as well.</summary>
    public static bool LiesDown(Settler s) => s.Activity is SettlerActivity.Recovering or SettlerActivity.LyingIn or SettlerActivity.Fading or SettlerActivity.BeingTreated && s.CurrentStep?.Kind != StepKind.MoveTo;

    public static bool HasBed(GameWorld w, Settler s) => QuarantineRules.BedOf(w, s) is not null;

    public static bool HasNightmares(GameWorld w, Settler s, double now) => s.BadDreamsUntil > now || s.Grief > 0;

    /// <summary>What an hour of sleep is worth, 1 = in a warm bed with an easy mind.</summary>
    public static double Quality(GameWorld w, Settler s, double now)
    {
        var rules = Settings(w);
        var quality = s.Soldier is { OnDuty: true } ? rules.Post : HasBed(w, s) ? 1 : rules.Rough;
        if (IsCold(w, s)) quality *= rules.Cold;
        if (HasNightmares(w, s, now)) quality *= rules.Nightmare;
        if (WorgRules.Sings(w)) quality *= WorgRules.Settings(w).Song.Sleep; // nobody gets past them
        return quality;
    }

    public static bool IsCold(GameWorld w, Settler s)
    {
        for (var i = 0; i < w.Defs.Needs.Count; i++)
            if (w.Defs.Needs[i].AtHome && s.Needs[i] <= 0) return true;
        return false;
    }

    /// <summary>0 while rested enough, 1 when it falls asleep on its feet.</summary>
    public static double Burden(GameWorld w, Settler s) =>
        Settings(w) is { Enabled: true } rules ? Math.Clamp((rules.TiredBelow - s.Rest) / rules.TiredBelow, 0, 1) : 0;

    public static double WorkSpeed(GameWorld w, Settler s) => 1 - (1 - Settings(w).TiredWork) * Burden(w, s);

    /// <summary>The sleepless strike weaker.</summary>
    public static double Attack(GameWorld w, Settler s) => 1 - (1 - Settings(w).TiredFight) * Burden(w, s);

    /// <summary>How fast somebody works now: how well they are, times the pace of the waking hours.</summary>
    public static double Pace(GameWorld w, Settler s) => s.Efficiency * (Settings(w).Enabled ? Settings(w).DayPace : 1);

    public static double MoodLoss(GameWorld w, Settler s) => Settings(w).TiredMood * Burden(w, s);

    /// <summary>Frights and wounds of the night come back in dreams, to some people only: the same roll all day long.</summary>
    public static bool TakesFright(GameWorld w, Settler s) =>
        BirthRoll.Unit(w.Seed, s.Id.Value, 0x5_1EE_0002UL + (ulong)w.Day * 0x9E37UL) < Settings(w).NightmareChance;

    /// <summary>Those who began this day without having slept enough.</summary>
    public static List<Settler> Sleepless(GameWorld w) =>
        Settings(w).Enabled ? [.. w.Settlers.Where(s => !s.Nursed && !LiesDown(s) && !SleepsByDay(w, s) && s is not { Soldier.OnDuty: true } && s.Rest < Settings(w).GoodMorning)] : [];
}
