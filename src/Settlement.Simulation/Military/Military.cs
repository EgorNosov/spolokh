using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.Military;

/// <summary>What a squad was told to do.</summary>
public enum OrderKind
{
    /// <summary>No order: soldiers live like settlers and defend themselves and their surroundings.</summary>
    None,
    /// <summary>Walk to a point without stopping to fight, then guard it.</summary>
    Move,
    /// <summary>Stay at a point and fight enemies that come near it.</summary>
    Guard,
    /// <summary>Chase and fight one enemy.</summary>
    Attack,
    /// <summary>Stand still; hit only enemies within weapon range.</summary>
    Hold,
    /// <summary>Go back to the barracks without fighting.</summary>
    Retreat,
    /// <summary>Go into a tower and shoot from it.</summary>
    Garrison,
}

public sealed record SquadOrder(OrderKind Kind)
{
    public Vec2 Point { get; init; }
    public int? Enemy { get; init; }
    public BuildingId? Building { get; init; }
    public static readonly SquadOrder None = new(OrderKind.None);
}

/// <summary>A group of soldiers that receives orders together.</summary>
public sealed class Squad(int id, string name, BuildingId home)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    /// <summary>Barracks the squad belongs to (retreat target).</summary>
    public BuildingId Home { get; set; } = home;
    public List<SettlerId> Members { get; } = [];
    public SquadOrder Order { get; set; } = SquadOrder.None;
    /// <summary>Settlers called to arms (disbanded together by the "stand down" command).</summary>
    public bool Levy { get; init; }
    /// <summary>Half of it or more ran, and not all are back yet (told of once).</summary>
    public bool Routed { get; set; }
    /// <summary>It has a banner (С7, К2), carried by this member; where it was last seen.</summary>
    public bool Banner { get; set; }
    public int? Bearer { get; set; }
    public Vec2 BannerAt { get; set; }
    /// <summary>Whom the player put in command (Д1), by settler id; null = the most seasoned leads.</summary>
    public int? Leader { get; set; }
    /// <summary>Things for its leader that are ordered and not made yet, by their entry in the gear (Д1, Д2).</summary>
    public SortedSet<string> Orders { get; } = new(StringComparer.Ordinal);
}

public enum RaidPhase { Attacking, Leaving }

/// <summary>Enemies that came together (one event).</summary>
public sealed class Raid(int id, string eventId, string enemy, Vec2 exit, double startSeconds)
{
    public int Id { get; } = id;
    public string EventId { get; } = eventId;
    public string Enemy { get; } = enemy;
    /// <summary>Where they came from and where they run to.</summary>
    public Vec2 Exit { get; set; } = exit;
    public double StartSeconds { get; internal set; } = startSeconds;
    public List<int> Members { get; } = [];
    public RaidPhase Phase { get; set; } = RaidPhase.Attacking;
    public int Killed { get; set; }
    /// <summary>Those who yielded (С7, К3).</summary>
    public int Captured { get; set; }
    public int InitialCount { get; set; }
    /// <summary>Hit points of all of them when they came (Д2; 0 = saved before that), and whether a faction's leader is at their head.</summary>
    public double InitialHp { get; set; }
    public bool Led { get; set; }
    /// <summary>He is a warlord of this temper (Д4).</summary>
    public string? Warlord { get; set; }
    /// <summary>Goods carried away by raiders who escaped.</summary>
    public SortedDictionary<string, int> Stolen { get; } = new(StringComparer.Ordinal);
    /// <summary>The faction that sent this war band (null for bandits, beasts and monsters).</summary>
    public string? Faction { get; set; }
    /// <summary>They came by night and nobody has noticed them yet (С4).</summary>
    public bool Unseen { get; set; }
    /// <summary>Livestock driven away, by kind, and meat the beasts have had (Х6).</summary>
    public SortedDictionary<string, int> Driven { get; } = new(StringComparer.Ordinal);
    public double Fed { get; set; }
    /// <summary>The call to a duel (С7, К2): at most one a raid.</summary>
    public bool DuelAsked { get; set; }
    public Duel? Duel { get; set; }
    /// <summary>Whose body walks: it is laid down again when this ends (Д5).</summary>
    public Body? Risen { get; set; }
    /// <summary>Soldiers who gave or took a blow (С7, К4), by id.</summary>
    public SortedSet<int> Fighters { get; } = [];
}

