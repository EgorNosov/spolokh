using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;

namespace Settlement.Simulation.Population;

/// <summary>A wound left by an enemy (realism stage С2). Plain data.</summary>
public sealed class Wound
{
    /// <summary>Days until it closes, or until the festering passes by itself.</summary>
    public double DaysLeft { get; set; }
    /// <summary>Cleaned and dressed by a healer: heals faster and does not fester.</summary>
    public bool Treated { get; set; }
    /// <summary>With herbs: without them it heals only half as much faster.</summary>
    public bool Herbs { get; set; }
    public bool Festering { get; set; }
    /// <summary>The least health the settler was left with: a deep wound can cripple.</summary>
    public double Worst { get; set; } = 1;
    /// <summary>The enemy that gave it.</summary>
    public string Cause { get; set; } = "";
}

/// <summary>Somebody who died on the map and is not buried yet (realism stage С2). Plain data.</summary>
public sealed class Body
{
    public required SettlerId Id { get; init; }
    public required string Name { get; init; }
    public required string RaceId { get; init; }
    public Appearance Appearance { get; init; }
    /// <summary>Years it lived; null in the bodies of games before ages.</summary>
    public int? Age { get; init; }
    /// <summary>Where it lies; while <see cref="Carried"/> it is with its bearer.</summary>
    public Vec2 Position { get; set; }
    /// <summary>Game days (with the fraction) at the death.</summary>
    public double DiedAt { get; init; }
    public string Cause { get; init; } = "";
    /// <summary>The settler who came to bury it.</summary>
    public SettlerId? Bearer { get; set; }
    public bool Carried { get; set; }
    /// <summary>The house where it lived, and whether it led the army (Д5).</summary>
    public Buildings.BuildingId? Home { get; init; }
    public bool Warlord { get; init; }
    /// <summary>It was told of as lying too long; it was slain as a haunter and never rises again (Д5).</summary>
    public bool Warned { get; set; }
    public bool Still { get; set; }
    /// <summary>It has walked by night: such a body does not rot, so nobody falls ill of it.</summary>
    public bool Walked { get; set; }
}

/// <summary>Somebody who died where no body could be brought from: at a far town, on the road, in a marsh. A grave without one is made for them. Plain data.</summary>
public sealed class Lost
{
    public required SettlerId Id { get; init; }
    public required string Name { get; init; }
    public int? Age { get; init; }
    public string Cause { get; init; } = "";
    public bool Warlord { get; init; }
    /// <summary>The journey it did not come back from; until the others are home nobody knows. Null = it is known.</summary>
    public int? Journey { get; init; }
    /// <summary>The settler who came to make the grave.</summary>
    public SettlerId? Bearer { get; set; }
}

/// <summary>A grave at a cemetery.</summary>
/// <param name="Empty">There is nobody in it: the body was never brought home.</param>
public sealed record Grave(int Id, string Name, long Day, string Cause, int? Age = null, bool Warlord = false, bool Empty = false);

public sealed record SettlerWounded(SettlerId Id, string Cause) : IDomainEvent;
public sealed record WoundFestered(SettlerId Id) : IDomainEvent;
/// <summary>A neighbour brought the wounded one to the healer.</summary>
public sealed record WoundedCarried(SettlerId Id, SettlerId Bearer) : IDomainEvent;
public sealed record WoundDressed(SettlerId Id) : IDomainEvent;
/// <param name="Lame">It left the settler lame; otherwise only a scar at most.</param>
public sealed record WoundHealed(SettlerId Id, bool Lame, bool Scar) : IDomainEvent;
public sealed record SettlerBuried(SettlerId Id, string Name, Buildings.BuildingId Cemetery, bool Empty = false) : IDomainEvent;
/// <summary>Nobody buried the body in time.</summary>
public sealed record BodyDecayed(SettlerId Id, string Name, Vec2 Position) : IDomainEvent;
