using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>Enemies who yield and what may be done with them (stage С7, К3). Numbers: military.json, "captives"; no executions and no torture by design.</summary>
public static class CaptiveRules
{
    public static CaptiveSettings Settings(GameWorld w) => w.Defs.Military.Captives;

    public static Captive? Find(GameWorld w, int id) => w.Captives.FirstOrDefault(c => c.Id == id);

    // ----- Yielding -----

    /// <summary>Whether this enemy gives up now: it runs, one of ours is upon it, it is hurt or surrounded, and it is of that sort.</summary>
    public static bool Yields(GameWorld w, Enemy e)
    {
        var rules = Settings(w);
        if (!rules.Enabled || !e.Leaving || !MoraleRules.Fears(w, e) || w.Raids.FirstOrDefault(r => r.Id == e.Raid) is not { } raid) return false;
        var near = MoraleRules.Standing(w, e.Position).ToList();
        if (!near.Any(s => s.Position.DistanceTo(e.Position) <= rules.Near)) return false;
        if (e.Hp > rules.Hurt * w.EnemyMaxHp(e) && near.Count < rules.Surrounded * w.Enemies.Count(o => o.Raid == e.Raid && o.Position.DistanceTo(e.Position) <= MoraleRules.Settings(w).Near)) return false;
        var beaten = raid.Duel is { Phase: DuelPhase.Won } duel && duel.Chief == e.Id;
        return Roll(w, e.Id, 0x71E1D) < (beaten ? rules.ChiefYields : rules.Yields);
    }

    /// <summary>The fight is over: whoever is left runs for home and is not close to this place.</summary>
    public static bool IsOver(GameWorld w, Vec2 at) =>
        w.EnemyCount == 0 || !w.Enemies.Any(e => AlarmRules.Frightens(w, e) && (!e.Leaving || e.Position.DistanceTo(at) <= MoraleRules.Settings(w).Near));

