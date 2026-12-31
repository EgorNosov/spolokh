using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;

namespace Settlement.Simulation.World;

/// <summary>
/// The dead who are not buried (stage "New troops", Д5). After some days one of them may rise by night, go from house to house and drink the strength of those asleep;
/// at dawn it falls where it stands and is a body again, which can be buried. Slain, it lies still for good. Numbers: threats.json, "risen". Pure functions but for the internal ones.
/// </summary>
public static class RisenRules
{
    public static RisenSettings Settings(GameWorld w) => w.Defs.Threats.Risen;

    /// <summary>They rise by themselves in this game.</summary>
    public static bool Enabled(GameWorld w) => w.ThreatsEnabled && Possible(w);

    /// <summary>The data know such a thing: then the creative mode may call one, dangers or none.</summary>
    internal static bool Possible(GameWorld w) => Settings(w).Enemy.Length > 0 && WatchRules.Settings(w).Enabled && SleepRules.Settings(w).Enabled;

    /// <summary>This one could rise: a grown-up nobody has laid to rest or slain already. Children lie still.</summary>
    public static bool MayRise(GameWorld w, Body b) => !b.Still && !(b.Age < w.Defs.Population.Life.AdultAge);

    /// <summary>Lies long enough for the ravens to gather: told of, and it may rise soon.</summary>
    public static bool IsRestless(GameWorld w, Body b, double now) => Enabled(w) && MayRise(w, b) && now - b.DiedAt >= Settings(w).WarnDays;

    /// <summary>The haunter that walks now, if any.</summary>
    public static Raid? Walking(GameWorld w) => w.Raids.FirstOrDefault(r => r.Risen is not null);

    /// <summary>Share left of the chance by what the village keeps against it.</summary>
    public static double Ward(GameWorld w) => CraftRules.Relics(w).Aggregate(1.0, (x, r) => x * r.Rises);

    /// <summary>The one who rises this night: the longest dead first, each with its own luck.</summary>
    internal static Body? Rises(GameWorld w, double now) =>
        !Enabled(w) || Walking(w) is not null ? null
            : w.Bodies.Where(b => b.Bearer is null && MayRise(w, b) && now - b.DiedAt >= Settings(w).AfterDays).OrderBy(b => b.DiedAt).ThenBy(b => b.Id.Value)
                .FirstOrDefault(b => BirthRoll.Unit(w.Seed, b.Id.Value * 397 + (int)w.Day, 0x5_1EE_0D05UL) < Settings(w).Chance * Ward(w));

    internal static Raid Rise(GameWorld w, EventBus events, Body body, double seconds)
    {
        w.RemoveBody(body.Id);
        body.Walked = true;
        w.RisenRestsUntil = w.Day + Settings(w).EveryDays;
        var id = w.Defs.Threats.Events.FirstOrDefault(e => e.Kind == ThreatKind.Risen)?.Id ?? Settings(w).Enemy;
        var raid = w.StartRaid(id, Settings(w).Enemy, body.Position, 1, seconds, quiet: true);
        raid.Risen = body;
        events.Publish(new EnemySpawned(w.GetEnemy(raid.Members[0])!));
        events.Publish(new RaidArrived(raid.Id, id, raid.Enemy, 1));
        return raid;
    }

    /// <summary>It falls and is a body again.</summary>
    internal static void Fall(GameWorld w, Raid raid, Vec2 at, bool slain)
    {
        if (raid.Risen is not { } body) return;
        (raid.Risen, body.Position, body.Still) = (null, at, body.Still || slain);
        w.LayDown(body);
    }

    /// <summary>Those asleep in a house whose strength it may take: grown-ups in good health.</summary>
    public static IEnumerable<Settler> Sleepers(GameWorld w, Buildings.Building house) =>
        w.Settlers.Where(s => s is { Nursed: false, Disease: null, Wound: null } && s.Health >= Settings(w).Spares && !FamilyRules.IsChild(w, s) && s.Sheltered && SleepRules.IsAsleep(s)
            && s.Position.DistanceTo(house.Position) <= Math.Max(house.Footprint.Width, house.Footprint.Depth) / 2 + w.Defs.Population.InteractDistance + 1
            && (s.Home == house.Id || QuarantineRules.BedOf(w, s) == house.Id));

