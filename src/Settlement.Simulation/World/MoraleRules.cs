using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The spirit of those who fight (stage С7, К1), 0..1: what takes it away, what holds it up, who breaks and runs.
/// All numbers: military.json, "morale"; how easily each kind is frightened: "fear" of a unit and of an enemy.
/// </summary>
public static class MoraleRules
{
    public static MoraleSettings Settings(GameWorld w) => w.Defs.Military.Morale;
    public static bool Enabled(GameWorld w) => Settings(w).BreaksBelow > 0;

    /// <summary>This kind of enemy may lose heart; beasts and monsters go by their own rules.</summary>
    public static bool Fears(GameWorld w, Enemy e) => Enabled(w) && w.Defs.Enemy(e.DefId).Fear > 0;

    // ----- Our own -----

    /// <summary>What has seasoned somebody: battles come through, enemies struck down, towns taken, and the lessons of a veteran.</summary>
    public static int Experience(GameWorld w, Settler s) =>
        Settings(w).Deeds.Sum(d => s.Deeds.GetValueOrDefault(d)) + s.Battles + (s.Soldier is { Drilled: true } ? VeteranRules.Settings(w).Drill : 0);

    /// <summary>Who leads a squad: the one the player chose, while they stand; else the most seasoned of those with it, the longest in it of equals. The next one steps up when they fall. The warlord is over all of them and leads a squad only when there is nobody else.</summary>
    public static Settler? Commander(GameWorld w, Squad squad)
    {
        if (squad.Leader is { } chosen && squad.Members.Contains(new SettlerId(chosen)) && w.GetSettler(new SettlerId(chosen)) is { Soldier.Broken: false } named) return named;
        Settler? best = null, chief = null;
        var most = -1;
        foreach (var id in squad.Members)
            if (w.GetSettler(id) is not { Soldier.Broken: false } s) continue;
            else if (WarlordRules.Is(w, s)) chief = s;
            else if (Experience(w, s) is var seen && seen > most) (best, most) = (s, seen);
        return best ?? chief;
    }

