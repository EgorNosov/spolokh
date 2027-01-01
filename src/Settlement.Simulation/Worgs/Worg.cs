using System.Text.Json.Serialization;
using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.Worgs;

public enum WorgActivity { Lying, Walking, Running, Fighting }

/// <summary>A great wolf of the settlement (stage "New troops", Д7). Plain data, saved as it is; <c>WorgSystem</c> moves it.</summary>
public sealed record Worg
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public Sex Sex { get; init; }
    /// <summary>Game day of birth.</summary>
    public double Born { get; init; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public BuildingId? Kennel { get; set; }
    /// <summary>0..1.</summary>
    public double Health { get; set; } = 1;
    /// <summary>0..1; at 1 it carries a rider and keeps watch.</summary>
    public double Tame { get; set; }
    /// <summary>Days without meat.</summary>
    public int Hungry { get; set; }
    /// <summary>Part of a portion it has eaten ahead.</summary>
    public double Belly { get; set; }
    /// <summary>Game day its cubs will be born; null = none on the way.</summary>
    public double? Due { get; set; }
    /// <summary>The soldier it carries (settler id), and whether he is in the saddle now.</summary>
    public int? Rider { get; set; }
    public bool Mounted { get; set; }
    /// <summary>Mornings with the same rider.</summary>
    public int Bond { get; set; }
    /// <summary>The fallen rider it mourns (settler id), and the day it comes back to itself.</summary>
    public int? Mourned { get; set; }
    public double MournsUntil { get; set; }
    /// <summary>The hunter it goes with (settler id).</summary>
    public int? Hunter { get; set; }
    /// <summary>The day it last brought down game: it sleeps through the night after; -1 = it has slept.</summary>
    public long HuntedDay { get; set; } = -1;
    /// <summary>Beyond the map with its rider.</summary>
    public bool Out { get; set; }
    /// <summary>So hungry that it goes for cattle, or for people, today.</summary>
    public bool Hunts { get; set; }
    /// <summary>Has had enough: it runs back to the woods.</summary>
    public bool Leaving { get; set; }
    public WorgActivity Activity { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public Vec2 PathGoal { get; set; }
    public double Timer { get; set; }
    /// <summary>Seconds to its next bite, and to the next blow of the enemy it fights.</summary>
    public double Cooldown { get; set; }
    public double Struck { get; set; }
}

/// <summary>All of them, by id.</summary>
public sealed class WorgState
{
    public SortedDictionary<int, Worg> All { get; } = [];
    public int NextId { get; set; } = 1;
    public long Day { get; set; } = -1;
    /// <summary>The year the horde last gave cubs; -1 = never.</summary>
    public long GiftYear { get; set; } = -1;
    /// <summary>The evening they last sang, and the day merchants last waited for the morning because of it.</summary>
    public long SongDay { get; set; } = -1;
    public long HeldDay { get; set; } = -1;
}

/// <summary>It was killed, alone or with its rider.</summary>
public sealed record WorgDied(int Id) : IDomainEvent;

/// <summary>It whines for meat, growls at a stranger, or howls when it goes.</summary>
public sealed record WorgHeard(int Id, Vec2 At, bool Growls) : IDomainEvent;
