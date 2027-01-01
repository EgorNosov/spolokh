using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Law;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>The community judges its own (stage С8, Л2): when it meets, who comes, what may be said and what the elders would say.</summary>
public static class CourtRules
{
    public static CourtDef Settings(GameWorld w) => w.Defs.Law.Court;

    public static TheftCase? CaseOf(GameWorld w, Trial t) => w.Law.Cases.FirstOrDefault(x => x.Id == t.Case);

    // ----- The meeting -----

    /// <summary>Hours of this day (0..1) between which people stand about the accused: from the end of work, and not into the night.</summary>
    public static (double From, double To) Hours(GameWorld w, double seconds)
    {
        var from = EveningRules.Begins(w, seconds) - Settings(w).Earlier;
        return (from, Math.Min(from + Settings(w).Length, SleepRules.Hours(w, seconds).Bed));
    }

    /// <summary>Grown up, well and with nothing that cannot wait.</summary>
    public static bool Comes(GameWorld w, Settler s)
    {
        if (w.Law.Court is not { Sits: true } t) return false;
        if (s.Id.Value == t.Accused) return s is { Embassy: null, Wound: null } && !QuarantineRules.KeepsBed(w, s);
        return s is { Disease: null, Wound: null, Embassy: null, Carrier: null } && FamilyRules.CanWork(w, s) && s.Position.DistanceTo(t.Place) <= Settings(w).Reach
            && !(s.Workplace is { } at && HealingRules.IsHut(w, at) && w.Settlers.Any(o => o.Id != s.Id && WoundRules.NeedsHealer(o)));
    }

    /// <summary>The accused by the fire, the others around, the council in front.</summary>
    public static Vec2 Spot(GameWorld w, Trial t, Settler s)
    {
        var (turn, far) = s.Id.Value == t.Accused ? (Math.PI / 2, 1.7)
            : (s.Id.Value * 2.39996, w.HasCouncil && ElderRules.IsRespected(w, s) ? 2.9 : 3.7 + s.Id.Value % 3 * 0.8);
        var spot = t.Place + new Vec2(Math.Cos(turn), Math.Sin(turn)) * far;
        return w.Map.InWorldBounds(spot) && w.Nav.IsWalkable(spot) && w.Nav.RegionOf(spot) == w.Nav.RegionOf(t.Place) ? spot : t.Place + new Vec2(1.5, 0);
    }

    public static bool Stands(Settler s) => s is { StepStarted: true, CurrentStep.Kind: StepKind.Court };

    // ----- What may be said -----

    /// <summary>A stockade with room.</summary>
    public static BuildingId? Prison(GameWorld w) =>
        w.Buildings.Where(b => CaptiveRules.Cells(w, b.Id) > 0 && CaptiveRules.Room(w, b.Id) > 0).Select(b => (BuildingId?)b.Id).FirstOrDefault();

    /// <summary>A mother of a baby in arms, or one who expects a child, is not locked up.</summary>
    public static bool IsMother(GameWorld w, Settler s) => s.DueAt is not null || FamilyRules.LiesIn(w, s) || w.Settlers.Any(o => o.Nursed && o.Mother == s.Id.Value);

    public static bool May(GameWorld w, Trial t, Verdict v) => v switch
    {
        Verdict.LetGo => t.Doubt,
        Verdict.Forgive => !t.Doubt,
        Verdict.Jail => Prison(w) is not null && w.GetSettler(new SettlerId(t.Accused)) is { } s && !IsMother(w, s),
        _ => true,
    };

    /// <summary>Thefts this one has answered for before.</summary>
    public static int Priors(GameWorld w, int settler) => w.Law.Cases.Count(x => x.Thief == settler && LawRules.IsKnown(x) && x.Verdict is not (null or Verdict.LetGo));

    /// <summary>It was for hungry children, and for the first time: the village asks to forgive.</summary>
    public static bool Pleads(GameWorld w, Trial t) => !t.Doubt && CaseOf(w, t) is { ForChildren: true } && Priors(w, t.Accused) == 0;

