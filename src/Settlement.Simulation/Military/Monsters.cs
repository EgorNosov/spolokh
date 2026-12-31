using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.Military;

/// <summary>What was foretold (Д5): the event, the day it comes, and where, if it has a place of its own.</summary>
public sealed record Omen(string Event, long Due, Vec2? Place = null);

/// <summary>A trophy given to a workshop to make <paramref name="Craft"/> of it; taken back, it hangs on the wall again.</summary>
public sealed record CraftOrder(string Craft, MonsterHead Head);

/// <summary>Ravens over somebody who lies unburied too long.</summary>
public sealed record BodyRestless(SettlerId Id, Vec2 Position) : IDomainEvent;
/// <summary>A haunter stood under the door by night and took the strength of somebody asleep.</summary>
public sealed record StrengthDrunk(SettlerId Id, BuildingId House) : IDomainEvent;
/// <summary>A lurker has somebody in its arms.</summary>
public sealed record SettlerSeized(SettlerId Id, int Enemy) : IDomainEvent;
public sealed record TrophyWorked(string Craft, BuildingId Workshop) : IDomainEvent;
