using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;

namespace Settlement.Simulation.World;

/// <summary>
/// Where sickness comes from (stage С6): every disease has causes the player sees and can remove.
/// Hunger, want of sleep, age and wounds cause none by themselves, they make people easier to fell.
/// Pure functions of the state, but for the few that make somebody sick.
/// </summary>
public static class SicknessRules
{
    public static SicknessSettings Settings(GameWorld w) => w.Defs.Threats.Sickness;

    /// <summary>Nobody falls sick by itself in a peaceful game and in the first days.</summary>
    public static bool IsOn(GameWorld w) => w.ThreatsEnabled && w.Day >= Settings(w).FromDay;

    public static bool IsImmune(GameWorld w, Settler s, string disease) => s.Immune.TryGetValue(disease, out var until) && until > w.Day;

    /// <summary>May catch this disease now.</summary>
    public static bool MayCatch(GameWorld w, Settler s, string disease) => s is { Nursed: false, Disease: null, Embassy: null } && !IsImmune(w, s, disease);

    /// <summary>Under a roof: asleep, at rest, at a workshop, in a tower.</summary>
    public static bool IsIndoors(GameWorld w, Settler s)
    {
        if (s.Nursed || s.Hiding || s.Soldier?.GarrisonedIn is not null) return true;
        if (s is not { StepStarted: true, CurrentStep: { Building: { } at } step } || step.Kind is StepKind.MoveTo or StepKind.Build || !w.IsComplete(at)) return false;
        return w.GetBuilding(at) is { } b && w.Defs.Building(b.DefId) is { Walkable: false, WaterSource: false, Herding: null };
    }

    /// <summary>How strongly a cause works on somebody now, 0..1 (rain may be stronger).</summary>
    public static double Strength(GameWorld w, Settler s, SicknessCause cause, double now)
    {
        var rules = Settings(w);
        switch (cause)
        {
            case SicknessCause.Cold:
                return Below(Need(w, s, rules.WarmthNeed), rules.ColdBelow);
            case SicknessCause.Wet:
                if (w.WeatherChill is not (> 0 and var chill) || IsIndoors(w, s)) return 0;
                return chill * (1 - rules.ClothesShelter * Need(w, s, rules.ClothesNeed));
            case SicknessCause.Rough:
                return s.Home is null && !s.IsSoldier ? 1 : 0;
            case SicknessCause.Water:
                return s.DrankAt is { } well && now - s.DrankWhen < rules.WaterDays ? WaterRules.Danger(w, well) : 0;
            case SicknessCause.Bodies:
                return w.Bodies.Any(b => !b.Carried && !b.Walked && now - b.DiedAt >= rules.BodyDays && b.Position.DistanceTo(s.Position) <= rules.BodyRadius) ? 1 : 0;
            case SicknessCause.Strangers:
                return w.Caravans.Any(c => c.Position.DistanceTo(s.Position) <= rules.StrangerRadius && IsSick(w, c)) ? 1 : 0;
            default:
                return 0; // caught from a neighbour, or sent by the creative tools
        }
    }

    /// <summary>Somebody of this caravan has brought a sickness along: one in so many, the same at every look.</summary>
    public static bool IsSick(GameWorld w, Caravan caravan) =>
        IsOn(w) && BirthRoll.Unit(w.Seed, caravan.Id, 0x6_51C_0001UL) < Settings(w).SickCaravans * w.Difficulty.Sickness;

    /// <summary>How much more easily than a well-fed, rested grown-up of a common race somebody falls sick.</summary>
    public static double Frailty(GameWorld w, Settler s, string disease) =>
        (1 + Weakness(w, s)) * (s.CleanUntil > w.Day ? Settings(w).Washed : 1) * w.Defs.Race(s.RaceId).Sickness.GetValueOrDefault(disease, 1);

    /// <summary>How much harder than such a grown-up somebody bears a sickness.</summary>
    public static double Burden(GameWorld w, Settler s) => 1 + Weakness(w, s) * Settings(w).WeakHarm;

