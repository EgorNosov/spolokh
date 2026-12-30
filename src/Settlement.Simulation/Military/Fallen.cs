using Settlement.Core.Events;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.Military;

/// <summary>One who fell in war, for the memorial stone (stage С7, К4). Plain data.</summary>
/// <param name="Town">The foreign town they fell at; null = at home.</param>
public sealed record Fallen(int Id, string Name, long Day, string Cause, string? Town);

/// <summary>Payday: coins given out, and how many went without.</summary>
public sealed record SoldiersPaid(int Coins, int Unpaid) : IDomainEvent;
/// <summary>Served too long for nothing and laid the arms down.</summary>
public sealed record SoldierQuit(SettlerId Settler) : IDomainEvent;
/// <summary>The settlement is weary of war, or is no longer.</summary>
public sealed record WearinessChanged(bool Weary) : IDomainEvent;
