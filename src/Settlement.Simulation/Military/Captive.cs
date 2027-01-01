using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.Military;

public enum CaptiveState
{
    /// <summary>Laid down arms and waits where they stand to be led away.</summary>
    Yielded,
    /// <summary>Goes behind the one who leads them.</summary>
    Led,
    /// <summary>Under lock in a stockade.</summary>
    Held,
    /// <summary>Set free: on the way home.</summary>
    Leaving,
    /// <summary>Broke out and runs.</summary>
    Fleeing,
}

/// <summary>An enemy who yielded (stage С7, К3). Not a settler: no home, no trade; it eats, heals and waits for what the player decides. Plain data: it is saved as is.</summary>
public sealed record Captive
{
    /// <summary>The id it had as an enemy: it keeps its looks by it.</summary>
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>The kind of enemy it was.</summary>
    public string Kind { get; init; } = "";
    public string Race { get; init; } = "";
    public Sex Sex { get; init; }
    /// <summary>Whose man it is; null = nobody's.</summary>
    public string? Faction { get; init; }
    /// <summary>It led its band.</summary>
    public bool Chief { get; init; }
    public CaptiveState State { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    /// <summary>Who goes for it or leads it (settler id).</summary>
    public int? Taker { get; set; }
    /// <summary>The stockade it is kept in.</summary>
    public BuildingId? Prison { get; set; }
    /// <summary>Game days with the fraction: when it yielded, and when it was locked up.</summary>
    public double Since { get; set; }
    public double HeldSince { get; set; }
    /// <summary>The last night it might have broken out.</summary>
    public long Night { get; set; } = -1;
    /// <summary>0..1.</summary>
    public double Health { get; set; } = 1;
    public double Food { get; set; } = 1;
    /// <summary>It has starved here.</summary>
    public bool Starved { get; set; }
    /// <summary>Breaks stone in the yard; whether that was ever so (it is told of once), and stone not yet a whole piece.</summary>
    public bool Labour { get; set; }
    public bool Laboured { get; set; }
    public double Stone { get; set; }
    /// <summary>The day the answer about a ransom comes; null = none was asked.</summary>
    public long? AnswerDay { get; set; }
    /// <summary>Its people would not pay.</summary>
    public bool Refused { get; set; }
    /// <summary>It asks to stay and live here.</summary>
    public bool Asks { get; set; }

    // Walking home or away.
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public Vec2 Exit { get; set; }
}

/// <summary>Cattle a faction gives back: driven here by the road, at home on <see cref="Day"/>.</summary>
public sealed record CattleReturn
{
    public string Faction { get; init; } = "";
    public string Kind { get; init; } = "";
    public int Heads { get; init; }
    public long Day { get; init; }
}

/// <summary>A banner taken from a band whose leader fell or yielded: it hangs in the barracks.</summary>
public sealed record Trophy(string Faction, long Day);

/// <summary>The head of a monster on the wall of the barracks (Д4), and who brought it.</summary>
public sealed record MonsterHead(string Kind, string Hunter, long Day);

public sealed record EnemyYielded(int Captive) : IDomainEvent;
public sealed record CaptiveLocked(int Captive, BuildingId Prison) : IDomainEvent;
/// <summary>It is no longer here: let go, ransomed, away, dead or a settler now.</summary>
public sealed record CaptiveGone(int Captive, string Name, CaptiveEnd How) : IDomainEvent;
public enum CaptiveEnd { Freed, Untaken, Ransomed, Exchanged, Escaped, Starved, Settled }
public sealed record CaptiveBrokeOut(int Captive, string Name, Vec2 Position) : IDomainEvent;
public sealed record CaptiveCaught(int Captive, string Name, Vec2 Position) : IDomainEvent;
public sealed record CaptiveAsksToStay(int Captive) : IDomainEvent;
public sealed record TrophyTaken(string Faction, Vec2 Position) : IDomainEvent;