    /// <summary>The next house it goes to: its own first, then the nearest where somebody sleeps and it has not been this night. Walls keep it out.</summary>
    internal static Buildings.Building? NextHouse(GameWorld w, Enemy e, Raid raid) =>
        e.Visited.Count >= Settings(w).Houses ? null
            : Homes(w, raid, e.Position).Where(b => !e.Visited.Contains(b.Id.Value) && Sleepers(w, b).Any())
                .FirstOrDefault(b => w.EnemyApproach(b.Id, e.Position) is not null);

    /// <summary>Where people live: its own home first, then the nearest.</summary>
    internal static IEnumerable<Buildings.Building> Homes(GameWorld w, Raid raid, Vec2 from) =>
        w.Buildings.Where(b => w.BedsOf(b.Id) > 0 && w.IsComplete(b.Id)).OrderBy(b => raid.Risen?.Home == b.Id ? 0 : 1).ThenBy(b => b.Position.DistanceTo(from)).ThenBy(b => b.Id.Value);

    /// <summary>Takes the strength of the strongest one asleep there.</summary>
    internal static Settler? Drink(GameWorld w, Buildings.Building house)
    {
        if (Sleepers(w, house).OrderByDescending(s => s.Health).ThenBy(s => s.Id.Value).FirstOrDefault() is not { } s) return null;
        s.Health = Math.Max(0, s.Health - Settings(w).Drink);
        s.Rest = Math.Max(0, s.Rest - Settings(w).Tires);
        s.HarmCause = Settings(w).Enemy;
        return s;
    }
}

/// <summary>
/// A monster that lies in its lair and drags off whoever comes near alone (Д5): a company it leaves alone, and neighbours can pull its victim out.
/// Numbers: threats.json, "lair" of an enemy.
/// </summary>
public static class LurkerRules
{
    /// <summary>What a settler dies of whom nobody pulled out: no body is left.</summary>
    public const string Taken = "taken";
    /// <summary>Nearer than this to its lair it lies there.</summary>
    private const double Home = 2.5;

    public static bool IsLurker(GameWorld w, Enemy e) => w.Defs.Enemy(e.DefId).Lair is not null;

    /// <summary>It lies in its lair and nobody need run from it.</summary>
    public static bool Lies(GameWorld w, Enemy e) =>
        IsLurker(w, e) && e.Holding is null && w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { } raid && raid.Exit.DistanceTo(e.Position) <= Home;

    /// <summary>It lies or creeps through the reeds: nobody runs from it until it has somebody in its arms.</summary>
    public static bool Creeps(GameWorld w, Enemy e) => IsLurker(w, e) && e.Holding is null;

    /// <summary>Where people had better not go alone now: a lair with somebody in it, or one foretold; and how far around it.</summary>
    public static IEnumerable<(Vec2 At, double Radius)> Danger(GameWorld w)
    {
        if (w.Omen is { Place: { } at } omen && w.Defs.Threats.Events.FirstOrDefault(e => e.Id == omen.Event)?.Enemy is { } enemy) yield return (at, w.Defs.Enemy(enemy).AggroRadius);
        foreach (var raid in w.Raids)
            if (w.Defs.Enemy(raid.Enemy) is { Lair: not null } def && raid.Members.Any(id => w.GetEnemy(id) is { Leaving: false })) yield return (raid.Exit, def.AggroRadius);
    }

    /// <summary>The lurker that has this one in its arms.</summary>
    public static Enemy? HolderOf(GameWorld w, Settler s) => w.EnemyCount == 0 ? null : w.Enemies.FirstOrDefault(e => e.Holding == s.Id);