    /// <summary>Hunger, want of sleep, a wound, being small or old; 0 = strong.</summary>
    private static double Weakness(GameWorld w, Settler s)
    {
        var rules = Settings(w);
        return rules.Hungry * Below(Need(w, s, w.Defs.NeedSettings.FoodNeed), rules.WeakBelow)
            + rules.Tired * Below(s.Rest, rules.WeakBelow)
            + (s.Wound is not null ? rules.Wounded : 0)
            + (FamilyRules.IsChild(w, s) || AgeRules.IsOld(w, s) ? rules.Tender : 0);
    }

    /// <summary>What makes somebody weaker before a sickness now, in words.</summary>
    public static IEnumerable<string> Weaknesses(GameWorld w, Settler s)
    {
        var rules = Settings(w);
        if (Need(w, s, w.Defs.NeedSettings.FoodNeed) < rules.WeakBelow) yield return "голод";
        if (s.Rest < rules.WeakBelow) yield return "недосипання";
        if (s.Wound is not null) yield return "рана";
        if (FamilyRules.IsChild(w, s)) yield return "малий вік";
        else if (AgeRules.IsOld(w, s)) yield return "старість";
    }

    /// <summary>Chance a day that this disease comes of this cause.</summary>
    public static double ChancePerDay(GameWorld w, Settler s, DiseaseDef disease, SicknessCause cause, double now) =>
        disease.From.GetValueOrDefault(cause) is > 0 and var chance && Strength(w, s, cause, now) is > 0 and var strength
            ? chance * strength * Frailty(w, s, disease.Id) * w.Difficulty.Sickness : 0;

    private static double Need(GameWorld w, Settler s, string id) => w.Defs.TryGetNeedIndex(id, out var i) ? s.Needs[i] : 1;
    private static double Below(double value, double line) => line <= 0 ? 0 : Math.Clamp((line - value) / line, 0, 1);

    /// <param name="by">Settler id of the one it was caught from; building id of the well.</param>
    internal static SettlerFellSick FallSick(GameWorld w, Settler s, DiseaseDef disease, SicknessCause cause, int? by = null)
    {
        (s.Disease, s.DiseaseLeft, s.SickFrom, s.SickBy) = (disease.Id, disease.DurationDays, cause, by);
        if (w.Outbreak is { } outbreak) outbreak.Sick++;
        return new SettlerFellSick(s.Id, disease.Id, cause);
    }

    /// <summary>A newcomer may bring a sickness from the road. Null = it is well.</summary>
    internal static SettlerFellSick? MaybeBrings(GameWorld w, Settler s)
    {
        if (!IsOn(w) || BirthRoll.Unit(w.Seed, s.Id.Value, 0x6_51C_0002UL) >= Settings(w).SickNewcomers * w.Difficulty.Sickness) return null;
        return w.Defs.Threats.Diseases.FirstOrDefault(d => d.From.ContainsKey(SicknessCause.Strangers)) is { } disease && MayCatch(w, s, disease.Id)
            ? FallSick(w, s, disease, SicknessCause.Strangers) : null;
    }

    /// <summary>Where the sickness of somebody came from, in words; null for those of older games.</summary>
    public static string? Origin(GameWorld w, Settler s) => s.SickFrom switch
    {
        SicknessCause.Cold => "мерзне: у хаті нічим топити або немає хати",
        SicknessCause.Wet => "негода застала надворі",
        SicknessCause.Rough => "живе просто неба, без хати",
        SicknessCause.Water => "брудна вода з колодязя",
        SicknessCause.Bodies => "поруч лежало непоховане тіло",
        SicknessCause.Strangers => "принесли чужинці з дороги",
        SicknessCause.Neighbour => s.SickBy is { } id && w.GetSettler(new SettlerId(id)) is { } from ? $"зараза від сусіда ({from.Name})" : "зараза від сусіда",
        SicknessCause.Sent => "наслано творчим інструментом",
        _ => null,
    };
}
