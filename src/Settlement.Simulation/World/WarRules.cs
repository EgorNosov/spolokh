using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>What is left after a battle (stage С7, К4): wages, spoils, weariness of war, the names of the fallen. Numbers: military.json, "pay", "spoils", "weariness".</summary>
public static class WarRules
{
    // ----- Wages -----

    public static int PayOf(GameWorld w, Settler s) => s.Soldier is { } q ? w.Defs.Unit(q.Unit).Pay : 0;

    /// <summary>Everybody who serves for coins, those on campaigns too.</summary>
    public static IEnumerable<Settler> Paid(GameWorld w) => w.Settlers.Concat(w.Away).Where(s => PayOf(w, s) > 0);

    /// <summary>Coins the next payday takes, without the debts.</summary>
    public static int Wages(GameWorld w) => Paid(w).Sum(s => PayOf(w, s));

    /// <summary>Coins owed for the past.</summary>
    public static int Debt(GameWorld w) => Paid(w).Sum(s => PayOf(w, s) * s.Soldier!.Unpaid);

    public static bool IsPayday(GameWorld w) => w.Day > 0 && w.Defs.DayOfSeason(w.Day) == 1 && w.PaidOn != w.Day;

    /// <summary>Days until the next payday.</summary>
    public static int DaysToPay(GameWorld w)
    {
        for (var d = 1; d <= w.Defs.Calendar.DaysPerYear; d++)
            if (w.Defs.DayOfSeason(w.Day + d) == 1) return d;
        return w.Defs.Calendar.DaysPerYear;
    }

    /// <summary>What the debt takes off the most spirit a soldier can have.</summary>
    public static double Grudge(GameWorld w, Settler s) => Math.Min(w.Defs.Military.Pay.UnpaidMost, (s.Soldier?.Unpaid ?? 0) * w.Defs.Military.Pay.Unpaid);

    // ----- Spoils -----

    public static bool HasSpoils(GameWorld w, Settler s) => s.SpoilsUntil > w.Day;

    /// <summary>Coins of so many that go to those who took them.</summary>
    public static int Share(GameWorld w, int coins) => w.SharesSpoils ? (int)Math.Ceiling(coins * w.Defs.Military.Spoils.Share) : 0;

    // ----- Weariness -----

    /// <summary>How much of the greatest weariness is felt, 0..1.</summary>
    public static double Felt(GameWorld w) => w.Defs.Military.Weariness is var r ? Math.Clamp((w.Weariness - r.From) / (1 - r.From), 0, 1) : 0;
    public static double MoodLoss(GameWorld w) => Felt(w) * w.Defs.Military.Weariness.Mood;
    public static double SpiritLoss(GameWorld w) => Felt(w) * w.Defs.Military.Weariness.Spirit;

    internal static void Weary(GameWorld w, double by) => w.Weariness = Math.Clamp(w.Weariness + by, 0, 1);
    internal static void Lost(GameWorld w, double each, int people = 1) => Weary(w, each * people / Math.Max(1, w.SettlerCount + w.AwayCount));

    /// <summary>The settlement holds a stone with the names.</summary>
    public static bool HasStone(GameWorld w) => w.Buildings.Any(b => w.Defs.Building(b.DefId).Memorial && w.IsComplete(b.Id));

    // ----- The fallen -----

    /// <summary>Killed by people who came with weapons; a soldier's death by any enemy counts too.</summary>
    public static bool IsWarDeath(GameWorld w, Settler s, string cause) =>
        w.Defs.Threats.Enemies.FirstOrDefault(e => e.Id == cause) is { } foe && (foe.Fear > 0 || s.IsSoldier);

    internal static void Fell(GameWorld w, Settler s, string cause, string? town)
    {
        if (!IsWarDeath(w, s, cause)) return;
        w.Fallen.Add(new Fallen(s.Id.Value, ClanRules.KnownAs(w, s), w.Day, cause, town));
        Lost(w, w.Defs.Military.Weariness.Fallen);
    }
}

/// <summary>Those who came through many battles (stage С7, К4): military.json, "veterans".</summary>
public static class VeteranRules
{
    public static VeteranSettings Settings(GameWorld w) => w.Defs.Military.Veterans;
    public static bool IsVeteran(GameWorld w, Settler s) => Settings(w).Battles is > 0 and var need && s.Battles >= need;

