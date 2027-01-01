using Settlement.Core.Events;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.Military;

/// <summary>The one over the whole army (Д4). The name is kept for the day there is nobody left to ask. Feasted: the village has begun to celebrate the choice.</summary>
public sealed record Warlord(int Settler, string Name, string Temper, long Since, bool Feasted = false);

/// <summary>One the army puts forward to lead it, and their temper (military.json, "warlord").</summary>
public sealed record WarlordBid(int Settler, string Temper);

public sealed record WarlordWanted : IDomainEvent;
public sealed record WarlordChosen(SettlerId Settler) : IDomainEvent;
/// <summary>The army has no warlord any more: dead, captured, or a soldier no longer.</summary>
public sealed record WarlordGone(SettlerId Settler, string Name, bool Dead, bool Captured = false) : IDomainEvent;
public sealed record HeadTaken(string Kind, SettlerId Hunter) : IDomainEvent;
