using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The warlord (stage "New troops", Д4): one over the whole army. The army puts forward those who came through the most battles, the player chooses one for life.
/// Whoever fights near a warlord fights better, by the warlord's temper; an enemy army has one too when it is big enough. Numbers: military.json, "warlord".
/// </summary>
public static class WarlordRules
{
    public static WarlordSettings Settings(GameWorld w) => w.Defs.Military.Warlord;

    public static TemperDef Temper(GameWorld w, string id) => Settings(w).Tempers.First(t => t.Id == id);

    public static bool Is(GameWorld w, Settler s) => w.Warlord is { } x && x.Settler == s.Id.Value;

    /// <summary>Ours, at home or on a campaign.</summary>
    public static Settler? Of(GameWorld w) => w.Warlord is { } x ? w.GetSettler(new SettlerId(x.Settler)) ?? w.GetAway(new SettlerId(x.Settler)) : null;

    // ----- Beside our own -----

    /// <summary>The temper of our warlord if they stand near enough to lead this soldier; the warlord is near themselves.</summary>
    public static TemperDef? Over(GameWorld w, Settler s) =>
        w.Warlord is { } x && s.Soldier is not null && w.GetSettler(new SettlerId(x.Settler)) is { Soldier: { Broken: false }, Health: > 0 } chief
        && chief.Position.DistanceTo(s.Position) <= Settings(w).Near ? Temper(w, x.Temper) : null;

    /// <summary>The temper of our warlord if they go along with these people.</summary>
    public static TemperDef? Among(GameWorld w, IEnumerable<Settler> people) => w.Warlord is { } x && people.Any(s => s.Id.Value == x.Settler) ? Temper(w, x.Temper) : null;

    // ----- The enemy's -----

    /// <summary>He leads this very band.</summary>
    public static bool Leads(GameWorld w, Enemy e) => w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { Warlord: not null } raid && MoraleRules.IsChief(raid, e);

    /// <summary>The temper of the enemy's warlord if he is near this one of his.</summary>
    public static TemperDef? Over(GameWorld w, Enemy e) =>
        w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { Warlord: { } temper, Members: [var first, ..] } && w.GetEnemy(first) is { Leaving: false } chief
        && chief.Position.DistanceTo(e.Position) <= Settings(w).Near ? Temper(w, temper) : null;

    /// <summary>The temper of the warlord who goes with an army worth so many plain warriors; null = it is too small for one, or its people have none.</summary>
    internal static string? For(GameWorld w, string? faction, int warriors) =>
        Settings(w) is { Enabled: true, Enemy.From: > 0 } rules && warriors >= rules.Enemy.From && TroopRules.Of(w, faction).Leader is { Warlord.Length: > 0 }
            ? rules.Tempers[(int)(CaptiveRules.Roll(w, (int)w.Day, 0x3A710UL + (ulong)warriors) * rules.Tempers.Count)].Id : null;

    /// <summary>The temper of the one who holds the capital of these people with so many warriors: the same all year long (Д8).</summary>
    internal static TemperDef? AtHome(GameWorld w, string faction, int warriors) =>
        Settings(w) is { Enabled: true, Enemy.From: > 0 } rules && warriors >= Math.Max(1, rules.HomeFrom) && TroopRules.Of(w, faction).Leader is { Warlord.Length: > 0 }
            ? rules.Tempers[(int)(CaptiveRules.Roll(w, faction.Sum(c => c), 0x3A711UL + (ulong)(w.Day / w.Defs.Calendar.DaysPerYear)) * rules.Tempers.Count)] : null;

    // ----- Counsel -----

    /// <summary>What a warlord says of a march: against such odds never, better wait, or go.</summary>
    public enum Counsel { Never, Wait, Go }

    /// <summary>The word of our warlord on ours against the most the enemy may have, by their temper (Д5); null = there is nobody to ask. It binds nobody.</summary>
    public static Counsel? Advises(GameWorld w, double ours, double theirs)
    {
        if (Of(w) is null || w.Warlord is not { } x) return null;
        var dares = Temper(w, x.Temper).Dares;
        return ours >= theirs * dares ? Counsel.Go : ours >= theirs * dares * Hopeless ? Counsel.Wait : Counsel.Never;
    }

