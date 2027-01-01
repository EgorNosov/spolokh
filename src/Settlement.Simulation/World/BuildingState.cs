using Settlement.Core.Events;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Construction;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Population;
using Settlement.Simulation.Resources;

namespace Settlement.Simulation.World;

public enum WorkStatus
{
    Ok,
    /// <summary>No unclaimed deposits of the right kind within the radius.</summary>
    NoDeposits,
    /// <summary>Workers cannot unload: every storage is full or unreachable.</summary>
    StorageFull,
    /// <summary>A recipe input is missing in every reachable storage.</summary>
    NoInputs,
    /// <summary>The settlement already holds the building's stock limit of its product.</summary>
    StockLimitReached,
    /// <summary>The building requires tools and there are none.</summary>
    NoTools,
    /// <summary>Stopped by the player.</summary>
    Paused,
    /// <summary>What the building gathers cannot be gathered in this season.</summary>
    OutOfSeason,
    /// <summary>Farm: no field needs sowing or harvesting right now.</summary>
    NoFieldWork,
    /// <summary>School: no technology selected (or everything is researched).</summary>
    NoResearch,
    /// <summary>Healer: nobody is sick.</summary>
    NoPatients,
    /// <summary>The night shift has no wood to spare for light.</summary>
    NoLight,
    /// <summary>Pen: there are no animals in it (С5).</summary>
    NoHerd,
    /// <summary>Pen: the grass around is grazed off.</summary>
    NoGrass,
    /// <summary>Pen: it is winter and there is no hay (С5).</summary>
    NoHay,
    /// <summary>Hay barn: the grass is too wet to mow.</summary>
    TooWet,
    /// <summary>Cart shed: no pair of oxen can go into the yoke (С5).</summary>
    NoOxen,
    /// <summary>Cart shed: nothing big enough to carry.</summary>
    NoLoads,
    /// <summary>The healer lies ill (С6).</summary>
    HealerSick,
    /// <summary>Stockade: nobody is kept there (С7).</summary>
    NoCaptives,
}

/// <summary>Runtime state of a building, kept apart from its immutable placement record.</summary>
public sealed class BuildingState
{
    public const int MinPriority = 1;
    public const int MaxPriority = 5;
    public const int DefaultPriority = 3;

    /// <summary>Non-null while the building is under construction.</summary>
    public ConstructionSite? Site { get; set; }
    /// <summary>Non-null while an upgrade to the next level is being built (the building keeps working).</summary>
    public ConstructionSite? Upgrade { get; set; }
    /// <summary>Non-null while builders repair the finished building (stage R9c); it keeps working.</summary>
    public ConstructionSite? Repair { get; set; }
    /// <summary>1-based upgrade level.</summary>
    public int Level { get; set; } = 1;
    /// <summary>Crop state of a field building.</summary>
    public FieldState? Field { get; set; }
    /// <summary>Non-null for finished storage buildings.</summary>
    public Stockpile? Storage { get; set; }
    /// <summary>Recipe inputs brought by workers (production buildings).</summary>
    public Stockpile? Input { get; set; }
    /// <summary>Products waiting to be carried to storage (production buildings, pens, and houses with a yard).</summary>
    public Stockpile? Output { get; set; }
    public List<SettlerId> Workers { get; } = [];
    public List<SettlerId> Residents { get; } = [];
    public WorkStatus Status { get; set; }
    /// <summary>Settlers last found no way to its entrance (shown to the player).</summary>
    public bool Unreachable { get; set; }
    /// <summary>Hit points; fire and enemies lower them, at 0 the building is destroyed.</summary>
    public double Hp { get; set; }
    /// <summary>Fire intensity 0..1; 0 = not burning.</summary>
    public double Fire { get; set; }
    public bool Burning => Fire > 0;
    /// <summary>Wear 0..1 (stage R9): grows while the building stands; see condition.json.</summary>
    public double Wear { get; set; }
    /// <summary>Soot left by fire 0..1 (stage R9): the strongest fire it has seen since its last repair.</summary>
    public double Scorch { get; set; }
    /// <summary>It burns by night and nobody has noticed yet (С4).</summary>
    public bool FireUnseen { get; set; }
    /// <summary>Tick until which the hearth burns (fuel used at home, stage R8: smoke and glow only); 0 = cold.</summary>
    public long HearthUntil { get; set; }
    /// <summary>Tick until which the night shift has light (С4).</summary>
    public long LightUntil { get; set; }
    /// <summary>It is the light of candles, not of an open fire (Х5).</summary>
    public bool Candlelight { get; set; }
    /// <summary>Soldiers inside a tower.</summary>
    public List<SettlerId> Garrison { get; } = [];
    public double DefenseCooldown { get; set; }
    /// <summary>Those buried at a cemetery, in order (realism stage С2).</summary>
    public List<Grave> Graves { get; } = [];

