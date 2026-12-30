using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>Herbs and healing (stage С6, Б3): care that speeds a sickness up instead of ending it, who gives it and how many herbs that takes.</summary>
public static class HealingRules
{
    public static bool IsHut(GameWorld w, BuildingId id) => w.GetBuilding(id) is { } b && w.Defs.Building(b.DefId).Healing is not null;

    public static IEnumerable<Building> Huts(GameWorld w) => w.Buildings.Where(b => w.Defs.Building(b.DefId).Healing is not null && w.IsComplete(b.Id));

    /// <summary>What any healer goes by; null = the game has none.</summary>
    public static HealingDef? Settings(GameWorld w) => w.Defs.Buildings.Select(b => b.Healing).FirstOrDefault(h => h is not null);

    /// <summary>Well enough to look after others.</summary>
    public static bool IsFit(Settler s) => s is { Disease: null, Wound: null, Nursed: false, Embassy: null, Carrier: null } && !AgeRules.IsFading(s);

    /// <summary>The healer of a hut who can stand on their feet.</summary>
    public static Settler? HealerAt(GameWorld w, BuildingId hut) =>
        w.GetState(hut) is { } state ? state.Workers.Select(w.GetSettler).OfType<Settler>().FirstOrDefault(IsFit) : null;

    /// <summary>
    /// Who stands in for a healer who lies ill: a pupil first, then whoever has learnt the herbs or the trade.
    /// Null while the healer is well, or when nobody can.
    /// </summary>
    public static Settler? StandIn(GameWorld w, BuildingId hut)
    {
        if (w.GetState(hut) is not { Workers.Count: > 0 } state || HealerAt(w, hut) is not null || w.GetBuilding(hut) is not { } b || w.Defs.SkillOf(b.DefId) is not { } trade) return null;
        return w.Settlers.Where(s => IsFit(s) && !s.IsSoldier && !state.Workers.Contains(s.Id)
                && (SkillRules.IsPupil(w, s) && state.Workers.Any(h => h.Value == s.Teacher)
                    || FamilyRules.CanWork(w, s) && (s.Herbalist || SkillRules.Level(w, s, trade.Id) >= SkillLevel.Journeyman)))
            .OrderBy(s => SkillRules.IsPupil(w, s) ? 0 : 1).ThenByDescending(s => SkillRules.Practice(s, trade.Id)).ThenBy(s => s.Id.Value).FirstOrDefault();
    }

    /// <summary>Somebody can treat people in this hut now.</summary>
    public static bool IsStaffed(GameWorld w, BuildingId hut) => HealerAt(w, hut) is not null || StandIn(w, hut) is not null;

    /// <summary>How much faster a sickness passes under care, and what share of the harm it still does. (1, 1) without care.</summary>
    public static (double Cure, double Harm) Care(GameWorld w, Settler s) => s.CareLeft > 0 && Settings(w) is { } h ? Care(h, s.CareHerbs, s.CareQuality) : (1, 1);

    public static (double Cure, double Harm) Care(HealingDef h, bool herbs, double quality) =>
        (1 + ((herbs ? h.Cure : h.BareCure) - 1) * quality, 1 - (1 - (herbs ? h.Harm : h.BareHarm)) * quality);

    /// <summary>Hot soup helps against some sicknesses.</summary>
    public static double Soup(GameWorld w, Settler s) =>
        s.SoupLeft > 0 && s.Disease is { } id && w.Defs.Threats.Sickness.Soup is var soup && soup.Diseases.Contains(id) ? soup.Cure : 1;

    /// <summary>Days until somebody is well at the care it has now; the care itself runs out sooner.</summary>
    public static double DaysToRecover(GameWorld w, Settler s) => s.DiseaseLeft / Course(w, s).Cure;

    /// <summary>What everybody has without going to a healer: a guest who heals (Ф4) sees to all; one of the people who has learnt the herbs has only home remedies.</summary>
    private static (double Cure, double Harm) Common(GameWorld w)
    {
        var deals = w.Defs.Diplomacy.Deals;
        if (DealRules.Guests(w).Any(g => g.Herbalist)) return (deals.HerbalistCure, deals.HerbalistHarm);
        return !w.Settlers.Any(s => s.Herbalist && IsFit(s)) ? (1, 1) : Settings(w) is { } h ? (h.BareCure, h.BareHarm) : (deals.HerbalistCure, deals.HerbalistHarm);
    }

