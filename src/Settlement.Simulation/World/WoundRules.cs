using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>What wounds do to people (realism stage С2). Pure functions of the state.</summary>
public static class WoundRules
{
    /// <summary>Needs a healer: sick and given no herbs for a day, or with a wound nobody has dressed.</summary>
    public static bool NeedsHealer(Settler s) => s.Disease is not null && s.CareLeft <= 0 || s.Wound is { Treated: false };

    /// <summary>How much faster than by itself a wound closes: dressed with herbs, dressed without them (half of that), or not at all.</summary>
    public static double HealingPace(Core.Defs.WoundSettings rules, Wound wound) =>
        !wound.Treated ? 1 : 1 + (rules.HealDays / rules.TreatedHealDays - 1) * (wound.Herbs ? 1 : 0.5);

    /// <summary>Lies in bed or should: does no work.</summary>
    public static bool IsBedridden(GameWorld w, Settler s) => s.Wound is not null || QuarantineRules.KeepsBed(w, s);

    /// <summary>Running for shelter nobody feels the wound: else the first bite would decide everything.</summary>
    public static double WalkSpeed(GameWorld w, Settler s) =>
        (s.Wound is not null && s.Activity != SettlerActivity.Hiding ? w.Defs.Threats.Wounds.WalkSpeed : 1) * (s.Lame ? w.Defs.Threats.Wounds.LameSpeed : 1)
        * (s.Activity == SettlerActivity.CarryingWounded ? w.Defs.Threats.Wounds.CarrySpeed : 1);

    /// <summary>So badly wounded that a neighbour should carry it to the healer.</summary>
    public static bool CannotWalk(GameWorld w, Settler s) => s.Wound is { Treated: false } && s.Health < w.Defs.Threats.Wounds.CarryBelow;

    /// <summary>The bearer came for, or carries, this one.</summary>
    public static bool Rescues(Settler bearer, SettlerId wounded)
    {
        foreach (var r in bearer.Reservations)
            if (r.Kind == ReservationKind.Rescue && r.Amount == wounded.Value) return true;
        return false;
    }

    /// <summary>Somebody is on the way to carry it.</summary>
    public static bool AwaitsBearer(GameWorld w, Settler s) => s.Wound is not null && w.Settlers.Any(o => Rescues(o, s.Id));

    /// <summary>A soldier fights on with a wound, but worse.</summary>
    public static double Attack(GameWorld w, Settler s) => s.Wound is not null ? w.Defs.Threats.Wounds.Attack : 1;
}
