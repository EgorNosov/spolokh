using Settlement.Core.Defs;
using System.Text.Json.Serialization;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.Threats;

/// <summary>Where something happened: a point, and what to follow from there while it still exists.</summary>
public sealed record EventPlace(Vec2 At, BuildingId? Building = null, SettlerId? Settler = null, int? Raid = null);

/// <summary>One line of the settlement's history shown to the player.</summary>
/// <param name="EventId">What kind of thing it was; equal things of one day may share a line.</param>
public sealed record LogEntry(long Day, string EventId, string Text)
{
    /// <summary>Relations with the factions.</summary>
    public const string Diplomacy = "diplomacy";
    /// <summary>Factions' parties fighting each other.</summary>
    public const string Battle = "battle";
    /// <summary>A thief of the brotherhood on the map.</summary>
    public const string Theft = "theft";
    /// <summary>Food taken from the stores by one of our own (С8).</summary>
    public const string FoodTheft = "foodTheft";
    /// <summary>The court of the community (С8, Л2).</summary>
    public const string Court = "court";
    /// <summary>A fire noticed by night.</summary>
    public const string NightFire = "nightFire";
    /// <summary>A workshop set alight by its night shift.</summary>
    public const string NightWorkFire = "nightWorkFire";
    /// <summary>Beginning of the id of a raid by a faction at war; the faction follows.</summary>
    public const string War = "war_";

    /// <summary>Null: it happened nowhere in particular (or the line comes from an older save).</summary>
    public EventPlace? Place { get; init; }
    /// <summary>Something to worry about.</summary>
    public bool Bad { get; init; }
    /// <summary>A turn in the settlement's fate (war, peace, a treaty): belongs in the chronicle of the year.</summary>
    public bool Major { get; init; }
    /// <summary>How many equal things of the day the line stands for; it words the last one.</summary>
    public int Count { get; init; } = 1;
    /// <summary>Order of writing since the game was started or loaded: tells what is new. Not saved.</summary>
    [JsonIgnore] public long Serial { get; init; }
    /// <summary>Written as one of the things that share a line. Not saved.</summary>
    [JsonIgnore] public bool Joins { get; init; }
}

/// <summary>A random event happened (raid, disease, fire, hail, migrants).</summary>
public sealed record ThreatStarted(string EventId, string Text) : IDomainEvent;
/// <summary>A forced event found nothing to act on and did not happen.</summary>
public sealed record ThreatImpossible(string EventId) : IDomainEvent;
/// <summary>A building was destroyed: cause "fire", an enemy's id, or <see cref="Decay"/> (stage R9).</summary>
public sealed record BuildingDestroyed(BuildingId Id, string DefId, string Cause) : IDomainEvent
{
    public const string Fire = "fire";
    public const string Decay = "decay";
    public const string Storm = "storm";
}
public sealed record FireStarted(BuildingId Id) : IDomainEvent;
/// <summary>Lightning set this building on fire (a <see cref="FireStarted"/> follows).</summary>
public sealed record LightningStruck(BuildingId Id) : IDomainEvent;
public sealed record FireOut(BuildingId Id) : IDomainEvent;
public sealed record SettlerFellSick(SettlerId Id, string Disease, SicknessCause Cause) : IDomainEvent;
/// <summary>A healer has seen to a sick one; <paramref name="By"/>: whoever stood in for the healer, null = the healer.</summary>
public sealed record SettlerTreated(SettlerId Id, bool Herbs, bool First, SettlerId? By) : IDomainEvent;
/// <summary>Much of the settlement is sick; it is over (С6, Б4).</summary>
public sealed record OutbreakBegan(string Disease, int Sick) : IDomainEvent;
public sealed record OutbreakOver(string Disease, int Sick, int Dead) : IDomainEvent;
/// <summary>The settlement lets no strangers in, or lets them in again.</summary>
public sealed record SettlementClosed(bool Closed) : IDomainEvent;
/// <summary>Merchants (null = nobody's) were turned back.</summary>
public sealed record CaravanTurnedBack(string? Faction) : IDomainEvent;
public sealed record SettlerRecovered(SettlerId Id, bool Treated) : IDomainEvent;