    /// <summary>The place for a lair: the nearest to the village that is far enough from every building and can be left on foot. Null = there is none on this map.</summary>
    internal static Vec2? FindLair(GameWorld w, LairDef lair)
    {
        var heart = w.SettlementHeart();
        var region = w.EnemyNav.RegionOf(heart);
        var size = w.Map.CellSize;
        var (cx, cy, r) = ((int)(heart.X / size), (int)(heart.Y / size), (int)Math.Ceiling(lair.Within / size));
        Vec2? best = null;
        var least = lair.Within;
        for (var y = Math.Max(0, cy - r); y <= Math.Min(w.Map.Height - 1, cy + r); y++)
            for (var x = Math.Max(0, cx - r); x <= Math.Min(w.Map.Width - 1, cx + r); x++)
            {
                if (w.Defs.Terrain(w.Map.TerrainAt(x, y)).Id != lair.Terrain) continue;
                var p = w.Map.CellCenter(x, y);
                var far = p.DistanceTo(heart);
                if (far >= least || !w.EnemyNav.IsGround(p) || w.EnemyNav.RegionOf(p) != region || w.Buildings.Any(b => w.DistanceToBuilding(b, p) < lair.Apart)) continue;
                (best, least) = (p, far);
            }
        return best;
    }

    /// <summary>Whom it goes for now: a lonely grown-up near its lair.</summary>
    internal static Settler? Prey(GameWorld w, Enemy e, EnemyDef def, Vec2 lair)
    {
        var region = w.EnemyNav.RegionOf(e.Position);
        return AlarmRules.Prey(w, w.Settlers.Where(s => !s.Sheltered && s is { IsSoldier: false, Health: > 0, Carrier: null, Embassy: null } && !FamilyRules.IsChild(w, s)
            && s.Position.DistanceTo(lair) <= def.AggroRadius && w.EnemyNav.RegionOf(s.Position) == region), e.Position);
    }

    /// <summary>Enough people have hold of the victim: grown-ups who can stand, or a single soldier.</summary>
    internal static bool PulledOut(GameWorld w, Settler victim, LairDef lair)
    {
        var near = w.Settlers.Where(s => s != victim && !s.Sheltered && s is { Health: > 0, Carrier: null } && !FamilyRules.IsChild(w, s) && s.Position.DistanceTo(victim.Position) <= lair.Reach).ToList();
        return near.Any(s => s.IsSoldier) || near.Count >= lair.Helpers;
    }

    /// <summary>The nearest one who cries for help and whom somebody else has not enough helpers for.</summary>
    internal static Settler? ToHelp(GameWorld w, Settler s)
    {
        if (w.EnemyCount == 0) return null;
        foreach (var e in w.Enemies)
        {
            if (e.Holding is not { } id || id == s.Id || w.Defs.Enemy(e.DefId).Lair is not { } lair || w.GetSettler(id) is not { Health: > 0 } victim) continue;
            if (victim.Position.DistanceTo(s.Position) > w.InSight(lair.Calls) || w.Nav.RegionOf(victim.Position) != w.Nav.RegionOf(s.Position)) continue;
            // One more than needed runs, in case somebody comes too late.
            if (w.Settlers.Count(o => o != s && Helps(o, id)) <= lair.Helpers) return victim;
        }
        return null;
    }

    public static bool Helps(Settler s, SettlerId victim) => s.Plan.Skip(s.StepIndex).Any(p => p.Kind == StepKind.PullOut && p.Amount == victim.Value);

    /// <summary>It lets go of whom it holds and dives: it has had enough.</summary>
    internal static void LetGo(GameWorld w, Enemy e, string? how = null)
    {
        if (e.Holding is not { } id) return;
        (e.Holding, e.Leaving) = (null, true);
        if (how is not null && w.GetSettler(id) is { Health: > 0 } s)
            w.Log(w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.EventId ?? e.DefId, $"{s.Name}: {how}. {w.Defs.Enemy(e.DefId).Name} пірнув і пішов", new EventPlace(s.Position, Settler: s.Id), major: true);
    }
}

/// <summary>What workshops make of the trophies of monsters (Д5): goods, gear for a soldier, or a relic that serves everybody. Numbers: military.json, "crafts".</summary>
public static class CraftRules
{
    public static CraftDef? Def(GameWorld w, string id) => w.Defs.Military.Crafts.FirstOrDefault(x => x.Id == id);

    /// <summary>What can be made of the trophies that hang there, and what is being made.</summary>
    public static IEnumerable<CraftDef> Offers(GameWorld w) =>
        w.Defs.Military.Crafts.Where(x => IsOrdered(w, x) || w.Heads.Any(h => h.Kind == x.From) && !(x.Relic is not null && w.Relics.Contains(x.Id)));

