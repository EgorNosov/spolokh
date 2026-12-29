using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// Oxen, the plough, the cart, the dung and the calf of the newly wed (stage С5, Х4). Pure functions of the state but for
/// <see cref="MatchUp"/> and <see cref="Follow"/>.
/// </summary>
public static class OxRules
{
    public static OxenSettings Settings(GameWorld w) => w.Defs.Livestock.Oxen;

    // ----- One ox -----

    /// <summary>It has learnt to go in the yoke.</summary>
    public static bool IsReady(Animal a) => a is { Ox: true, Retired: false, Trained: >= 1 - 1e-9 };

    /// <summary>It is old enough to rest for good.</summary>
    public static bool HasEarnedRest(GameWorld w, Animal a, double now) => a is { Ox: true, Retired: false } && HerdRules.AgeOf(a, now) >= Settings(w).Retire * HerdRules.LifeOf(w, a);

    /// <summary>The bull a pen can best spare for the yoke: a grown one, but never the only sire where there are cows; the youngest.</summary>
    public static Animal? Candidate(GameWorld w, BuildingId pen, double now) =>
        HerdRules.HerdOf(w, pen).Where(a => CanTrain(w, a, now)).OrderByDescending(a => a.Born).ThenBy(a => a.Id).FirstOrDefault();

    public static bool CanTrain(GameWorld w, Animal a, double now)
    {
        if (a is not { Sex: Sex.Male, Ox: false, Pen: { } pen } || HerdRules.Def(w, a).Ox.Length == 0 || !HerdRules.IsAdult(w, a, now)) return false;
        var kin = HerdRules.HerdOf(w, pen).Where(o => o.Kind == a.Kind && o.Id != a.Id).ToList();
        return kin.All(o => o.Sex == Sex.Male) || kin.Any(o => IsSire(w, o, now));
    }

    /// <summary>A grown male that breeds.</summary>
    public static bool IsSire(GameWorld w, Animal a, double now) => a is { Sex: Sex.Male, Ox: false } && HerdRules.IsAdult(w, a, now);

    // ----- Pairs -----

    public static Animal? MateOf(GameWorld w, Animal a) =>
        a.Mate is { } id && w.Livestock.Animals.GetValueOrDefault(id) is { } mate && mate.Mate == a.Id && mate.Pen == a.Pen && IsReady(mate) ? mate : null;

    /// <summary>Oxen without a mate find one in their pen; the two know nothing of each other yet.</summary>
    internal static void MatchUp(GameWorld w)
    {
        var single = new SortedDictionary<int, Animal>(); // by pen
        foreach (var a in w.Livestock.Animals.Values)
        {
            if (!a.Ox || MateOf(w, a) is not null && IsReady(a)) continue;
            (a.Mate, a.Bond) = (null, 0);
            if (!IsReady(a) || a.Pen is not { } pen) continue;
            if (!single.Remove(pen.Value, out var other)) { single[pen.Value] = a; continue; }
            (a.Mate, other.Mate, a.Bond, other.Bond) = (other.Id, a.Id, 0, 0);
        }
    }

    public static IEnumerable<(Animal A, Animal B)> Pairs(GameWorld w) =>
        w.Livestock.Animals.Values.Where(a => IsReady(a) && a.Mate > a.Id).Select(a => (a, MateOf(w, a)!)).Where(p => p.Item2 is not null);

    private static bool IsFit(GameWorld w, Animal a) => a.Health >= 0.5 && !MurrainRules.IsSick(a) && a.DrivenBy is null && a.Satiety >= Settings(w).Satiety;

    /// <summary>The nearest pair fit for work that nobody drives or is going for.</summary>
    public static (Animal A, Animal B)? Free(GameWorld w, Settler s, double reach)
    {
        (Animal, Animal)? best = null;
        var nearest = reach;
        foreach (var (a, b) in Pairs(w))
        {
            if (!IsFit(w, a) || !IsFit(w, b) || IsTaken(w, a, s) || w.Nav.RegionOf(a.Position) != w.Nav.RegionOf(s.Position)) continue;
            var far = a.Position.DistanceTo(s.Position);
            if (far <= nearest) (best, nearest) = ((a, b), far);
        }
        return best;
    }

    /// <summary>In the yoke, or somebody is on the way to put it there.</summary>
    public static bool IsTaken(GameWorld w, Animal a, Settler? but = null) =>
        IsYoked(w, a) || w.Settlers.Any(o => o.Id != but?.Id && o.Plan.Skip(o.StepIndex).Any(p => p.Kind == StepKind.Yoke && (p.Amount == a.Id || p.Amount == a.Mate)));

    public static bool IsYoked(GameWorld w, Animal a) => w.Livestock.Teams.Count > 0 && w.Livestock.Teams.Values.Any(t => t.Left == a.Id || t.Right == a.Id);

    public static OxTeam? TeamOf(GameWorld w, Settler s) => w.Livestock.Teams.GetValueOrDefault(s.Id.Value);

    // ----- At work -----

    public static double BondOf(GameWorld w, OxTeam team) => w.Livestock.Animals.GetValueOrDefault(team.Left)?.Bond ?? 0;

