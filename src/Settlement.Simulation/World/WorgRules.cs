using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.Worgs;

namespace Settlement.Simulation.World;

/// <summary>Great wolves of an orc settlement (stage "New troops", Д7): room, food, which of them carry riders and keep watch. Numbers: worgs.json.</summary>
public static class WorgRules
{
    public const string Event = "worg";

    public static WorgSettings Settings(GameWorld w) => w.Defs.Worgs;

    /// <summary>Whether these people keep great wolves at all.</summary>
    public static bool Keeps(GameWorld w) => Settings(w).Race.Length > 0 && w.PlayerRace == Settings(w).Race;

    public static EnemyDef Def(GameWorld w) => w.Defs.Enemy(Settings(w).Enemy);

    public static IEnumerable<Worg> All(GameWorld w) => w.Worgs.All.Values;

    public static bool IsGrown(GameWorld w, Worg x) => w.Day - x.Born >= Settings(w).GrownDays;

    /// <summary>Its size against a grown one's.</summary>
    public static double Size(GameWorld w, Worg x) => 0.45 + 0.55 * Math.Clamp((w.Day - x.Born) / Settings(w).GrownDays, 0, 1);

    /// <summary>Grown, tamed, fed well enough to obey and not badly hurt.</summary>
    public static bool Obeys(GameWorld w, Worg x) => x is { Tame: >= 1, Leaving: false, Out: false, Health: > 0.3, Mourned: null } && !SleepsOff(w, x) && x.Hungry < Settings(w).Kills && IsGrown(w, x);

    /// <summary>Hunted today: it sleeps this night and hears nobody.</summary>
    public static bool SleepsOff(GameWorld w, Worg x) => x.HuntedDay >= 0 && w.Night;

    /// <summary>One that may be given a rider.</summary>
    public static Worg? Free(GameWorld w) => All(w).Where(x => x is { Rider: null, Hunter: null } && Obeys(w, x)).OrderByDescending(x => x.Health).ThenBy(x => x.Id).FirstOrDefault();

    /// <summary>Whether this person may ride.</summary>
    public static bool Rides(GameWorld w, Settler s) => s.RaceId == Settings(w).Race;

    public static Worg? Of(GameWorld w, Settler s) => w.Worgs.All.Count == 0 ? null : All(w).FirstOrDefault(x => x.Rider == s.Id.Value);

    /// <summary>In the saddle now.</summary>
    public static bool IsMounted(Settler s) => s.Soldier is { Mounted: true };

    // ----- Kennels -----

    public static IEnumerable<Building> Kennels(GameWorld w) => w.Buildings.Where(b => w.Defs.Building(b.DefId).Kennel > 0 && w.IsComplete(b.Id));

    public static IEnumerable<Worg> In(GameWorld w, BuildingId kennel) => All(w).Where(x => x.Kennel == kennel);

    public static int Room(GameWorld w) => Keeps(w) ? Kennels(w).Sum(b => Room(w, b)) : 0;

    public static int Room(GameWorld w, Building kennel) => Math.Max(0, w.Defs.Building(kennel.DefId).Kennel - In(w, kennel.Id).Count());

    /// <summary>The nearest kennel with a place for one more.</summary>
    internal static Building? PlaceFor(GameWorld w, Vec2 near) =>
        Kennels(w).Where(b => Room(w, b) > 0).OrderBy(b => b.Position.DistanceTo(near)).ThenBy(b => b.Id.Value).FirstOrDefault();

    /// <summary>Somebody works there: the cubs grow tame.</summary>
    public static bool HasKeeper(GameWorld w, BuildingId kennel) => w.GetState(kennel) is { Workers.Count: > 0 };

    // ----- Meat -----

    public static double EatsPerDay(GameWorld w) => All(w).Where(x => x is { Out: false, Leaving: false }).Sum(x => IsGrown(w, x) ? Settings(w).Eats : Settings(w).CubEats);

    public static int Stock(GameWorld w) => Settings(w).Food.Sum(w.StockTotal);

    /// <summary>Whether this is of the last meat, set aside for the wolves; those who starve eat it all the same.</summary>
    internal static bool IsKept(GameWorld w, string resource, bool starving) =>
        w.Worgs.All.Count > 0 && !starving && Settings(w).Food.Contains(resource) && Stock(w) <= Kept(w);

    public static int Kept(GameWorld w) => (int)Math.Ceiling(EatsPerDay(w) * Settings(w).Kept);

    /// <summary>For how many days there is meat for all of them; null = nobody eats.</summary>
    public static double? DaysOfFood(GameWorld w) => EatsPerDay(w) is > 0 and var eats ? Stock(w) / eats : null;

    // ----- Watch -----