    /// <summary>The most spirit somebody can have now: the hungry, the sleepless and the wounded fight with half a heart.</summary>
    public static double Ceiling(GameWorld w, Settler s)
    {
        var rules = Settings(w);
        return Math.Max(rules.RalliesAt, 1 - WarRules.Grudge(w, s) - WarRules.SpiritLoss(w) - rules.Hungry * Want(w, s.Needs[w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed)]) - rules.Tired * Want(w, s.Rest) - (s.Wound is null ? 0 : rules.Wounded)); // whoever ran must be able to calm down
    }

    private static double Want(GameWorld w, double level) => Math.Clamp(1 - level / Settings(w).WeakBelow, 0, 1);

    /// <summary>How much of a fright gets through to somebody: by training, experience, the commander beside them, walls, the bell and the banner.</summary>
    public static double Fear(GameWorld w, Settler s)
    {
        if (s.Soldier is not { GarrisonedIn: null } soldier) return 0; // nobody is afraid in a tower
        var rules = Settings(w);
        return w.Defs.Unit(soldier.Unit).Fear
            * (1 - Math.Min(rules.SeasonedMost, Experience(w, s) * rules.Seasoned))
            * (HasCommander(w, s) ? rules.Commander : 1)
            * (WarlordRules.Over(w, s)?.Holds ?? 1)
            * (BehindWalls(w, s) ? rules.Walls : 1)
            * (HearsBell(w, s) ? rules.Bell : 1)
            * (BannerRules.IsSeen(w, s) ? BannerRules.Settings(w).Holds : 1)
            * (WarRules.HasSpoils(w, s) ? w.Defs.Military.Spoils.Holds : 1)
            * (soldier.Gear.Exists(g => g is { Name: not null, From: not null }) ? NamedArms.Settings(w).Heir : 1)
            * (s.Charm is null ? 1 : CharmRules.Settings(w).Holds)
            * CaptiveRules.Pride(w);
    }

    /// <summary>The commander stands near; whoever leads has only themselves.</summary>
    public static bool HasCommander(GameWorld w, Settler s) =>
        s.Soldier is { } soldier && w.Squads.GetValueOrDefault(soldier.Squad) is { } squad && Commander(w, squad) is { } leader && leader.Id != s.Id
        && leader.Position.DistanceTo(s.Position) <= Settings(w).Near;

    public static bool BehindWalls(GameWorld w, Settler s) => w.Buildings.Any(b =>
        w.Defs.Building(b.DefId) is var def && (def.Wall || def.Gate || def.Defense is not null) && b.Position.DistanceTo(s.Position) <= Settings(w).WallReach && w.IsComplete(b.Id));

    public static bool HearsBell(GameWorld w, Settler s) => AlarmRules.Tolling(w) is { Count: > 0 } bells && AlarmRules.Hears(w, bells, s.Position);

    /// <summary>Soldiers who still stand near a point.</summary>
    public static IEnumerable<Settler> Standing(GameWorld w, Vec2 at) =>
        w.Settlers.Where(s => s is { Soldier: { Broken: false, GarrisonedIn: null }, Health: > 0 } && s.Position.DistanceTo(at) <= Settings(w).Near);

    /// <summary>Enemies who still fight near a point, as far as our own know of them.</summary>
    public static IEnumerable<Enemy> Foes(GameWorld w, Vec2 at) =>
        w.Enemies.Where(e => !e.Leaving && !DuelRules.IsTruce(w, e) && AlarmRules.Frightens(w, e) && e.Position.DistanceTo(at) <= Settings(w).Near);

    /// <summary>How much stronger the enemies near a point are than our own there, by strength left: 0 = no stronger, 1 = twice; at most <see cref="MoraleSettings.OddsMost"/>.</summary>
    public static double Odds(GameWorld w, Vec2 at, bool forEnemy = false)
    {
        var ours = Standing(w, at).Sum(s => w.MaxHpOf(s) * s.Health)
            + w.Diplomacy.Parties.Where(p => p.Kind == Diplomacy.PartyKind.Reinforcement && p.Position.DistanceTo(at) <= Settings(w).Near).Sum(p => p.Members.Sum(m => m.Hp));
        var theirs = Foes(w, at).Sum(e => e.Hp);
        var (many, few) = forEnemy ? (ours, theirs) : (theirs, ours);
        return many <= 0 ? 0 : few <= 0 ? Settings(w).OddsMost : Math.Clamp(many / few - 1, 0, Settings(w).OddsMost);
    }

    /// <summary>From this spirit on somebody who ran comes back.</summary>
    public static bool IsCalm(GameWorld w, Settler s) => s.Soldier!.Spirit >= Settings(w).RalliesAt;

    public static double SpiritOf(GameWorld w, Squad squad) =>
        squad.Members.Select(w.GetSettler).OfType<Settler>().Select(s => s.Soldier!.Spirit).DefaultIfEmpty(1).Average();

    internal static void Scare(GameWorld w, Settler s, double by)
    {
        if (!Enabled(w) || s.Soldier is not { } soldier) return;
        soldier.Spirit = Math.Clamp(soldier.Spirit - by * Fear(w, s), 0, 1);
    }

    // ----- The enemy -----

    /// <summary>The leader of a band: the first of those who came.</summary>
    public static bool IsChief(Raid raid, Enemy e) => raid.Members is [var first, ..] && first == e.Id;

    internal static void Scare(GameWorld w, Enemy e, double by)
    {
        if (!Fears(w, e)) return;
        var led = w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { } raid && !IsChief(raid, e) && raid.Members is [var first, ..]
            && w.GetEnemy(first) is { Leaving: false } chief && chief.Position.DistanceTo(e.Position) <= Settings(w).Near;
        e.Spirit = Math.Clamp(e.Spirit - by * w.Defs.Enemy(e.DefId).Fear * (led ? Settings(w).Commander : 1) * (WarlordRules.Over(w, e)?.Holds ?? 1), 0, 1);
    }

    // ----- What everybody sees -----

    /// <summary>One of ours fell or ran: those beside lose heart, the enemies near take it.</summary>
    internal static void Lost(GameWorld w, Settler s, double fright, bool commander)
    {
        if (!Enabled(w)) return;
        var rules = Settings(w);
        foreach (var o in Standing(w, s.Position).Where(o => o.Id != s.Id).ToList()) Scare(w, o, fright * (commander ? rules.LeaderLost : 1));
        foreach (var e in Foes(w, s.Position)) e.Spirit = Math.Min(1, e.Spirit + rules.Cheer);
    }

    /// <summary>An enemy fell or ran.</summary>
    internal static void Lost(GameWorld w, Enemy e, Raid? raid, double fright)
    {
        if (!Enabled(w)) return;
        var rules = Settings(w);
        var chief = raid is not null && IsChief(raid, e);
        foreach (var o in w.Enemies.Where(o => o.Id != e.Id && o.Raid == e.Raid && !o.Leaving && o.Position.DistanceTo(e.Position) <= rules.Near)) Scare(w, o, fright * (chief ? rules.LeaderLost : 1));
        // The warlord is down: the whole army hears of it.
        if (chief && raid!.Warlord is not null)
            foreach (var o in w.Enemies.Where(o => o.Id != e.Id && o.Raid == e.Raid && !o.Leaving)) Scare(w, o, WarlordRules.Settings(w).Lost);
        foreach (var s in Standing(w, e.Position)) s.Soldier!.Spirit = Math.Min(Math.Max(Ceiling(w, s), s.Soldier.Spirit), s.Soldier.Spirit + rules.Cheer);
    }
}
