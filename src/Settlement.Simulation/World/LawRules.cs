using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Law;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>Want, theft and the larder for the poor (stage С8). <see cref="Systems.LawSystem"/> counts the days; stealing itself is a plan of <see cref="Systems.SettlerSystem"/>.</summary>
public static class LawRules
{
    public static LawSettings Settings(GameWorld w) => w.Defs.Law;

    private static string Food(GameWorld w) => w.Defs.NeedSettings.FoodNeed;

    /// <summary>People may come to steal: not in the first days, nor while the game is being learnt.</summary>
    public static bool IsActive(GameWorld w) => Settings(w).FromDay > 0 && w.Day + 1 >= Settings(w).FromDay && TutorialRules.Current(w) is null;

    // ----- Want -----

    public static double WantOf(GameWorld w, Settler s) => w.Law.Want.GetValueOrDefault(s.Id.Value);

    private static IEnumerable<Settler> AtHome(GameWorld w, Settler s) => s.Home is { } home ? w.Settlers.Where(o => o.Home == home) : [s];

    /// <summary>Hunger of the children they live with.</summary>
    public static double ChildrensWant(GameWorld w, Settler s) => AtHome(w, s).Where(o => o.Id != s.Id && FamilyRules.IsChild(w, o)).Sum(o => WantOf(w, o));

    /// <summary>What drives them: their own hunger and that of the children at home.</summary>
    public static double Drive(GameWorld w, Settler s) => WantOf(w, s) + ChildrensWant(w, s);

    /// <summary>Days the common food lasts.</summary>
    public static double FoodDays(GameWorld w)
    {
        var use = w.Settlers.Sum(s => w.NeedFactor(s, Food(w))) * w.Defs.NeedPerDay(Food(w));
        return use <= 0 ? double.MaxValue : w.StockValueFor(Food(w)) / use;
    }

    /// <summary>Grown up, on their feet, with a house to hide food in, and free this night.</summary>
    private static bool Could(GameWorld w, Settler s) =>
        s is { IsSoldier: false, Disease: null, Wound: null, Embassy: null, Carrier: null, HasCargo: false, DueAt: null, Home: { } home } && w.IsComplete(home)
        && FamilyRules.CanWork(w, s) && !SleepRules.SleepsByDay(w, s);

    /// <summary>Those whom hunger has brought so far that they may steal, the most desperate first.</summary>
    public static List<Settler> Desperate(GameWorld w) =>
        !IsActive(w) || FoodDays(w) >= Settings(w).Theft.ScarceDays ? []
        : [.. w.Settlers.Where(s => Could(w, s) && Drive(w, s) >= Settings(w).Theft.Want).OrderByDescending(s => Drive(w, s)).ThenBy(s => s.Id.Value)];

    // ----- The theft -----

    public static bool IsThief(GameWorld w, Settler s) => w.Law.Thief == s.Id.Value;

    internal static TheftCase? Open(GameWorld w) => w.Law.Open is { } id ? w.Law.Cases.FirstOrDefault(x => x.Id == id) : null;

    /// <summary>How much they carry off: food for everybody at home for some days.</summary>
    internal static int Takes(GameWorld w, Settler s, ResourceDef food, int available)
    {
        var use = AtHome(w, s).Sum(o => w.NeedFactor(o, Food(w))) * w.Defs.NeedPerDay(Food(w));
        return Math.Clamp((int)Math.Ceiling(use * Settings(w).Theft.TakesDays / food.Needs[Food(w)]), 1, Math.Min(available, w.Defs.Population.CarryCapacity));
    }

    internal static void Take(GameWorld w, Settler s, string resource, int amount)
    {
        var theft = new TheftCase
        {
            Id = w.Law.NextCase++, Day = w.Day, Thief = s.Id.Value, ThiefName = ClanRules.KnownAs(w, s), Resource = resource, Amount = amount,
            Want = Drive(w, s), ForChildren = ChildrensWant(w, s) > WantOf(w, s), House = s.Home!.Value.Value,
        };
        w.Law.Cases.Add(theft);
        w.Law.Open = theft.Id;
    }

    /// <summary>The food is under the floor.</summary>
    internal static void Hide(GameWorld w, BuildingId house, string resource, int amount)
    {
        if (!w.Law.Hoards.TryGetValue(house.Value, out var hoard)) w.Law.Hoards[house.Value] = hoard = new(StringComparer.Ordinal);
        hoard[resource] = hoard.GetValueOrDefault(resource) + amount;
        if (Open(w) is { } theft) theft.Hidden = true;
        (w.Law.Thief, w.Law.Begun, w.Law.Open) = (null, false, null);
    }

    /// <summary>Nothing came of it. What nobody saw and is back in the stores never happened.</summary>
    internal static void GiveUp(GameWorld w)
    {
        if (Open(w) is { } theft)
        {
            theft.Stopped = true;
            if (theft.Witness is null) w.Law.Cases.Remove(theft);
        }
        (w.Law.Thief, w.Law.Begun, w.Law.Open) = (null, false, null);
    }

    /// <summary>The thief is known to the settlement.</summary>
    public static bool IsKnown(TheftCase x) => x.Told && (x.Witness is not null || x.Confessed);

    public static IEnumerable<TheftCase> KnownOf(GameWorld w, Settler s) => w.Law.Cases.Where(x => IsKnown(x) && x.Thief == s.Id.Value);

    // ----- The hoard -----

    public static IReadOnlyDictionary<string, int> HoardIn(GameWorld w, BuildingId house) =>
        w.Law.Hoards.TryGetValue(house.Value, out var hoard) ? hoard : EmptyHoard;

    private static readonly IReadOnlyDictionary<string, int> EmptyHoard = new Dictionary<string, int>();

    /// <summary>Those at home eat it when the stores give them nothing, or when there is nothing to fear any more.</summary>
    internal static bool EatsHoard(GameWorld w, Settler s, bool denied) =>
        s.Home is { } home && HoardIn(w, home).Count > 0 && (denied || w.StockValueFor(Food(w)) <= 0 || FoodDays(w) >= Settings(w).Theft.PlentyDays);

    internal static bool TakeFromHoard(GameWorld w, BuildingId house, string resource)
    {
        if (!w.Law.Hoards.TryGetValue(house.Value, out var hoard) || hoard.GetValueOrDefault(resource) <= 0) return false;
        if (--hoard[resource] == 0) hoard.Remove(resource);
        if (hoard.Count == 0) w.Law.Hoards.Remove(house.Value);
        return true;
    }

    // ----- The larder for the poor -----

    /// <summary>What is left in the stores is for those who cannot wait, and this one still can.</summary>
    public static bool LeavesToThePoor(GameWorld w, Settler s)
    {
        if (w.Law.Larder <= 0) return false;
        var weak = FamilyRules.IsChild(w, s) || s.Disease is not null || s.Wound is not null || s.DueAt is not null;
        return s.Needs[w.Defs.NeedIndex(Food(w))] > (weak ? Settings(w).Larder.WeakBelow : Settings(w).Larder.Below) && w.StockValueFor(Food(w)) <= w.Law.Larder;
    }
}