    /// <summary>One without a rider that is near enough to hear somebody at this place.</summary>
    public static Worg? Guard(GameWorld w, Vec2 at)
    {
        if (w.Worgs.All.Count == 0) return null;
        var hears = w.Night ? Settings(w).Hears : Settings(w).HearsDay;
        return All(w).Where(x => !x.Mounted && Obeys(w, x) && x.Position.DistanceTo(at) <= hears).OrderBy(x => x.Position.DistanceTo(at)).ThenBy(x => x.Id).FirstOrDefault();
    }

    // ----- Hunting -----

    /// <summary>Whether wolves can go along from this lodge at all.</summary>
    public static bool MayHunt(GameWorld w, BuildingDef lodge) => Keeps(w) && Settings(w).Hunt.Yield > 1 && lodge.Harvest is { Hunting: true };

    public static Worg? With(GameWorld w, Settler hunter) => w.Worgs.All.Count == 0 ? null : All(w).FirstOrDefault(x => x.Hunter == hunter.Id.Value);

    /// <summary>The hunter still has something to hunt, or to carry home.</summary>
    internal static bool IsHunting(GameWorld w, Settler s) =>
        s is { Health: > 0, Soldier: null } && s.Workplace is { } job && w.GetState(job) is { WolfHunt: true } && w.GetBuilding(job) is { } b && w.Defs.Building(b.DefId).Harvest is { } game
        && (s.Plan.Skip(s.StepIndex).Any(p => p.Kind == StepKind.Hunt) || s.CargoResource == game.Resource);

    // ----- Mourning, singing -----

    /// <summary>Where the one it mourns lies: the grave, or the body; null = nowhere to be found.</summary>
    public static Vec2? Resting(GameWorld w, int settler)
    {
        if (w.Bodies.FirstOrDefault(b => b.Id.Value == settler) is { } body) return body.Position;
        foreach (var yard in w.Buildings)
            if (w.GetState(yard.Id)?.Graves is { Count: > 0 } graves && graves.FindIndex(g => g.Id == settler) is >= 0 and var i)
                return BurialRules.GraveSpot(w.Defs.Building(yard.DefId), yard.Footprint, i);
        return null;
    }

    /// <summary>By night, when none of them is hungry and one at least is at home, they sing.</summary>
    public static bool Sings(GameWorld w) =>
        w.Worgs.All.Count > 0 && w.Night && All(w).All(x => x.Hungry == 0) && All(w).Any(x => x is { Out: false, Leaving: false } && IsGrown(w, x));

    /// <summary>Merchants of this faction do not dare to come in before the morning.</summary>
    internal static bool KeepsOut(GameWorld w, string? faction) => faction is not null && Sings(w) && w.Diplomacy.Get(faction) is { } f && !DiplomacyRules.IsKindred(w, f);

    // ----- Changes -----

    internal static Worg Add(GameWorld w, Sex sex, double born, double tame, Vec2 at, BuildingId? kennel)
    {
        var id = w.Worgs.NextId++;
        var names = sex == Sex.Male ? Settings(w).MaleNames : Settings(w).FemaleNames;
        var free = names.Where(n => All(w).All(x => x.Name != n)).ToList();
        if (free.Count == 0) free = names;
        var x = new Worg
        {
            Id = id, Sex = sex, Born = born, Tame = tame, Position = at, PreviousPosition = at, Kennel = kennel,
            Name = free[(int)(BirthRoll.Unit(w.Seed, id, 0x30_46_0007UL) * free.Count)],
        };
        w.Worgs.All[id] = x;
        return x;
    }

    /// <summary>Its rider is on his own feet again and has no wolf.</summary>
    internal static void Unseat(GameWorld w, Worg x)
    {
        if (x.Rider is { } id && w.GetSettler(new SettlerId(id)) is { Soldier: { } q }) q.Mounted = false;
        (x.Rider, x.Mounted, x.Bond) = (null, false, 0);
    }

    internal static void Remove(GameWorld w, Worg x)
    {
        Unseat(w, x);
        w.Worgs.All.Remove(x.Id);
    }

    /// <summary>A cub of the horde is brought to the kennel; false = there is no room for it.</summary>
    internal static Worg? Bring(GameWorld w, Sex sex)
    {
        if (PlaceFor(w, w.Map.StartPosition) is not { } kennel) return null;
        return Add(w, sex, w.Day - Settings(w).GrownDays / 3, 0, w.AccessPoint(kennel.Id) ?? kennel.Position, kennel.Id);
    }

    /// <summary>The sex the pack lacks: they are to breed.</summary>
    internal static Sex Wanted(GameWorld w) => All(w).Count(x => x.Sex == Sex.Male) <= All(w).Count(x => x.Sex == Sex.Female) ? Sex.Male : Sex.Female;
}