    // ----- Player settings -----
    /// <summary>1 (lowest) … 5 (highest): workers go to higher priorities first.</summary>
    public int Priority { get; set; } = DefaultPriority;
    /// <summary>How many of the building's job slots may be filled.</summary>
    public int WorkerLimit { get; set; }
    public bool Paused { get; set; }
    /// <summary>A second set of workers comes for the night (С4).</summary>
    public bool NightShift { get; set; }
    /// <summary>A hunter of this lodge takes a great wolf along (Д8).</summary>
    public bool WolfHunt { get; set; }
    /// <summary>Workers stop when the settlement holds this much of the product. Null = no limit.</summary>
    public int? StockLimit { get; set; }
    /// <summary>A farm sows food crops by what the settlement needs, not by <see cref="StockLimit"/>, until the player sets one.</summary>
    public bool AutoLimit { get; set; }
    /// <summary>A pen: how many heads of a kind it keeps (С5); a kind that is not here is kept whole.</summary>
    public SortedDictionary<string, int> Keep { get; } = new(StringComparer.Ordinal);
    /// <summary>A pen: units of dung in its heap (С5).</summary>
    public double Dung { get; set; }
    /// <summary>Arrows stuck in its walls (Д3), and the day they fall out.</summary>
    public int Arrows { get; set; }
    public double ArrowsUntil { get; set; }
    /// <summary>A well: buckets that stand filled by it (Д3), and the day they are poured out.</summary>
    public int Buckets { get; set; }
    public double BucketsUntil { get; set; }
    /// <summary>A well: mud in it, 0..1 (С6); storms wash it in, people clear it out.</summary>
    public double Silt { get; set; }
    /// <summary>A well: its water is known to be foul.</summary>
    public bool Foul { get; set; }
    /// <summary>A well: the name of whoever dug it; null for those of older games.</summary>
    public string? DugBy { get; set; }
    /// <summary>A pen: the leader of its herd wears a bell (С6).</summary>
    public bool LeaderBell { get; set; }
    /// <summary>A trap: the day it last tried to catch a fox, and how many it has caught.</summary>
    public long SprungDay { get; set; } = -1;
    public int Caught { get; set; }
    /// <summary>A house: what its people have left for the animals of the yard (С5).</summary>
    public double Scraps { get; set; }
    /// <summary>Of a pen: its sick animals are killed at once, for their hides only (Х6).</summary>
    public bool CullSick { get; set; }
    /// <summary>Of a house: a cock is heard here, as of this morning.</summary>
    public bool HearsCock { get; set; }
    /// <summary>Its workers plant a new forest where they felled the last tree of a cell (Ф4).</summary>
    public bool Replant { get; set; }
    /// <summary>Whether and how urgently the building is repaired (stage R9c).</summary>
    public RepairPriority RepairPriority { get; set; } = RepairPriority.Normal;

    public bool IsComplete => Site is null;
    /// <summary>The site builders work on: construction, upgrade or repair (never two at once).</summary>
    public ConstructionSite? ActiveSite => Site ?? Upgrade ?? Repair;

    public Stockpile? Buffer(BufferKind kind) => kind switch
    {
        BufferKind.Storage => Storage,
        BufferKind.Input => Input,
        BufferKind.Output => Output,
        _ => null,
    };
}

public sealed record BuildingCompleted(BuildingId Id) : IDomainEvent;
/// <summary>The water of a well went foul; <paramref name="By"/> drank from it last and tells of it.</summary>
public sealed record WellFouled(BuildingId Id, SettlerId? By) : IDomainEvent;
/// <summary>Mud was cleared out; <paramref name="Good"/>: the water was foul and is good again.</summary>
public sealed record WellCleaned(BuildingId Id, SettlerId By, bool Good) : IDomainEvent;
public sealed record BuildingUpgraded(BuildingId Id, int Level) : IDomainEvent;
/// <summary>A repair site opened on a building (stage R9c).</summary>
public sealed record RepairStarted(BuildingId Id) : IDomainEvent;
/// <summary>Builders finished a repair: the building is as new.</summary>
public sealed record BuildingRepaired(BuildingId Id) : IDomainEvent;

/// <summary>Repairing: a repair is under way; it is finished (or switched off) first.</summary>
public enum UpgradeError { None, NotFound, NotFinished, InProgress, MaxLevel, Locked, Repairing }
