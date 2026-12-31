using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Threats;

namespace Settlement.Simulation.World;

/// <summary>
/// Who fights for a faction (stage "New troops", Д2): its kinds of fighters and their shares (diplomacy.json, "troops"), and the one who leads a
/// band. Strength is counted in plain warriors: a knight is worth more than one, so fewer of them come.
/// </summary>
public static class TroopRules
{
    public static TroopSettings Of(GameWorld w, string? faction) => w.Defs.Factions.FirstOrDefault(f => f.Id == faction)?.Troops ?? TroopSettings.None;

    public static BandLeaderSettings Leaders(GameWorld w) => w.Defs.Diplomacy.BandLeader;

    /// <summary>What one of a kind is worth, in plain warriors.</summary>
    public static double Worth(GameWorld w, string? kind) => kind is null ? 1 : w.Defs.Enemy(kind).Worth;

    public static bool Shoots(GameWorld w, EnemyDef def) => def.Range > w.Defs.Military.MeleeRange;

    /// <summary>How close it comes to strike, steal or set fire: an archer too, when there is nobody to shoot at.</summary>
    public static double Reach(GameWorld w, EnemyDef def) => Shoots(w, def) ? Math.Min(def.Range, w.Defs.Military.MeleeRange) : def.Range;

    /// <summary>
    /// Who sets out when a faction sends as much as so many plain warriors: by the shares of its kinds, whoever is furthest behind its share first.
    /// The leader (if so many go that they need one) comes first, those who shoot last.
    /// </summary>
    public static List<string> Muster(GameWorld w, string? faction, int warriors)
    {
        var troops = Of(w, faction);
        var plain = w.Defs.Diplomacy.WarEnemy;
        if (troops.Kinds.Count == 0) return [.. Enumerable.Repeat(plain, warriors)];
        var all = troops.Kinds.Sum(k => k.Share);
        var sent = new double[troops.Kinds.Count];
        var people = new List<string>();
        while (true)
        {
            var next = 0;
            for (var i = 1; i < sent.Length; i++)
                if (Behind(i) > Behind(next) + 1e-9) next = i;
            var worth = Worth(w, troops.Kinds[next].Unit);
            if (people.Count > 0 && sent.Sum() + worth / 2 > warriors) break;
            sent[next] += worth;
            people.Add(troops.Kinds[next].Unit);
        }
        var leader = LedBy(w, faction, people.Count);
        if (leader is not null && !people.Remove(leader.Unit)) people.RemoveAt(people.Count - 1);
        people = [.. people.OrderBy(k => Shoots(w, w.Defs.Enemy(k)) ? 1 : 0)];
        if (leader is not null) people.Insert(0, leader.Unit);
        return people;

        double Behind(int i) => troops.Kinds[i].Share / all * warriors - sent[i];
    }

    /// <summary>The one who leads a band of so many; null = too few, or the faction has none.</summary>
    public static BandLeaderDef? LedBy(GameWorld w, string? faction, int count) => count >= Leaders(w).From ? Of(w, faction).Leader : null;

    /// <summary>The leader of a faction's band: stronger than the rest. A band of robbers has one too, but only in name.</summary>
    public static bool Leads(GameWorld w, Enemy e) => w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { Led: true } raid && MoraleRules.IsChief(raid, e);

    private static readonly BandLeaderSettings Common = new();

    /// <summary>How much stronger he is than others of his kind: the leader of a band, a warlord, or nobody in particular.</summary>
    public static BandLeaderSettings Chief(GameWorld w, Enemy e) => !Leads(w, e) ? Common : WarlordRules.Leads(w, e) ? WarlordRules.Settings(w).Enemy : Leaders(w);

    /// <summary>What the leader of a band is called.</summary>
    public static string? Title(GameWorld w, string? faction, bool warlord) => Of(w, faction).Leader is { } leader ? warlord && leader.Warlord.Length > 0 ? leader.Warlord : leader.Name : null;

    // ----- One of a party -----

    public static EnemyDef Unit(GameWorld w, PartyMember m) => w.Defs.Enemy(m.Kind ?? w.Defs.Diplomacy.WarEnemy);
    private static BandLeaderSettings Chief(GameWorld w, Party p, PartyMember m) => !(p.Led && p.Members is [var first, ..] && first == m) ? Common : p.Warlord is null ? Leaders(w) : WarlordRules.Settings(w).Enemy;
    public static double MaxHp(GameWorld w, Party p, PartyMember m) => Unit(w, m).Hp * (PartyRules.RaceOf(w, p.Faction)?.HpMultiplier ?? 1) * Chief(w, p, m).Hp;
    /// <summary>Hit points of those who are left, if none were hurt.</summary>
    public static double MaxHp(GameWorld w, Party p) => p.Members.Sum(m => MaxHp(w, p, m));
    public static double Attack(GameWorld w, Party p, PartyMember m) => Unit(w, m).Attack * (PartyRules.RaceOf(w, p.Faction)?.AttackMultiplier ?? 1) * Chief(w, p, m).Attack;
    public static double Defense(GameWorld w, Party p, PartyMember m) => Unit(w, m).Defense + Chief(w, p, m).Armour;

    // ----- Behind the walls -----

    /// <summary>How much better a town is held by those who shoot from its walls.</summary>
    public static double FromTheWalls(GameWorld w, string faction)
    {
        var kinds = Of(w, faction).Kinds;
        return kinds.Count == 0 ? 1 : 1 + w.Defs.Diplomacy.Campaign.Archers * kinds.Where(k => Shoots(w, w.Defs.Enemy(k.Unit))).Sum(k => k.Share) / kinds.Sum(k => k.Share);
    }

    // ----- Words -----

    /// <summary>"лицарі (2), воїни (3)".</summary>
    public static string Count(GameWorld w, IEnumerable<string> kinds)
    {
        var people = kinds.ToList();
        return string.Join(", ", w.Defs.Threats.Enemies.Select(e => (e, N: people.Count(k => k == e.Id))).Where(x => x.N > 0)
            .Select(x => x.N == 1 ? x.e.Name.ToLowerInvariant() : $"{Many(x.e)} ({x.N})"));
    }

    /// <summary>"лицарі, воїни": what everybody knows of a faction's warriors.</summary>
    public static string Kinds(GameWorld w, string? faction) =>
        Of(w, faction).Kinds is { Count: > 0 } kinds ? string.Join(", ", kinds.Select(k => Many(w.Defs.Enemy(k.Unit)))) : Many(w.Defs.Enemy(w.Defs.Diplomacy.WarEnemy));

    private static string Many(EnemyDef e) => (e.Names.Length > 0 ? e.Names : e.Name).ToLowerInvariant();

    /// <summary>Who has come, and who leads them.</summary>
    public static string Band(GameWorld w, Raid raid)
    {
        var kinds = raid.Members.Select(w.GetEnemy).OfType<Enemy>().Select(e => e.DefId).ToList();
        return Sentence(Count(w, kinds) + (raid.Led && Title(w, raid.Faction, raid.Warlord is not null) is { } title ? $", веде {title.ToLowerInvariant()}" + (raid.Warlord is { } temper ? $" ({WarlordRules.Temper(w, temper).Name.ToLowerInvariant()})" : "") : ""));
    }

    private static string Sentence(string text) => text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..] + ".";
}