    public static bool IsOrdered(GameWorld w, CraftDef x) => w.CraftOrders.Any(o => o.Craft == x.Id);

    public static IEnumerable<RelicDef> Relics(GameWorld w) => w.Relics.Select(id => Def(w, id)?.Relic).OfType<RelicDef>();

    /// <summary>How many times farther a watchman with a torch sees.</summary>
    public static double WatchSight(GameWorld w) => Relics(w).Aggregate(1.0, (x, r) => x * r.Watch);

    public static bool HasShop(GameWorld w, CraftDef x) => w.Buildings.Any(b => b.DefId == x.Building && w.IsComplete(b.Id));

    /// <summary>Why it cannot be ordered now; None = it can.</summary>
    public static PlacementError Refuses(GameWorld w, CraftDef x) =>
        IsOrdered(w, x) || !Offers(w).Contains(x) || !HasShop(w, x) ? PlacementError.NotAvailable
            : x.Cost.All(kv => w.StockTotal(kv.Key) >= kv.Value) ? PlacementError.None : PlacementError.NotEnoughResources;

    /// <summary>The first order for this workshop that nobody works at yet.</summary>
    public static CraftDef? Next(GameWorld w, string building) =>
        w.CraftOrders.Select(o => Def(w, o.Craft)).OfType<CraftDef>()
            .FirstOrDefault(x => x.Building == building && !w.Settlers.Any(s => s.Plan.Any(p => p.Kind == StepKind.WorkTrophy && p.Resource == x.Id)));

    public static bool HasOrder(GameWorld w, string building) => w.CraftOrders.Any(o => Def(w, o.Craft)?.Building == building);

    /// <summary>There is room for the goods it gives (gear and relics need none).</summary>
    internal static bool HasRoom(GameWorld w, CraftDef x) => x.Goods.All(kv => w.Storages().Sum(b => w.RoomFor(b.Storage, kv.Key)) >= kv.Value);

    /// <summary>It is ready.</summary>
    internal static void Made(GameWorld w, CraftDef x, Vec2 at)
    {
        w.CraftOrders.RemoveAll(o => o.Craft == x.Id);
        foreach (var (res, n) in x.Goods)
        {
            w.AddToStorages(res, n, at);
            w.Stats.Produced(res, n);
        }
        if (x.Gear.Length > 0) w.WornGear.Add(new GearPiece { Item = x.Gear });
        if (x.Relic is not null) w.Relics.Add(x.Id);
    }

    /// <summary>Gear of this sort that waits in the chest goes to a hunter of monsters, or to the most seasoned soldier: only at home, and only to who has none like it.</summary>
    internal static void HandOver(GameWorld w)
    {
        if (w.WornGear.Count == 0) return;
        foreach (var x in w.Defs.Military.Crafts)
        {
            if (x.Gear.Length == 0 || w.WornGear.Where(g => g.Item == x.Gear).MaxBy(g => g.Condition) is not { } piece) continue;
            var armour = GearRules.Def(w, x.Gear) is { Armour: > 0 };
            var who = w.Settlers.Where(s => GearRules.IsAtHome(s) && s.Soldier is { } q && q.Unit != w.Defs.Military.LevyUnit
                    && (armour || w.Defs.Unit(q.Unit).Equipment.Keys.Any(item => GearRules.Def(w, item) is { Strike: > 0 } && LooksLike(w, item) == LooksLike(w, x.Gear)))
                    && !q.Gear.Any(g => GearRules.IsOrdered(w, g.Item) && GearRules.Def(w, g.Item) is { Armour: > 0 } == armour))
                .OrderByDescending(s => w.Defs.Unit(s.Soldier!.Unit).TakesHeads).ThenByDescending(s => MoraleRules.Experience(w, s)).ThenBy(s => s.Id.Value).FirstOrDefault();
            if (who is null) continue;
            w.WornGear.Remove(piece);
            who.Soldier!.Gear.Add(piece);
        }
    }

    private static string LooksLike(GameWorld w, string item) => GearRules.LooksLike(w, item).Id;
}
