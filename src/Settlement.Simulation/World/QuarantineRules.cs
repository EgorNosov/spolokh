using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The sick keep to their beds, at home or in a house for the sick, and are brought food and water; the settlement may
/// shut itself off from strangers (stage С6, Б4). Pure functions of the state.
/// </summary>
public static class QuarantineRules
{
    public static QuarantineSettings Settings(GameWorld w) => w.Defs.Threats.Sickness.Quarantine;

    /// <summary>So ill that it should lie down.</summary>
    public static bool ShouldLie(GameWorld w, Settler s) => s.Disease is { } id && w.Defs.Disease(id).InBed;

    /// <summary>
    /// Too ill to be about: it does no work and gets up only for what it must. With no bed anywhere it drags itself to work,
    /// slowly: a village without houses would otherwise lie in the rain with nobody to build them.
    /// </summary>
    public static bool KeepsBed(GameWorld w, Settler s) => ShouldLie(w, s) && BedOf(w, s) is not null;

    /// <summary>The house where it lies: that for the sick, else its home.</summary>
    public static BuildingId? BedOf(GameWorld w, Settler s) =>
        s.Ward is { } ward && w.IsComplete(ward) ? ward : s.Home is { } home && w.IsComplete(home) ? home : null;

    /// <summary>In its bed now, behind the door.</summary>
    public static BuildingId? LiesAt(GameWorld w, Settler s) =>
        s is { Activity: SettlerActivity.Recovering, StepStarted: true, CurrentStep.Kind: StepKind.Wait } && !(s.Ward is { } ward && !w.IsComplete(ward)) ? BedOf(w, s) : null;

    /// <summary>Where others bring this one food and water: a sickbed, or a stockade (С8).</summary>
    public static BuildingId? TendedAt(GameWorld w, Settler s) => CourtRules.SitsIn(w, s) ?? (KeepsBed(w, s) ? LiesAt(w, s) : null);

    // ----- The house for the sick -----

    public static IEnumerable<Building> Wards(GameWorld w) => w.Buildings.Where(b => w.Defs.Building(b.DefId).SickBeds > 0 && w.IsComplete(b.Id));

    public static IEnumerable<Settler> PatientsIn(GameWorld w, BuildingId ward) => w.Settlers.Where(s => s.Ward == ward);

    /// <summary>Those of the sick whose place is there. A mother does not leave her baby.</summary>
    public static bool MayGoToWard(GameWorld w, Settler s) =>
        ShouldLie(w, s) && s is { Ward: null, Carrier: null, Embassy: null, Soldier: not { OnDuty: true } } && !AgeRules.IsFading(s) && !FamilyRules.LiesIn(w, s)
        && !w.Settlers.Any(o => o.Nursed && o.Mother == s.Id.Value);

    // ----- Contagion -----

    /// <summary>
    /// Whether the sick one can give it to the other now. About the village: to whoever comes near or shares its home. Lying behind
    /// a door: only to those of that house and to whoever has come in to it.
    /// </summary>
    public static bool Meets(GameWorld w, Settler sick, Settler other, double radius)
    {
        var housemate = sick.Ward is null && sick.Home is { } home && other.Home == home;
        if (LiesAt(w, sick) is not { } bed) return housemate || other.Position.DistanceTo(sick.Position) <= radius;
        return housemate || LiesAt(w, other) == bed || other is { StepStarted: true, CurrentStep: { Building: { } at } step } && at == bed && step.Kind != StepKind.MoveTo;
    }

    // ----- Care of neighbours -----

    /// <summary>Whether somebody is on the way with this for those who lie there.</summary>
    public static bool IsServed(GameWorld w, BuildingId bed, string need)
    {
        foreach (var o in w.Settlers)
            foreach (var r in o.Reservations)
                if (r.Kind == ReservationKind.Care && r.Building == bed && r.Resource == need) return true;
        return false;
    }

    /// <summary>One of its family, or a neighbour under the same roof.</summary>
    public static bool IsClose(Settler carer, Settler s) => carer.Home is { } home && home == s.Home || FamilyRules.AreKin(carer, s) || carer.Spouse == s.Id.Value;

    // ----- Shut off from strangers -----

    public static bool IsClosed(GameWorld w) => w.ClosedSince is not null;

    /// <summary>So many sick at once are an outbreak.</summary>
    public static int OutbreakFrom(GameWorld w) => Math.Max(Settings(w).OutbreakLeast, (int)Math.Ceiling(Settings(w).OutbreakShare * w.SettlerCount));
}

/// <summary>Much of the settlement is down with a sickness.</summary>
public sealed class Outbreak
{
    /// <summary>The disease most had when it began.</summary>
    public required string Disease { get; init; }
    public long Since { get; init; }
    /// <summary>How many it has felled, and how many of them died.</summary>
    public int Sick { get; set; }
    public int Dead { get; set; }
}