    /// <summary>How many times faster a field is sown behind this pair.</summary>
    public static double PloughPace(GameWorld w, double bond) => Settings(w).Plough * (1 + Settings(w).Bond * bond);

    /// <summary>Metres a second of a team here, before what the ground costs everybody: mud holds a cart back.</summary>
    public static double Speed(GameWorld w, OxTeam team, Vec2 at) => Settings(w).Speed / (team.Cart ? 1 + Mud(w, at) : 1);

    /// <summary>What the wet ground of a place adds to the way of a cart: 0 on cobbles and in the dry.</summary>
    public static double Mud(GameWorld w, Vec2 at)
    {
        var rules = w.Defs.Livestock.Cart;
        var road = w.RoadUnder(at);
        return road is { Paved: true } ? 0 : w.Climate.Wet * (road is null && w.TrailAt(at).Stage < w.Defs.Trails.Stages.Count ? rules.MudOpen : rules.MudRoad);
    }

    /// <summary>The way of a plough over a field, 0..1: up one half and down the other.</summary>
    public static Vec2 Furrow(OrientedRect field, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var (half, turn) = (field.Depth / 2 - 2, field.Width / 4);
        // The two runs and the half circle between them, by their length.
        var (run, bend) = (half * 2, Math.PI * turn);
        var at = t * (run * 2 + bend);
        if (at <= run) return field.ToWorld(new Vec2(-turn, half - at));
        if (at >= run + bend) return field.ToWorld(new Vec2(turn, at - run - bend - half));
        var angle = (at - run) / turn;
        return field.ToWorld(new Vec2(-Math.Cos(angle) * turn, -half - Math.Sin(angle) * Math.Min(turn, 1.5)));
    }

    private const double BehindDriver = 1.9, CartBehind = 2.6, PloughBehind = 1.7;

    /// <summary>The oxen go after their driver and draw the cart or the plough after them.</summary>
    internal static void Follow(GameWorld w, OxTeam team, Settler driver)
    {
        // Behind the plough the driver is last: where the oxen are is settled by the work itself.
        if (driver is { StepStarted: true, CurrentStep.Kind: StepKind.Sow } && !team.Cart) team.Rig = driver.Position + (team.Oxen - driver.Position) * 0.3;
        else
        {
            team.Oxen = Drawn(team.Oxen, driver.Position, BehindDriver);
            team.Rig = Drawn(team.Rig, team.Oxen, team.Cart ? CartBehind : PloughBehind);
        }
        var way = (team.Oxen - team.Rig).Normalized();
        var side = new Vec2(-way.Y, way.X) * 0.55;
        foreach (var (id, at) in new[] { (team.Left, team.Oxen - side), (team.Right, team.Oxen + side) })
            if (w.Livestock.Animals.GetValueOrDefault(id) is { } ox)
            {
                ox.Activity = at.DistanceTo(ox.Position) > 0.01 ? AnimalActivity.Walking : AnimalActivity.Standing;
                (ox.Position, ox.Path, ox.Timer) = (at, null, 0);
            }
    }

    private static Vec2 Drawn(Vec2 what, Vec2 after, double length)
    {
        var way = after - what;
        return way.Length <= length ? what : after - way * (length / way.Length);
    }

    // ----- Dung -----

    /// <summary>Units a field would take up now; 0 = none, or not worth the way.</summary>
    public static int DungWanted(GameWorld w, Farming.FieldState field)
    {
        var rules = w.Defs.Livestock.Dung;
        if (rules.Strength <= 0 || field.Stage != Farming.FieldStage.Fallow) return 0;
        var units = (int)((1 - field.Soil) / rules.Strength * field.AreaM2 / 100);
        return units < rules.Least ? 0 : units;
    }

    /// <summary>What lies ready in a pen and nobody is coming for.</summary>
    public static int DungReady(GameWorld w, BuildingId pen) =>
        (int)(w.GetState(pen)?.Dung ?? 0) - w.Settlers.Sum(s => s.Plan.Skip(s.StepIndex).Where(p => p.Kind == StepKind.TakeDung && p.Building == pen).Sum(p => p.Amount));

    /// <summary>Units a day a herd leaves in its pen when it stays there all day.</summary>
    public static double DungPerDay(GameWorld w, Animal a, double now) => HerdRules.Def(w, a).Dung * HerdRules.Size(w, a, now);

    // ----- The calf of the newly wed -----

    /// <summary>The calf a couple would be given: the oldest that is nobody's.</summary>
    public static Animal? CalfFor(GameWorld w, double now) => w.Defs.Livestock.Dowry.Kind is { Length: > 0 } kind
        ? w.Livestock.Animals.Values.Where(a => a.Kind == kind && a is { Owner: null, Ox: false, Pen: not null } && !HerdRules.IsAdult(w, a, now)).OrderBy(a => a.Born).ThenBy(a => a.Id).FirstOrDefault() : null;

    /// <summary>The bride it was given to and her husband, those of them who live.</summary>
    public static IEnumerable<Settler> OwnersOf(GameWorld w, Animal a) =>
        a.Owner is { } bride ? w.Settlers.Concat(w.Away).Where(s => s.Id.Value == bride || s.Spouse == bride) : [];
}