    /// <summary>A veteran, in service or not, is here to teach.</summary>
    public static bool HasTeacher(GameWorld w, Settler recruit) => w.Settlers.Any(s => s.Id != recruit.Id && IsVeteran(w, s) && !AgeRules.IsFading(s));

    public static double Strike(GameWorld w, Settler s) => s.IsSoldier && IsVeteran(w, s) ? Settings(w).Strike : 1;

    /// <summary>Somebody came through one more battle.</summary>
    internal static void Fought(GameWorld w, Settler s)
    {
        s.Battles++;
        if (s.Battles == Settings(w).Battles) w.Log("veteran", $"{ClanRules.KnownAs(w, s)}: ветеран, за плечима боїв: {s.Battles}. Тепер є кому вчити новобранців", new Threats.EventPlace(s.Position), major: true);
    }

    /// <summary>A raid is over: whoever fought in it and lives has one more battle behind them.</summary>
    internal static void Over(GameWorld w, Raid raid)
    {
        foreach (var id in raid.Fighters)
            if (w.GetSettler(new SettlerId(id)) is { IsSoldier: true, Health: > 0 } s) Fought(w, s);
    }
}

/// <summary>Weapons with a name (stage С7, К4): military.json, "named".</summary>
public static class NamedArms
{
    public static NamedSettings Settings(GameWorld w) => w.Defs.Military.Named;

    /// <summary>The named weapon somebody bears or keeps at home.</summary>
    public static GearPiece? Of(Settler s) => s.Soldier?.Gear.Find(g => g.Name is not null) ?? s.Arms;

    private static IEnumerable<GearPiece> All(GameWorld w) =>
        w.Settlers.Concat(w.Away).Select(Of).OfType<GearPiece>().Concat(w.WornGear.Where(g => g.Name is not null)).Concat(w.FieldGear.Select(f => f.Piece).Where(g => g.Name is not null));

    /// <summary>A great deed gives the weapon it was done with a name.</summary>
    internal static void Earned(GameWorld w, Settler s, string deed)
    {
        var rules = Settings(w);
        if (!rules.Deeds.Contains(deed) || Of(s) is not null || s.Soldier?.Gear.Find(g => rules.Names.ContainsKey(g.Item)) is not { } piece) return;
        var taken = All(w).Select(g => g.Name).ToHashSet();
        var names = rules.Names[piece.Item].Where(n => !taken.Contains(n)).ToList();
        if (names.Count == 0) return;
        piece.Name = names[(int)(CaptiveRules.Roll(w, s.Id.Value, 0xA2A5 + (ulong)w.Day) * names.Count)];
        piece.Deed = w.Defs.Deed(deed)!.For;
        w.Log("named_arms", $"{w.Defs.Resource(piece.Item).Name} «{piece.Name}»: так тепер звуть зброю, якою б'ється {ClanRules.KnownAs(w, s)}, {piece.Deed}", new Threats.EventPlace(s.Position), major: true);
    }

    /// <summary>The eldest child, a boy or a girl, who has none yet.</summary>
    public static Settler? Heir(GameWorld w, Settler s) =>
        FamilyRules.ChildrenOf(w, s).Where(x => x.Id != s.Id && x.Health > 0 && Of(x) is null).OrderBy(x => x.Born).ThenBy(x => x.Id.Value).FirstOrDefault();

    /// <summary>The owner is dead: the weapon goes to the heir; without one it is left like any other.</summary>
    internal static void PassOn(GameWorld w, Settler s)
    {
        if (Of(s) is not { } piece) return;
        if (Heir(w, s) is { } heir)
        {
            s.Soldier?.Gear.Remove(piece);
            s.Arms = null;
            piece.From = s.Name;
            heir.Arms = piece;
            w.Log("named_arms", $"«{piece.Name}» переходить у спадок: {heir.Name}, {(heir.Sex == Sex.Male ? "син" : "донька")}", new Threats.EventPlace(heir.Position), major: true);
        }
        else if (s.Arms is not null) { w.WornGear.Add(piece); s.Arms = null; }
    }
}
