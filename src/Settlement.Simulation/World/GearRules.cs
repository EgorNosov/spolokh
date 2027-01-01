using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// Weapons and armour (stage С7, К2): they wear out in fights, worn ones strike and protect worse, workshops mend them,
/// and part of what the fallen carried is found on the field. Goods in the stores are always as new; worn pieces wait in
/// a chest of their own (<see cref="GameWorld.WornGear"/>). All numbers: military.json, "gear".
/// </summary>
public static class GearRules
{
    public static GearSettings Settings(GameWorld w) => w.Defs.Military.Gear;
    public static GearDef? Def(GameWorld w, string item) => Settings(w).Items.GetValueOrDefault(item);

    // ----- What it is worth -----

    /// <summary>The share of a unit's blow or armour left: whole down to a slight wear, then down to the least for a useless piece.</summary>
    private static double Left(GameWorld w, double least, double condition) =>
        least + (1 - least) * Math.Clamp(condition / Settings(w).GoodFrom, 0, 1);

    public static double Attack(GameWorld w, Settler s) =>
        s.Soldier is { } q ? q.Gear.Aggregate(1.0, (x, g) => Def(w, g.Item) is { } d ? x * Left(w, d.Attack, g.Condition) * (1 + (d.Power - 1) * Left(w, 0, g.Condition)) * (g.Name is null ? 1 : NamedArms.Settings(w).Strike) : x) : 1;

    public static double Defense(GameWorld w, Settler s) =>
        s.Soldier is { } q ? q.Gear.Aggregate(1.0, (x, g) => Def(w, g.Item) is { Armour: <= 0 } d ? x * Left(w, d.Defense, g.Condition) : x) : 1;

    /// <summary>Points of armour beside the unit's own: what a leader wears (Д1).</summary>
    public static double Armour(GameWorld w, Settler s) =>
        s.Soldier is { } q ? q.Gear.Sum(g => Def(w, g.Item) is { Armour: > 0 } d ? d.Armour * Left(w, d.Defense, g.Condition) : 0) : 0;

    public static string NameOf(GameWorld w, string item) => Def(w, item)?.Name ?? w.Defs.Resource(item).Name;

    /// <summary>The resource whose picture shows it.</summary>
    public static ResourceDef LooksLike(GameWorld w, string item) => w.Defs.Resource(Def(w, item)?.Like ?? item);

    /// <summary>Made to order: it has no place in the stores.</summary>
    public static bool IsOrdered(GameWorld w, string item) => Def(w, item)?.Name is not null;

    /// <summary>How good the gear of a squad is on the whole; null when nobody in it has any that wears out.</summary>
    public static double? Condition(GameWorld w, Squad squad)
    {
        var all = squad.Members.Select(w.GetSettler).OfType<Settler>().SelectMany(s => s.Soldier!.Gear).ToList();
        return all.Count == 0 ? null : all.Average(g => g.Condition);
    }

    /// <summary>The same of anybody, on a campaign too.</summary>
    public static double? Condition(IEnumerable<Settler> people)
    {
        var all = people.Where(s => s.Soldier is not null).SelectMany(s => s.Soldier!.Gear).ToList();
        return all.Count == 0 ? null : all.Average(g => g.Condition);
    }

    public static bool IsWorn(GameWorld w, GearPiece g) => g.Condition < Settings(w).GoodFrom;

    // ----- Wear -----

    internal static void Struck(GameWorld w, Settler s) => Wear(w, s, d => d.Struck);
    internal static void Strikes(GameWorld w, Settler s) => Wear(w, s, d => d.Strike);

    /// <summary>A storm of a town is reckoned, not played: it wears the gear like so many blows given and taken (С7, К5).</summary>
    internal static void Stormed(GameWorld w, Settler s, double blows) => Wear(w, s, d => (d.Strike + d.Struck) * blows);

    private static void Wear(GameWorld w, Settler s, Func<GearDef, double> by)
    {
        if (s.Soldier is not { } q) return;
        foreach (var g in q.Gear)
            if (Def(w, g.Item) is { } d) g.Condition = Math.Max(0, g.Condition - by(d) * (g.Name is null ? 1 : NamedArms.Settings(w).Wear));
    }

    // ----- Taking and giving back -----

    /// <summary>What there is to arm somebody with: the stores, and worn pieces still fit to fight with.</summary>
    public static int Available(GameWorld w, string item) =>
        w.Storages().Sum(x => x.Storage.Available(item)) + w.WornGear.Count(g => g.Item == item && g.Condition >= Settings(w).FitFrom);

    public static bool CanEquip(GameWorld w, UnitDef unit) => unit.Equipment.All(kv => Available(w, kv.Key) >= kv.Value);

    /// <summary>The same for one who may have a weapon of their own at home.</summary>
    public static bool CanEquip(GameWorld w, UnitDef unit, Settler s) => unit.Equipment.All(kv => Available(w, kv.Key) + (s.Arms?.Item == kv.Key ? 1 : 0) >= kv.Value);

    /// <summary>Takes the equipment of a unit: one's own weapon, then new things, then the best of the worn.</summary>
    internal static List<GearPiece> Take(GameWorld w, UnitDef unit, Vec2 near, Settler? recruit = null)
    {
        var gear = new List<GearPiece>();
        foreach (var (item, needed) in unit.Equipment.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var n = needed;
            if (recruit?.Arms is { } own && own.Item == item && n > 0)
            {
                gear.Add(own);
                recruit.Arms = null;
                n--;
            }
            var fresh = w.TakeFromStorages(item, n, near);
            if (Def(w, item) is null) continue;
            for (var i = 0; i < n; i++)
            {
                var piece = i < fresh ? new GearPiece { Item = item } : w.WornGear.Where(g => g.Item == item).MaxBy(g => g.Condition);
                if (piece is null) continue;
                w.WornGear.Remove(piece);
                gear.Add(piece);
            }
        }
        return gear;
    }

