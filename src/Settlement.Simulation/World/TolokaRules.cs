using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The haymaking day (stage С5, Х3): once a summer, on a dry day when much hay is still wanting, the whole village mows together
/// and gathers by the bonfire in the evening. Pure functions of the state.
/// </summary>
public static class TolokaRules
{
    public static TolokaSettings Settings(GameWorld w) => w.Defs.Livestock.Toloka;

    public static bool IsToday(GameWorld w) => w.Livestock.TolokaDay == w.Day;

    /// <summary>Hay barns in use, where people are to go.</summary>
    public static IEnumerable<Building> Barns(GameWorld w) =>
        w.Buildings.Where(b => w.Defs.Building(b.DefId).Harvest is { Mowing: true } && w.GetState(b.Id) is { IsComplete: true, Paused: false });

    /// <summary>Whether this morning is the one: the season, dry weather, no trouble, and enough hay still to make.</summary>
    public static bool IsDue(GameWorld w)
    {
        var rules = Settings(w);
        if (rules.Hay <= 0 || w.Season.Id != rules.Season || w.Defs.DayOfSeason(w.Day) < rules.FromDay || w.Livestock.TolokaDay >= 0 && w.Livestock.TolokaDay / w.Defs.Calendar.DaysPerYear == w.Day / w.Defs.Calendar.DaysPerYear) return false;
        return w.EnemyCount == 0 && !w.Famine && w.TutorialStep is null && w.Climate.Wet <= w.Defs.Livestock.Hay.MaxWet && !HayRules.IsRaining(w)
            && w.Settlers.Count(s => Joins(w, s)) >= rules.People && HayRules.Of(w).Missing >= rules.Hay && Barns(w).Any();
    }

    /// <summary>Everybody whose work can wait: not the healer, the watch, the herder or a soldier.</summary>
    public static bool Joins(GameWorld w, Settler s)
    {
        if (s is not { IsSoldier: false, Embassy: null, Disease: null, Wound: null, Hiding: false } || !FamilyRules.CanWork(w, s) || AgeRules.IsFading(s) || NightWorkRules.Keeps(w, s) || WatchRules.Keeps(w, s)) return false;
        return s.Workplace is not { } at || w.GetBuilding(at) is not { } b || w.Defs.Building(b.DefId) is { Healing: null, Alarm: null, Herding: null };
    }
}