    /// <summary>
    /// How fast the sickness passes and how much health it takes a day, all help counted. A guest or a neighbour who knows
    /// the herbs helps everyone; a healer's own care counts instead where it is better. The weak bear it worse.
    /// </summary>
    public static (double Cure, double Harm) Course(GameWorld w, Settler s)
    {
        var (common, eased) = Common(w);
        var care = Care(w, s);
        return (Math.Max(common, care.Cure) * Soup(w, s), w.Defs.Disease(s.Disease!).HealthLossPerDay * Math.Min(eased, care.Harm) * SicknessRules.Burden(w, s));
    }

    /// <summary>At the care it has now, the sickness takes this one before it passes.</summary>
    public static bool IsDying(GameWorld w, Settler s) => s.Disease is not null && Course(w, s) is var (cure, harm) && s.Health - harm * s.DiseaseLeft / cure <= 0;

    internal static void Give(Settler s, double days, bool herbs, double quality) => (s.CareLeft, s.CareHerbs, s.CareQuality, s.Cared) = (days, herbs, quality, true);

    // ----- Herbs -----

    /// <summary>Herbs in the huts and in the stores.</summary>
    public static int Stock(GameWorld w) => Settings(w) is { } h ? w.StockTotal(h.Herb) + Huts(w).Sum(b => w.GetState(b.Id)!.Input?.Amount(h.Herb) ?? 0) : 0;

    /// <summary>How many the village wants to have by the winter.</summary>
    public static int Wanted(GameWorld w) => Settings(w) is { } h ? (int)Math.Ceiling(h.PerPerson * w.SettlerCount) : 0;

    public static bool IsSeason(GameWorld w) => Settings(w) is { } h && !w.IsHarvestBlocked(h.Herb) && !HerdRules.IsSnowedIn(w);

    /// <summary>Takes herbs off the shelf of the hut, or else from the nearest store; false = there are none.</summary>
    internal static bool Use(GameWorld w, Building hut, string herb)
    {
        if ((w.GetState(hut.Id)?.Input?.TakeUnreserved(herb, 1) ?? 0) <= 0 && w.TakeFromStorages(herb, 1, hut.Position) <= 0) return false;
        w.Stats.Consumed(herb, 1);
        return true;
    }

    /// <summary>A place in the meadows and glades around where most herbs stand: where the grass is not grazed or mown off. The share is 0..1.</summary>
    public static ((int X, int Y) Cell, double Share)? Patch(GameWorld w, Vec2 from, Vec2 walker, double radius, DeterministicRng rng)
    {
        var region = w.Nav.RegionOf(walker);
        if (region < 0) return null;
        ((int, int), double)? best = null;
        var most = 0.0;
        for (var i = 0; i < Samples; i++)
        {
            var (angle, away) = (rng.NextDouble() * Math.Tau, Math.Sqrt(rng.NextDouble()) * radius);
            var p = from + new Vec2(Math.Cos(angle), Math.Sin(angle)) * away;
            var (x, y) = w.Map.CellOf(p);
            if (!w.Map.InBounds(x, y) || !w.Nav.IsGround(p) || w.Nav.RegionOf(x, y) != region || w.Map.Deposits.IsReserved(x, y) || w.FindBuildingAt(p) is not null) continue;
            var share = HerdRules.ShareAt(w, HerdRules.SquareAt(w, p));
            // The nearer of two like places.
            if (share < 0.15 || share * (1 - 0.4 * away / radius) is var worth && worth <= most) continue;
            (best, most) = (((x, y), share), worth);
        }
        return best;
    }

    private const int Samples = 40;

    // ----- Beasts -----

    /// <summary>Sick animals nobody has given herbs to lately.</summary>
    public static IEnumerable<Animal> Ailing(GameWorld w, BuildingId pen) => HerdRules.HerdOf(w, pen).Where(a => MurrainRules.IsSick(a) && a.CareLeft <= 0);
}