    /// <summary>All of it as new (soldiers of older saves).</summary>
    internal static List<GearPiece> New(GameWorld w, string unit) =>
        [.. w.Defs.Unit(unit).Equipment.OrderBy(kv => kv.Key, StringComparer.Ordinal).Where(kv => Def(w, kv.Key) is not null)
            .SelectMany(kv => Enumerable.Range(0, kv.Value).Select(_ => new GearPiece { Item = kv.Key }))];

    /// <summary>A piece comes home: as good as new to the stores, worn to the chest.</summary>
    internal static void PutAway(GameWorld w, GearPiece piece, Vec2 near)
    {
        if (piece.Name is not null || IsOrdered(w, piece.Item) || piece.Condition < Settings(w).AsNewFrom || w.AddToStorages(piece.Item, 1, near) > 0) w.WornGear.Add(piece);
    }

    // ----- The field -----

    internal static void Drop(GameWorld w, GearPiece piece, Vec2 at, double now) =>
        w.FieldGear.Add(new FieldGear { Id = w.NextFieldGearId++, Piece = piece, Position = at, Since = now });

    /// <summary>A fallen soldier's things lie by them, the worse for it.</summary>
    internal static void DropAll(GameWorld w, Settler s, double now)
    {
        if (s.Soldier is not { } q) return;
        foreach (var g in q.Gear)
            if (g.Condition * Settings(w).Fallen is var left && (left >= Settings(w).ScrapBelow || g.Name is not null)) Drop(w, g with { Condition = left }, s.Position, now);
        q.Gear.Clear();
    }

    /// <summary>What a slain enemy leaves: by its kind, more surely if it led the band.</summary>
    internal static void DropOf(GameWorld w, Enemy e, bool chief, double now)
    {
        var drops = w.Defs.Enemy(e.DefId).Drops;
        if (drops.Count == 0) return;
        var rng = new DeterministicRng(w.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)(e.Id + 1)) ^ 0x6EA2UL);
        foreach (var (item, chance) in drops.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            var (roll, wear) = (rng.NextDouble(), rng.NextDouble());
            if (roll < chance * (chief ? Settings(w).ChiefDrops : 1))
                Drop(w, new GearPiece { Item = item, Condition = Settings(w).TrophyFrom + (Settings(w).TrophyTo - Settings(w).TrophyFrom) * wear }, e.Position, now);
        }
    }

    /// <summary>Nobody goes out to the field while an enemy is about.</summary>
    public static bool FieldIsQuiet(GameWorld w) => !w.Enemies.Any(e => AlarmRules.Frightens(w, e));

    // ----- Mending -----

    /// <summary>At home, not at a post: only then can the smith have the things.</summary>
    public static bool IsAtHome(Settler s) => s.Soldier is { OnDuty: false, Broken: false } && s.Embassy is null;

    /// <summary>Pieces of a kind a workshop can mend now, the worst first; those of soldiers before those of the chest.</summary>
    public static List<GearPiece> ToMend(GameWorld w, string item) =>
        [.. w.Settlers.Where(IsAtHome).SelectMany(s => s.Soldier!.Gear).Where(g => g.Item == item && g.Condition < Settings(w).MendBelow).OrderBy(g => g.Condition),
            .. w.WornGear.Where(g => g.Item == item && g.Condition < Settings(w).AsNewFrom).OrderByDescending(g => g.Condition)];

    /// <summary>What a workshop makes, to order too.</summary>
    public static IEnumerable<string> MadeIn(GameWorld w, string building)
    {
        var made = w.Defs.RecipesFor(building).SelectMany(r => r.Outputs.Keys);
        return made.Concat(w.Defs.Military.Ordered.Where(p => p.Building == building).Select(p => p.Gear)).Concat(w.Defs.Military.Crafts.Where(x => x.Building == building && x.Gear.Length > 0).Select(x => x.Gear));
    }

    /// <summary>Something waits for a workshop, or is on its anvil: it needs its people.</summary>
    public static bool HasToMend(GameWorld w, string building) =>
        MadeIn(w, building).Any(item => Def(w, item) is not null && ToMend(w, item).Count > 0);

    /// <summary>What a workshop mends now, if anything: the first of its goods with something waiting that nobody there is busy with.</summary>
    public static string? MendsNow(GameWorld w, string building) =>
        MadeIn(w, building).FirstOrDefault(item => Def(w, item) is not null
            && ToMend(w, item).Count > w.Settlers.Count(s => s.CurrentStep is { Kind: StepKind.Mend } step && step.Resource == item) * Def(w, item)!.Pieces);

    /// <summary>Mends as many as one lot of material serves; returns how many.</summary>
    internal static int Mend(GameWorld w, string item, Vec2 near)
    {
        var lot = ToMend(w, item).Take(Def(w, item)!.Pieces).ToList();
        foreach (var g in lot)
        {
            g.Condition = 1;
            var i = w.WornGear.FindIndex(x => ReferenceEquals(x, g));
            if (i < 0) continue;
            w.WornGear.RemoveAt(i);
            PutAway(w, g, near);
        }
        return lot.Count;
    }
}