    /// <summary>A draw that is always the same for one man and one question.</summary>
    internal static double Roll(GameWorld w, int id, ulong salt) =>
        new DeterministicRng(w.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)(id + 1)) ^ (salt * 0xD6E8FEB86659FD93UL)).NextDouble();

    // ----- The stockade -----

    public static int Cells(GameWorld w, BuildingId id) => w.GetBuilding(id) is { } b ? w.Defs.Building(b.DefId).Cells : 0;

    public static IEnumerable<Captive> In(GameWorld w, BuildingId prison) => w.Captives.Where(c => c.State == CaptiveState.Held && c.Prison == prison);

    /// <summary>Room left, not counting those on their way there.</summary>
    public static int Room(GameWorld w, BuildingId prison) =>
        w.IsComplete(prison) ? Cells(w, prison) - w.Captives.Count(c => c.Prison == prison && c.State is not (CaptiveState.Leaving or CaptiveState.Fleeing)) - w.Law.Jailed.Values.Count(x => x.Prison == prison.Value) : 0;

    /// <summary>The stockade is of use now: somebody sits there or waits to be led there.</summary>
    public static bool IsNeeded(GameWorld w, BuildingId prison) =>
        w.Law.Jailed.Values.Any(x => x.Prison == prison.Value) ||
        w.Captives.Any(c => c.State == CaptiveState.Held && c.Prison == prison || c.State is CaptiveState.Yielded or CaptiveState.Led);

    public static bool HasWarder(GameWorld w, BuildingId prison) => w.GetState(prison)?.Workers.Count > 0;

    /// <summary>Works in the yard now: by day, able to stand, not too hungry.</summary>
    public static bool IsAtWork(GameWorld w, Captive c) =>
        c is { State: CaptiveState.Held, Labour: true } && !w.Night && c.Health > Settings(w).Hurt / 2 && c.Food > Settings(w).Hungry;

    /// <summary>Its place in the yard before the door: each has his own.</summary>
    public static Vec2 Place(GameWorld w, Captive c)
    {
        if (c.Prison is not { } id || w.GetBuilding(id) is not { } b) return c.Position;
        if (!IsAtWork(w, c)) return b.Position;
        var i = In(w, id).TakeWhile(o => o.Id != c.Id).Count();
        var local = new Vec2((i % 2 == 0 ? 1 : -1) * (1.6 + i / 2 * 1.5), w.Defs.Building(b.DefId).Depth / 2 + 1.4);
        var p = b.Footprint.ToWorld(local);
        return w.Map.InWorldBounds(p) && w.Nav.IsWalkable(p) ? p : w.AccessPoint(id) ?? b.Position;
    }

    /// <summary>Chance that he breaks out in one night.</summary>
    public static double EscapeChance(GameWorld w, Captive c)
    {
        var rules = Settings(w);
        return Math.Clamp(rules.Escape * (c.Prison is { } id && HasWarder(w, id) ? rules.Warder : 1) * (w.Settlers.Any(s => WatchRules.Keeps(w, s)) ? rules.Watchman : 1)
            * (c.Labour ? rules.LabourEscape : 1) * (c.Food <= rules.Hungry ? rules.HungryEscape : 1) * (c.Chief ? rules.ChiefEscape : 1), 0, 1);
    }

    // ----- What his people give for him -----

    /// <summary>His faction, while there is one.</summary>
    public static Faction? Of(GameWorld w, Captive c) => c.Faction is { } id ? w.Diplomacy.Get(id) : null;

    public static int Ransom(GameWorld w, Captive c) => c.Chief ? Settings(w).ChiefRansom : Settings(w).Ransom;

    public static bool MayRansom(GameWorld w, Captive c) => c is { State: CaptiveState.Held, AnswerDay: null, Refused: false } && Of(w, c) is not null && Ransom(w, c) > 0;

    /// <summary>Days until a messenger is back with the answer.</summary>
    public static int AnswerDays(GameWorld w, Faction f) => 2 * WorldMapRules.DaysToPlayer(w, WorldMapRules.NearestToPlayer(w, f));

    /// <summary>How many of ours he is given back for.</summary>
    public static int Worth(GameWorld w, Captive c) => c.Chief ? Settings(w).ChiefWorth : 1;

    /// <summary>Our people in a faction's hands.</summary>
    public static IEnumerable<Embassy> Ours(GameWorld w, string faction) => w.Diplomacy.Embassies.Where(e => e.Faction == faction && e.Phase == EmbassyPhase.Held);

    /// <summary>The captives given for all of ours whom a faction holds, the least of them first; null = there are not enough.</summary>
    public static List<Captive>? Price(GameWorld w, string faction)
    {
        var wanted = Ours(w, faction).Sum(e => e.People.Count);
        if (wanted == 0) return null;
        var given = new List<Captive>();
        foreach (var c in Theirs(w, faction))
        {
            if (given.Sum(x => Worth(w, x)) >= wanted) break;
            given.Add(c);
        }
        return given.Sum(x => Worth(w, x)) >= wanted ? given : null;
    }

    /// <summary>A faction's men under lock here, common ones first.</summary>
    public static IEnumerable<Captive> Theirs(GameWorld w, string faction) =>
        w.Captives.Where(c => c.State == CaptiveState.Held && c.Faction == faction).OrderBy(c => c.Chief).ThenBy(c => c.Id);

    // ----- Stolen cattle -----

    /// <summary>What a faction asks for one head of what it drove away.</summary>
    public static int CattlePrice(GameWorld w, string kind) =>
        (int)Math.Ceiling(w.Defs.Livestock.Drover.Offers.Where(o => o.Kind == kind).Select(o => o.Coins).DefaultIfEmpty(0).Max() * Settings(w).CattlePrice);

    public static bool HasCattle(Faction f, string kind) => f.Cattle.GetValueOrDefault(kind) > 0;

    /// <summary>Sends one head of a kind home: it is driven here by the road.</summary>
    internal static void SendCattle(GameWorld w, Faction f, string kind, int heads, long day)
    {
        f.Cattle[kind] -= heads;
        if (f.Cattle[kind] <= 0) f.Cattle.Remove(kind);
        w.Diplomacy.CattleHome.Add(new CattleReturn { Faction = f.Id, Kind = kind, Heads = heads, Day = day });
    }

    // ----- Trophies -----

    /// <summary>The band has a banner beside its leader.</summary>
    public static bool HasBanner(GameWorld w, Raid raid) =>
        w.Defs.Military.Trophies is { BandFrom: > 0 } t && raid.InitialCount >= t.BandFrom && raid.Faction is { } id && w.Defs.Factions.Any(f => f.Id == id && !f.Brigands)
        && w.Defs.Enemy(raid.Enemy).Behavior == EnemyBehavior.Raider;

    /// <summary>Banners of enemies that hang in the barracks.</summary>
    public static int Hung(GameWorld w) =>
        w.Trophies.Count > 0 && w.Buildings.Any(b => w.Defs.Building(b.DefId).Barracks is not null && w.IsComplete(b.Id)) ? Math.Min(w.Trophies.Count, w.Defs.Military.Trophies.Most) : 0;

    /// <summary>Share of a fright that still gets through past the pride in them.</summary>
    public static double Pride(GameWorld w) => 1 - Hung(w) * w.Defs.Military.Trophies.Holds;

    /// <summary>The leader is down or taken: his banner is ours.</summary>
    internal static void TakeBanner(GameWorld w, Core.Events.EventBus events, Raid raid, Enemy e)
    {
        if (!MoraleRules.IsChief(raid, e) || !HasBanner(w, raid)) return;
        w.Trophies.Add(new Trophy(raid.Faction!, w.Day));
        events.Publish(new TrophyTaken(raid.Faction!, e.Position));
    }

    // ----- Going home -----

    /// <summary>Out of the gate and home.</summary>
    internal static void Release(GameWorld w, Captive x)
    {
        if (x.Taker is { } by && w.GetSettler(new SettlerId(by)) is { } leader) w.AbortPlan(leader);
        if (x.State == CaptiveState.Held && x.Prison is { } prison && w.AccessPoint(prison) is { } door) x.Position = x.PreviousPosition = door;
        Go(w, x, CaptiveState.Leaving);
    }

    internal static void Go(GameWorld w, Captive x, CaptiveState how) =>
        (x.State, x.Taker, x.Prison, x.Path, x.Labour, x.AnswerDay, x.Exit) = (how, null, null, null, false, null, Of(w, x)?.Home ?? x.Exit);

    internal static void Told(GameWorld w, Captive x, DeedKind deed, TaleKind tale, double attitude)
    {
        if (Of(w, x) is not { } f) return;
        FactionLore.Remember(w, f, deed, attitude);
        FameRules.Tell(w, tale, f);
    }
}