public sealed class Enemy(int id, string defId, int raid, Vec2 position, double hp)
{
    public int Id { get; } = id;
    public string DefId { get; } = defId;
    public int Raid { get; } = raid;
    public Vec2 Position { get; set; } = position;
    public Vec2 PreviousPosition { get; set; } = position;
    public double Hp { get; set; } = hp;
    public double Cooldown { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public Vec2 PathGoal { get; set; }
    public double RepathTimer { get; set; }
    public bool Leaving { get; set; }
    /// <summary>The will to fight, 0..1 (С7); only of those who can lose it.</summary>
    public double Spirit { get; set; } = 1;
    /// <summary>It has thrown its torch (Д2).</summary>
    public bool Torched { get; set; }
    /// <summary>Seconds spent at a storage filling the sack.</summary>
    public double Stealing { get; set; }
    public string? LootResource { get; set; }
    public int LootAmount { get; set; }
    /// <summary>The animal it drives away (Х6).</summary>
    public int? Driving { get; set; }
    public bool Laden => LootAmount > 0 || Driving is not null;
    /// <summary>Somebody it drags to its lair (Д5), and the houses it has been to this night.</summary>
    public SettlerId? Holding { get; set; }
    public List<int> Visited { get; init; } = [];
    /// <summary>The animal it goes for now.</summary>
    public int? TargetAnimal { get; set; }
    /// <summary>What it attacks now (for the renderer and tests).</summary>
    public SettlerId? TargetSettler { get; set; }
    public BuildingId? TargetBuilding { get; set; }
}

/// <summary>An arrow was pulled out of the walls: <paramref name="Goods"/> of the resource came of the heads.</summary>
public sealed record ArrowsGathered(BuildingId From, SettlerId By, int Goods) : IDomainEvent;
/// <summary>The first buckets stand filled by a well: somebody with a torch was seen.</summary>
public sealed record WaterReady(BuildingId Well) : IDomainEvent;

/// <summary>Damage rules shared by soldiers, towers and enemies.</summary>
public static class Combat
{
    /// <summary>Damage of one hit: attack minus armour (but a share of it always gets through: even plate has gaps), times the target's cover.</summary>
    public static double Damage(double attack, double defense, double cover, MilitarySettings rules) =>
        Math.Max(Math.Max(rules.MinDamage, attack * rules.MinShare), attack - defense) * cover;
}

public sealed record SoldierTrained(SettlerId Settler, string Unit, int Squad) : IDomainEvent;
public sealed record SoldierDisbanded(SettlerId Settler) : IDomainEvent;
/// <summary>Settlers took up spears (<paramref name="Count"/> &gt; 0) or laid them down (0).</summary>
public sealed record LevyChanged(int Count) : IDomainEvent;
/// <summary>One soldier lost heart and runs, or is calm again (С7).</summary>
public sealed record SoldierBroke(SettlerId Settler, int Squad) : IDomainEvent;
public sealed record SoldierRallied(SettlerId Settler, int Squad) : IDomainEvent;
/// <summary>Half of a squad or more runs (<paramref name="Running"/>), or all are back.</summary>
public sealed record SquadRouted(int Squad, bool Running) : IDomainEvent;
public sealed record GearGathered(SettlerId Settler, int Pieces) : IDomainEvent;
public sealed record GearMended(BuildingId Shop, string Item, int Pieces) : IDomainEvent;
public sealed record BannerRaised(int Squad) : IDomainEvent;
public sealed record LeaderAppointed(int Squad, SettlerId Leader) : IDomainEvent;
public sealed record LeaderGearMade(int Squad, string Gear, BuildingId Shop) : IDomainEvent;
/// <summary>The army has gathered and sets out (Д2: the horn sounds).</summary>
public sealed record ArmyMarched(int Embassy, Vec2 At) : IDomainEvent;
/// <summary>An arrow flies (Д2): for the picture only, whoever it hits is hurt already.</summary>
public sealed record ArrowShot(Vec2 From, Vec2 To) : IDomainEvent;
public sealed record LeaderSpoke(int Embassy, SettlerId Leader) : IDomainEvent;
public sealed record CharmGiven(SettlerId From, SettlerId To) : IDomainEvent;
public sealed record BannerPassed(int Squad, SettlerId Bearer) : IDomainEvent;
public sealed record BannerLost(int Squad, Vec2 Position) : IDomainEvent;
public sealed record DuelOffered(int Raid, SettlerId Champion) : IDomainEvent;
public sealed record DuelAccepted(int Raid, SettlerId Champion) : IDomainEvent;
/// <param name="Withdrew">The band goes home without a fight.</param>
public sealed record DuelOver(int Raid, SettlerId Champion, DuelPhase Outcome, bool Withdrew = false) : IDomainEvent;
public sealed record EnemyBroke(int Enemy, int Raid) : IDomainEvent;
public sealed record SquadOrdered(int Squad, OrderKind Kind) : IDomainEvent;
public sealed record RaidArrived(int Raid, string EventId, string Enemy, int Count) : IDomainEvent;
/// <summary>The last enemy of a raid died or left the map.</summary>
public sealed record RaidEnded(int Raid, int Killed, int Escaped, IReadOnlyDictionary<string, int> Stolen, int Captured = 0) : IDomainEvent;
/// <summary>A rider went down (Д6): he fights on on foot as <paramref name="Now"/>, or his beast does without him.</summary>
public sealed record RiderThrown(int Enemy, int Now, bool BeastLives) : IDomainEvent;
public sealed record EnemyKilled(int Enemy, string DefId) : IDomainEvent;
public sealed record EnemyRemoved(int Enemy) : IDomainEvent;
public sealed record EnemySpawned(Enemy Enemy) : IDomainEvent;