    /// <summary>What the council of elders would say; null = there is none.</summary>
    public static Verdict? Advice(GameWorld w, Trial t)
    {
        if (!w.HasCouncil || CaseOf(w, t) is not { } x) return null;
        if (t.Doubt) return Verdict.LetGo;
        return Priors(w, t.Accused) switch
        {
            0 => x.ForChildren || x.Stopped ? Verdict.Forgive : Verdict.Work,
            1 => May(w, t, Verdict.Jail) ? Verdict.Jail : Verdict.Work,
            _ => Verdict.Exile,
        };
    }

    /// <summary>Whom people suspect when nobody saw the thief: often the right one, else the hungriest of another house.</summary>
    internal static Settler? Suspect(GameWorld w, TheftCase x)
    {
        var thief = w.GetSettler(new SettlerId(x.Thief));
        var other = w.Settlers.Where(s => s.Id.Value != x.Thief && s is { IsSoldier: false, Home: { } home } && home.Value != x.House && FamilyRules.CanWork(w, s))
            .OrderByDescending(s => LawRules.Drive(w, s)).ThenBy(s => BirthRoll.Unit(w.Seed, s.Id.Value, 0x1A_0003UL + (ulong)x.Id)).ThenBy(s => s.Id.Value).FirstOrDefault();
        return thief is not null && (other is null || BirthRoll.Unit(w.Seed, x.Id, 0x1A_0004UL) < Settings(w).SuspectRight) ? thief : other;
    }

    // ----- Punishments -----

    /// <summary>Works off a theft: no evenings of leisure.</summary>
    public static bool WorksOff(GameWorld w, Settler s) => w.Law.Penance.Count > 0 && w.Law.Penance.ContainsKey(s.Id.Value);

    /// <summary>The stockade where somebody serves a sentence.</summary>
    public static BuildingId? JailOf(GameWorld w, Settler s) => w.Law.Jailed.Count > 0 && w.Law.Jailed.TryGetValue(s.Id.Value, out var x) ? new BuildingId(x.Prison) : null;

    /// <summary>Behind the door there now.</summary>
    public static BuildingId? SitsIn(GameWorld w, Settler s) =>
        s is { Activity: SettlerActivity.Imprisoned or SettlerActivity.Sleeping, StepStarted: true, CurrentStep.Kind: StepKind.Wait or StepKind.Sleep } ? JailOf(w, s) : null;

    public static bool IsLeaving(GameWorld w, Settler s) => w.Law.Leaving.Count > 0 && w.Law.Leaving.ContainsKey(s.Id.Value);

    /// <summary>Under lock or on the way out: neither works nor fights.</summary>
    public static bool IsHeld(GameWorld w, Settler s) => JailOf(w, s) is not null || IsLeaving(w, s);

    /// <summary>Who goes with one who is driven out: perhaps the wife or husband, and the children nobody is left to look after.</summary>
    internal static List<Settler> Followers(GameWorld w, Settler s, int trial)
    {
        var gone = new List<Settler> { s };
        if (s.Spouse is { } id && w.GetSettler(new SettlerId(id)) is { } spouse && !IsHeld(w, spouse) && spouse is { IsSoldier: false, Wound: null }
            && BirthRoll.Unit(w.Seed, trial, 0x1A_0005UL) < Settings(w).SpouseFollows) gone.Add(spouse);
        foreach (var child in w.Settlers.Where(o => FamilyRules.IsChild(w, o) && (o.Mother is not null || o.Father is not null)))
        {
            var parents = new[] { child.Mother, child.Father }.OfType<int>().Select(x => w.GetSettler(new SettlerId(x)) ?? w.GetAway(new SettlerId(x))).OfType<Settler>().ToList();
            if (parents.Any(gone.Contains) && parents.All(gone.Contains) || child.Nursed && gone.Any(g => g.Id.Value == child.Mother)) gone.Add(child);
        }
        return gone;
    }
}
