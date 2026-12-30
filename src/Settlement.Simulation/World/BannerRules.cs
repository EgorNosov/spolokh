using Settlement.Core.Defs;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>The banner of a squad (stage С7, К2): those who see it fear less, and its loss shakes everybody. Numbers: military.json, "banner".</summary>
public static class BannerRules
{
    public static BannerSettings Settings(GameWorld w) => w.Defs.Military.Banner;

    public static Settler? Bearer(GameWorld w, Squad squad) => squad.Bearer is { } id && squad.Members.Contains(new SettlerId(id)) ? w.GetSettler(new SettlerId(id)) : null;

    /// <summary>The banner flies where this soldier can see it.</summary>
    public static bool IsSeen(GameWorld w, Settler s) =>
        s.Soldier is { } soldier && w.Squads.GetValueOrDefault(soldier.Squad) is { } squad && Bearer(w, squad) is { Soldier.Broken: false } bearer
        && bearer.Position.DistanceTo(s.Position) <= MoraleRules.Settings(w).Near;

    public static bool CanMake(GameWorld w, Squad squad) =>
        Settings(w).Enabled && squad is { Banner: false, Levy: false } && squad.Members.Count > 0 && Settings(w).Cost.All(kv => w.Storages().Sum(x => x.Storage.Available(kv.Key)) >= kv.Value);

    /// <summary>Who carries it: anybody but the commander, if there is another; the most seasoned of them.</summary>
    internal static Settler? Choose(GameWorld w, Squad squad, Func<Settler, bool>? of = null)
    {
        var leader = MoraleRules.Commander(w, squad);
        return squad.Members.Select(w.GetSettler).OfType<Settler>().Where(s => s is { Soldier.Broken: false, Health: > 0 } && (of is null || of(s)))
            .OrderBy(s => s.Id == leader?.Id ? 1 : 0).ThenByDescending(s => MoraleRules.Experience(w, s)).ThenBy(s => s.Id.Value).FirstOrDefault();
    }
}