    /// <summary>With less than this share of what they ask for, it is folly.</summary>
    private const double Hopeless = 0.6;

    // ----- Who may become one -----

    /// <summary>The army is big enough to want one; those called to arms do not count.</summary>
    public static bool IsArmy(GameWorld w) => w.Squads.Values.Count(q => !q.Levy && q.Members.Count > 0) >= Settings(w).Squads;

    private static bool Fits(GameWorld w, Settler? s) =>
        s is { Soldier: { } q, Health: > 0 } && q.Unit != w.Defs.Military.LevyUnit && s.Battles >= Settings(w).OtherBattles && !AgeRules.IsFading(s);

    /// <summary>Those the army puts forward now, the most seasoned first; empty = nobody has seen enough yet, or there is no choice.</summary>
    internal static List<WarlordBid> Bids(GameWorld w)
    {
        var rules = Settings(w);
        if (!rules.Enabled || w.Warlord is not null || w.Day < w.WarlordNotBefore || !IsArmy(w)) return [];
        // Those put forward already stay, with the temper they are known for.
        var bids = w.WarlordBids.Where(b => Fits(w, w.GetSettler(new SettlerId(b.Settler)))).ToList();
        var free = w.Settlers.Where(s => Fits(w, s) && bids.All(b => b.Settler != s.Id.Value)).OrderByDescending(s => MoraleRules.Experience(w, s)).ThenBy(s => s.Id.Value).ToList();
        if (bids.Count == 0 && !free.Any(s => s.Battles >= rules.Battles)) return [];
        // Each of another temper, so that there is something to choose.
        foreach (var s in free)
        {
            var left = rules.Tempers.Where(t => bids.All(b => b.Temper != t.Id)).ToList();
            if (bids.Count >= rules.Bids || left.Count == 0) break;
            bids.Add(new WarlordBid(s.Id.Value, left[(int)(CaptiveRules.Roll(w, s.Id.Value, 0x7E3AUL) * left.Count)].Id));
        }
        return bids.Count < 2 ? [] : bids;
    }

    public static bool MayChoose(GameWorld w, int settler) =>
        w.Warlord is null && w.WarlordBids.Any(b => b.Settler == settler) && Fits(w, w.GetSettler(new SettlerId(settler)));

    /// <summary>The warlord is dead: every soldier loses heart, wherever they stand.</summary>
    internal static void Mourn(GameWorld w)
    {
        foreach (var s in w.Settlers.Where(s => s.IsSoldier)) MoraleRules.Scare(w, s, Settings(w).Lost);
    }
}

/// <summary>Heads of monsters on the wall of the barracks (Д4): brought by those who hunt them. Numbers: military.json, "trophies"; whose head: threats.json, "head".</summary>
public static class HeadRules
{
    /// <summary>So many hang there.</summary>
    public static int Hung(GameWorld w) =>
        w.Heads.Count > 0 && w.Buildings.Any(b => w.Defs.Building(b.DefId).Barracks is not null && w.IsComplete(b.Id)) ? Math.Min(w.Heads.Count, w.Defs.Military.Trophies.HeadsMost) : 0;

    /// <summary>What the sight of them adds to everybody's mood.</summary>
    public static double Mood(GameWorld w) => Hung(w) * w.Defs.Military.Trophies.HeadMood;

    /// <summary>The one who takes the head: a hunter of monsters who fought it and lives.</summary>
    internal static Settler? Hunter(GameWorld w, Enemy slain) =>
        w.Defs.Enemy(slain.DefId).Head.Length == 0 || w.Raids.FirstOrDefault(r => r.Id == slain.Raid) is not { } raid ? null
            : w.Settlers.Where(s => s is { Soldier: { } q, Health: > 0 } && raid.Fighters.Contains(s.Id.Value) && w.Defs.Unit(q.Unit).TakesHeads)
                .OrderBy(s => s.Position.DistanceTo(slain.Position)).ThenBy(s => s.Id.Value).FirstOrDefault();
}
