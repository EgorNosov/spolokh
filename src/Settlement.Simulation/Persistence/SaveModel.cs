using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Economy;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Persistence;

// Plain data written to save files. Everything is ids, numbers and strings, so the format does not
// depend on the object graph of the running simulation. Change the shape only together with
// SaveFile.FormatVersion and a migration (docs/ARCHITECTURE.md §7).

/// <summary>Short description of a save, readable without unpacking the body (slot lists).</summary>
public sealed record SaveHeader
{
    public int Version { get; init; }
    public ulong Seed { get; init; }
    public long Tick { get; init; }
    public long Day { get; init; }
    public int Population { get; init; }
    public bool Creative { get; init; }
    /// <summary>What the neighbours call the settlement (Ф9); null in older files.</summary>
    public string? Nickname { get; init; }
    /// <summary>When the file was written, as the presentation layer formatted it (not used by the simulation).</summary>
    public string SavedAt { get; init; } = "";
    /// <summary>Lower-case hex SHA-256 of the compressed body.</summary>
    public string Checksum { get; init; } = "";
}

public sealed class SaveModel
{
    public ulong Seed { get; set; }
    public long Tick { get; set; }
    /// <summary>Hash of the soil layer, which the generator makes from the seed and the data and nothing changes later.
    /// A mismatch means the map data changed since the game was saved.</summary>
    public string MapFingerprint { get; set; } = "";
    public WorldData World { get; set; } = new();
}

public sealed class WorldData
{
    public long Day { get; set; }
    public long LastArrivalDay { get; set; }
    // Format 24 (families С3).
    public long LastFamilyDay { get; set; } = -1;
    public long LastSkillDay { get; set; } = -1;
    public bool ForestWarned { get; set; }
    public long LastForestDay { get; set; } = -1;
    public long? CleanWaterFrom { get; set; }
    // Format 45 (quarantine).
    public long? ClosedSince { get; set; }
    public Outbreak? Outbreak { get; set; }
    public List<Clan>? Clans { get; set; }
    public List<MasterRecord>? Masters { get; set; }
    // Format 28 (old age).
    public List<Ancestor>? Ancestors { get; set; }
    public long LastAgeDay { get; set; } = -1;
    // Format 29 (council of elders).
    public bool HasCouncil { get; set; }
    // Format 30 (day and night).
    public bool StoneWarned { get; set; }
    // Format 31 (evenings).
    public EveningFire? EveningFire { get; set; }
    public bool Night { get; set; }
    public string? NightEvent { get; set; }
    public double NightEventAt { get; set; }
    public WeddingDay? Wedding { get; set; }
    public long LastWeddingFeast { get; set; } = -1000;
    public bool Famine { get; set; }
    public bool EatSeed { get; set; }
    public bool ThreatsEnabled { get; set; }
    public CreativeData Creative { get; set; } = new();
    public int NextBuildingId { get; set; }
    public int NextRoadId { get; set; }
    public int NextSettlerId { get; set; }
    public int NextCaravanId { get; set; }
    public int NextEnemyId { get; set; }
    public int NextRaidId { get; set; }
    public int NextSquadId { get; set; }

    public string Terrain { get; set; } = "";
    public string DepositResources { get; set; } = "";
    public string DepositAmounts { get; set; } = "";
    public List<int> ReservedDeposits { get; set; } = [];
    /// <summary>Format 14: planted cells and the day (with its fraction) each is grown.</summary>
    public SortedDictionary<int, double> Saplings { get; set; } = [];
    /// <summary>Cells marked to be forest (format 15).</summary>
    public List<int> Grove { get; set; } = [];
    /// <summary>Ids of the resources, in the order in which <see cref="DepositResources"/> counts them (v34).</summary>
    public List<string> ResourceOrder { get; set; } = [];
    /// <summary>Step of the tutorial (v34).</summary>
    public int? TutorialStep { get; set; }
    /// <summary>Game of the forests (v34); empty in older games: it is reckoned anew.</summary>
    public WildlifeData Wildlife { get; set; } = new();
    public WildlifeData Fish { get; set; } = new();
    /// <summary>Cows, sheep, grass and the wandering herder (v35); empty in older games.</summary>
    public LivestockData Livestock { get; set; } = new();
    public WorgsData Worgs { get; set; } = new();
    public Law.LawState Law { get; set; } = new();

    public List<BuildingData> Buildings { get; set; } = [];
    public List<RoadData> Roads { get; set; } = [];
    /// <summary>Format 43: paths trodden by walking.</summary>
    public TrailData? Trails { get; set; }
    /// <summary>Ruins (stage R9d); missing in older saves.</summary>
    public List<RuinData> Ruins { get; set; } = [];
    public List<SettlerData> Settlers { get; set; } = [];
    /// <summary>Settlers away with embassies (format 13); empty in older saves.</summary>
    public List<SettlerData> Away { get; set; } = [];

    /// <summary>The dead not buried yet (format 21); none in older saves.</summary>
    public List<BodyData> Bodies { get; set; } = [];
    // Format 47 (gear).
    public List<Military.FieldGear> FieldGear { get; set; } = [];
    public List<Military.GearPiece> WornGear { get; set; } = [];
    public int NextFieldGearId { get; set; } = 1;
    public int ArrowsKept { get; set; }
    // Format 48 (captives).
    public List<Military.Captive> Captives { get; set; } = [];
    public List<Military.Trophy> Trophies { get; set; } = [];
    // Format 54 (the warlord).
    public List<Lost> Unreturned { get; set; } = [];
    public List<Military.MonsterHead> Heads { get; set; } = [];
    // Format 55.
    public List<Military.CraftOrder> CraftOrders { get; set; } = [];
    public List<string> Relics { get; set; } = [];
    public Military.Omen? Omen { get; set; }
    public long LastRisenRoll { get; set; } = -1;
    public long RisenRestsUntil { get; set; }
    public Military.Warlord? Warlord { get; set; }
    public List<Military.WarlordBid> WarlordBids { get; set; } = [];
    public long WarlordNotBefore { get; set; }
    // Format 49 (after the battle).
    public List<Military.Fallen> Fallen { get; set; } = [];
    public double Weariness { get; set; }
    public bool IsWeary { get; set; }
    public bool SharesSpoils { get; set; } = true;
    public long? PaidOn { get; set; }

    public ClimateData Climate { get; set; } = new();
    public ResearchData Research { get; set; } = new();
    public StatsData Stats { get; set; } = new();
    public MarketData Market { get; set; } = new();
    public SortedDictionary<string, TradeOrder> TradeOrders { get; set; } = new(StringComparer.Ordinal);
    public List<CaravanData> Caravans { get; set; } = [];
    public long LastCaravanDay { get; set; }
    public TradeRecord? LastTrade { get; set; }

    public List<EnemyData> Enemies { get; set; } = [];
    public List<RaidData> Raids { get; set; } = [];
    public List<SquadData> Squads { get; set; } = [];
    public List<LogEntry> EventLog { get; set; } = [];
    public SortedDictionary<string, long> EventLastDay { get; set; } = new(StringComparer.Ordinal);
    public long LastThreatDay { get; set; }
    public List<string> ForcedEvents { get; set; } = [];
    public long LastEventRollDay { get; set; }
    /// <summary>Race of the founders (format 3; migration fills it in from the first settler).</summary>
    public string PlayerRace { get; set; } = "";
    /// <summary>Level of difficulty (format 10; empty in older files: the default one).</summary>
    public string Difficulty { get; set; } = "";
    /// <summary>Factions, requests and offers (format 2; null in files migrated from format 1).</summary>
    public Diplomacy.DiplomacyState? Diplomacy { get; set; }
}

public sealed class CreativeData
{
    public bool Enabled { get; set; }
    public bool InfiniteResources { get; set; }
    public int? Season { get; set; }
    public int? Weather { get; set; }
    public double? Snow { get; set; }
    public Settlement.Core.Defs.DayPhase? TimeOfDay { get; set; }
    // Format 8 (redesign R10).
    public double? Intensity { get; set; }
    public double? Wind { get; set; }
    public double? WindAngle { get; set; }
}

public sealed class SiteData
{
    public SortedDictionary<string, int> Required { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Delivered { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Incoming { get; set; } = new(StringComparer.Ordinal);
    public double WorkRequired { get; set; }
    public double WorkDone { get; set; }
}

public sealed class StockData
{
    public int Capacity { get; set; }
    public SortedDictionary<string, int> Amounts { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> ReservedOut { get; set; } = new(StringComparer.Ordinal);
    public int ReservedIn { get; set; }
    public SortedDictionary<string, double> Spoiling { get; set; } = new(StringComparer.Ordinal);
}

public sealed class FieldData
{
    public string Crop { get; set; } = "";
    public string? Growing { get; set; }
    public FieldStage Stage { get; set; }
    public double Growth { get; set; }
    public double Health { get; set; }
    public int Remaining { get; set; }
    public bool Claimed { get; set; }
    public double Fertility { get; set; }
    public double AreaM2 { get; set; }
    public double Soil { get; set; } = 1;
    public string? LastCrop { get; set; }
    public double Sown { get; set; } = 1;
    public bool Resting { get; set; }
}

public sealed class BuildingData
{
    public int Id { get; set; }
    public string Def { get; set; } = "";
    public Vec2 Position { get; set; }
    public double Rotation { get; set; }
    public SiteData? Site { get; set; }
    public SiteData? Upgrade { get; set; }
    public SiteData? Repair { get; set; }
    public int Level { get; set; }
    public FieldData? Field { get; set; }
    public StockData? Storage { get; set; }
    public StockData? Input { get; set; }
    public StockData? Output { get; set; }
    public List<int> Workers { get; set; } = [];
    public List<int> Residents { get; set; } = [];
    public List<int> Garrison { get; set; } = [];
    /// <summary>Format 21: who lies at a cemetery.</summary>
    public List<Grave>? Graves { get; set; }
    public World.WorkStatus Status { get; set; }
    public bool Unreachable { get; set; }
    public double Hp { get; set; }
    public double Fire { get; set; }
    public long HearthUntil { get; set; }
    public double Wear { get; set; }
    public double Scorch { get; set; }
    public bool FireUnseen { get; set; }
    public double DefenseCooldown { get; set; }
    public int Priority { get; set; }
    public int WorkerLimit { get; set; }
    public bool Paused { get; set; }
    public int? StockLimit { get; set; }
    /// <summary>Since v9: the farm reckons its own limit.</summary>
    public bool AutoLimit { get; set; }
    /// <summary>Format 37: heads of a kind a pen keeps.</summary>
    public SortedDictionary<string, int>? Keep { get; set; }
    public double Dung { get; set; }
    /// <summary>Format 42: mud in a well, whether people know of it, and who dug it.</summary>
    public double Silt { get; set; }
    public int Arrows { get; set; }
    public double ArrowsUntil { get; set; }
    public int Buckets { get; set; }
    public double BucketsUntil { get; set; }
    public bool Foul { get; set; }
    public string? DugBy { get; set; }
    public bool Replant { get; set; }
    public bool NightShift { get; set; }
    public bool WolfHunt { get; set; }
    public long LightUntil { get; set; }
    public bool Candlelight { get; set; }
    public double Scraps { get; set; }
    public bool CullSick { get; set; }
    public bool HearsCock { get; set; }
    // Format 44.
    public bool LeaderBell { get; set; }
    public long SprungDay { get; set; } = -1;
    public int Caught { get; set; }
    /// <summary>Missing in saves before stage R9c: normal.</summary>
    public Buildings.RepairPriority RepairPriority { get; set; } = Buildings.RepairPriority.Normal;
}

public sealed class RuinData
{
    public int Id { get; set; }
    public string Def { get; set; } = "";
    public int Level { get; set; }
    public Vec2 Position { get; set; }
    public double Rotation { get; set; }
    public long Day { get; set; }
    public string Cause { get; set; } = "";
    public SiteData? Clearing { get; set; }
}

/// <summary>Format 43: trodden ground, three lists side by side.</summary>
public sealed class TrailData
{
    public long Day { get; set; }
    public int[] Cells { get; set; } = [];
    public double[] Wear { get; set; } = [];
    public int[] Stages { get; set; } = [];
}

public sealed class RoadData
{
    public int Id { get; set; }
    public string Def { get; set; } = "";
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
    /// <summary>Stones laid on an unfinished road (format 39); null = it is finished.</summary>
    public int? Laid { get; set; }
    /// <summary>How much used a dirt road is (format 44); null = as good as new.</summary>
    public double? Use { get; set; }
}

public sealed class SoldierData
{
    public string Unit { get; set; } = "";
    public int Squad { get; set; }
    // Format 47 (gear); null = as new.
    public List<Military.GearPiece>? Gear { get; set; }
    // Format 46 (morale).
    public double Spirit { get; set; } = 1;
    public bool Broken { get; set; }
    // Format 49 (wages, veterans).
    public int Unpaid { get; set; }
    public bool Drilled { get; set; }
    public bool OnDuty { get; set; }
    public bool Mounted { get; set; }
    public bool Resting { get; set; }
    public int? GarrisonedIn { get; set; }
    public double Cooldown { get; set; }
    public int? Target { get; set; }
    public double RepathTimer { get; set; }
    public Vec2 PathGoal { get; set; }
}

public sealed class SettlerData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Race { get; set; } = "";
    /// <summary>Visual appearance type; null in saves before format 4 (derived from the seed on load).</summary>
    public Appearance? Appearance { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public int? Home { get; set; }
    public int? Workplace { get; set; }
    public string? CargoResource { get; set; }
    public int CargoAmount { get; set; }
    public List<TaskStep> Plan { get; set; } = [];
    public int StepIndex { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public double Timer { get; set; }
    public bool StepStarted { get; set; }
    public SettlerActivity Activity { get; set; }
    public List<Reservation> Reservations { get; set; } = [];
    public double[] Needs { get; set; } = [];
    public double Health { get; set; }
    public double Mood { get; set; }
    public double Efficiency { get; set; }
    public double ToolLife { get; set; }
    public SoldierData? Soldier { get; set; }
    public string? Disease { get; set; }
    public double DiseaseLeft { get; set; }
    public SicknessCause? SickFrom { get; set; }
    public int? SickBy { get; set; }
    public Dictionary<string, double>? Immune { get; set; }
    public int? DrankAt { get; set; }
    public double DrankWhen { get; set; }
    /// <summary>Format 42: washed; the game day until which it tells.</summary>
    public double CleanUntil { get; set; }
    // Healing (format 44).
    public double CareLeft { get; set; }
    public bool CareHerbs { get; set; }
    public double CareQuality { get; set; }
    public bool Cared { get; set; }
    public double SoupLeft { get; set; }
    public bool FurHat { get; set; }
    // Format 45.
    public int? Ward { get; set; }
    public int SickServed { get; set; }
    public bool Hiding { get; set; }
    public string? HarmCause { get; set; }
    public int? Embassy { get; set; }
    // Format 14 (factions Ф4).
    public int Journeys { get; set; }
    public bool Herbalist { get; set; }
    // Format 15 (factions Ф5).
    public string? Craft { get; set; }
    public int? Spouse { get; set; }
    // Format 21 (realism С2).
    public Wound? Wound { get; set; }
    public bool Lame { get; set; }
    public string? Scar { get; set; }
    public double Grief { get; set; }
    public int? GriefFor { get; set; }
    // Format 22 (ideas after С2).
    public int? Carrier { get; set; }
    public long? MemorialDay { get; set; }
    /// <summary>Format 37: warm clothes.</summary>
    public string? Wears { get; set; }
    // Format 23 (realism С3): null in older games, see Snapshot.
    public Sex? Sex { get; set; }
    public double? Born { get; set; }
    // Format 24 (families).
    public int? Mother { get; set; }
    public int? Father { get; set; }
    public int? Betrothed { get; set; }
    public long WeddingDay { get; set; }
    public double? DueAt { get; set; }
    public int? ExpectsFrom { get; set; }
    public double? LastBirthAt { get; set; }
    public double LyingInUntil { get; set; }
    public bool Nursed { get; set; }
    public string? Namesake { get; set; }
    public long? CelebratedDay { get; set; }
    // Format 25 (childhood).
    public int? Guardian { get; set; }
    public double NextChoreAt { get; set; }
    // Format 26 (trades).
    public SortedDictionary<string, double>? Skills { get; set; }
    public SortedDictionary<string, int>? Deeds { get; set; }
    public double SecretWork { get; set; }
    public int? Teacher { get; set; }
    public double NextLessonAt { get; set; }
    public int? Clan { get; set; }
    // Format 28 (old age).
    public double? FadesUntil { get; set; }
    // Format 29 (farewells and what the old leave).
    public List<int>? Farewells { get; set; }
    public Heirloom? Heirloom { get; set; }
    // Format 49 (after the battle).
    public int Battles { get; set; }
    public Military.GearPiece? Arms { get; set; }
    public double SpoilsUntil { get; set; }
    public int? SeenOff { get; set; }
    // Format 51 (charms).
    public Charm? Charm { get; set; }
    public string? Keepsake { get; set; }
    // Format 30 (sleep).
    public bool NightShift { get; set; }
    public double Rest { get; set; } = 1;
    public double BadDreamsUntil { get; set; }
    // Format 31 (evenings).
    public EveningKind? Evening { get; set; }
    public double EveningAt { get; set; }
    public long? TavernDay { get; set; }
    public Nickname? Nickname { get; set; }
    public double Temper { get; set; } = 0.65;
}

public sealed class BodyData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Race { get; set; } = "";
    public Appearance Appearance { get; set; }
    public int? Age { get; set; }
    public Vec2 Position { get; set; }
    public double DiedAt { get; set; }
    public string Cause { get; set; } = "";
    public int? Bearer { get; set; }
    public bool Carried { get; set; }
    // Format 55.
    public int? Home { get; set; }
    public bool Warlord { get; set; }
    public bool Warned { get; set; }
    public bool Still { get; set; }
    public bool Walked { get; set; }
}

public sealed class ClimateData
{
    public int Season { get; set; }
    public int Weather { get; set; }
    public long WeatherDay { get; set; }
    // Format 5 (redesign R7): snow and ice. Null in older saves: the loader replays the climate.
    public long? CoverDay { get; set; }
    public double? SnowBefore { get; set; }
    public double? Snow { get; set; }
    public double? IceBefore { get; set; }
    public double? Ice { get; set; }
    // Format 8 (redesign R10): weather fronts. Null in older saves: the loader holds the saved
    // weather at its middle strength with a wind from the seed.
    public WeatherSpellData? From { get; set; }
    public WeatherSpellData? To { get; set; }
    public long ChangeStart { get; set; }
    public long ChangeTicks { get; set; } = 1;
    public WeatherSpellData? Next { get; set; }
    public long NextStart { get; set; }
    // Stage R10c; missing (0) in earlier format 8 saves: the ground follows within a second.
    public double Wet { get; set; }
    public int SnowStage { get; set; }
    public Settlement.Simulation.Climate.IceState IceState { get; set; }
}

public sealed class WeatherSpellData
{
    public int Weather { get; set; }
    public double Intensity { get; set; }
    public double WindAngle { get; set; }
    public double Wind { get; set; }
}

public sealed class ResearchData
{
    public string? Current { get; set; }
    public SortedDictionary<string, double> Progress { get; set; } = new(StringComparer.Ordinal);
    public List<string> Done { get; set; } = [];
}

public sealed class StatsData
{
    public SortedDictionary<string, int> ProducedToday { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> ConsumedToday { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> ProducedTotal { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> ConsumedTotal { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> SpoiledToday { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> SpoiledTotal { get; set; } = new(StringComparer.Ordinal);
    public int ArrivalsToday { get; set; }
    public int DeathsToday { get; set; }
    public int TotalArrivals { get; set; }
    public int TotalDeaths { get; set; }
    public int TotalBirths { get; set; }
    public List<DayData> History { get; set; } = [];
}

public sealed class DayData
{
    public long Day { get; set; }
    public SortedDictionary<string, int> Produced { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Consumed { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Spoiled { get; set; } = new(StringComparer.Ordinal);
    public int Population { get; set; }
    public int Arrivals { get; set; }
    public int Deaths { get; set; }
    public double AverageMood { get; set; }
    public double AverageHealth { get; set; }
    public double FoodStock { get; set; }
    /// <summary>Missing in saves made before stage R12c: that day's stock is not known.</summary>
    public SortedDictionary<string, int> Stock { get; set; } = new(StringComparer.Ordinal);

    public static DayData From(DayRecord r) => new()
    {
        Day = r.Day,
        Produced = new(r.Produced.ToDictionary(), StringComparer.Ordinal),
        Consumed = new(r.Consumed.ToDictionary(), StringComparer.Ordinal),
        Spoiled = new(r.Spoiled.ToDictionary(), StringComparer.Ordinal),
        Population = r.Population,
        Arrivals = r.Arrivals,
        Deaths = r.Deaths,
        AverageMood = r.AverageMood,
        AverageHealth = r.AverageHealth,
        FoodStock = r.FoodStock,
        Stock = new(r.Stock.ToDictionary(), StringComparer.Ordinal),
    };

    public DayRecord ToRecord() => new()
    {
        Day = Day,
        Produced = new SortedDictionary<string, int>(Produced, StringComparer.Ordinal),
        Consumed = new SortedDictionary<string, int>(Consumed, StringComparer.Ordinal),
        Spoiled = new SortedDictionary<string, int>(Spoiled, StringComparer.Ordinal),
        Population = Population,
        Arrivals = Arrivals,
        Deaths = Deaths,
        AverageMood = AverageMood,
        AverageHealth = AverageHealth,
        FoodStock = FoodStock,
        Stock = new SortedDictionary<string, int>(Stock, StringComparer.Ordinal),
    };
}

public sealed class MarketData
{
    public SortedDictionary<string, double> SellFactor { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, double> BuyFactor { get; set; } = new(StringComparer.Ordinal);
    public double CoinBalance { get; set; }
    public long LastRecoveryDay { get; set; }
}

public sealed class CaravanData
{
    public int Id { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public Vec2 Exit { get; set; }
    public int Post { get; set; }
    public CaravanPhase Phase { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public double Timer { get; set; }
    public SortedDictionary<string, int> Goods { get; set; } = new(StringComparer.Ordinal);
    public string? Faction { get; set; }
}

public sealed class EnemyData
{
    public int Id { get; set; }
    public string Def { get; set; } = "";
    public int Raid { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public double Hp { get; set; }
    public double Cooldown { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public Vec2 PathGoal { get; set; }
    public double RepathTimer { get; set; }
    public bool Leaving { get; set; }
    public double Spirit { get; set; } = 1; // format 46
    public bool Torched { get; set; } // format 52
    public double Stealing { get; set; }
    public string? LootResource { get; set; }
    public int LootAmount { get; set; }
    public int? Driving { get; set; }
    public int? Holding { get; set; } // format 55, as the next
    public List<int> Visited { get; set; } = [];
    public int? TargetAnimal { get; set; }
    public int? TargetSettler { get; set; }
    public int? TargetBuilding { get; set; }
}

public sealed class RaidData
{
    public int Id { get; set; }
    public string EventId { get; set; } = "";
    public string Enemy { get; set; } = "";
    public Vec2 Exit { get; set; }
    public double StartSeconds { get; set; }
    public List<int> Members { get; set; } = [];
    public RaidPhase Phase { get; set; }
    public int Killed { get; set; }
    public int InitialCount { get; set; }
    public SortedDictionary<string, int> Stolen { get; set; } = new(StringComparer.Ordinal);
    public string? Faction { get; set; }
    public bool Unseen { get; set; }
    public SortedDictionary<string, int> Driven { get; set; } = new(StringComparer.Ordinal);
    public double Fed { get; set; }
    // Format 47.
    public bool DuelAsked { get; set; }
    public List<int> Fighters { get; set; } = [];
    public Military.Duel? Duel { get; set; }
    public int Captured { get; set; } // format 48
    // Format 52.
    public double InitialHp { get; set; }
    public bool Led { get; set; }
    public string? Warlord { get; set; }
    public BodyData? Risen { get; set; } // format 55
}

public sealed class SquadData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Home { get; set; }
    public List<int> Members { get; set; } = [];
    public SquadOrder Order { get; set; } = SquadOrder.None;
    public bool Levy { get; set; }
    public bool Routed { get; set; } // format 46
    // Format 47.
    public bool Banner { get; set; }
    public int? Bearer { get; set; }
    public Vec2 BannerAt { get; set; }
    // Format 51 (leaders).
    public int? Leader { get; set; }
    public bool ArmourOrdered { get; set; }
    // Format 52 (in place of ArmourOrdered, which only older saves have).
    public List<string> Orders { get; set; } = [];
}

public sealed class WildlifeData
{
    public int Columns { get; set; }
    public double[] Stock { get; set; } = [];
    public double[] Room { get; set; } = [];
    public long Day { get; set; } = -1;
}

/// <summary>Great wolves (Д7).</summary>
public sealed class WorgsData
{
    public List<Worgs.Worg> All { get; set; } = [];
    public int NextId { get; set; } = 1;
    public long Day { get; set; } = -1;
    public long GiftYear { get; set; } = -1;
    // Format 59.
    public long SongDay { get; set; } = -1;
    public long HeldDay { get; set; } = -1;
}

public sealed class LivestockData
{
    public List<AnimalData> Animals { get; set; } = [];
    public int NextId { get; set; } = 1;
    public SortedDictionary<int, Pasture> Pastures { get; set; } = [];
    public SortedDictionary<int, TeamData> Teams { get; set; } = [];
    public DroverData? Drover { get; set; }
    public FoxData? Fox { get; set; }
    public long FoxDay { get; set; } = -1;
    public long PupYear { get; set; } = -1;
    public SortedDictionary<int, double> Nibbled { get; set; } = [];
    public List<CockData> Cocks { get; set; } = [];
    public int NextCock { get; set; } = 1;
    public int HayRotted { get; set; }
    public long TolokaDay { get; set; } = -1;
    public double HorsesAte { get; set; }
    public double HorsesHungry { get; set; }
    public long LastDroverYear { get; set; } = -1;
    public bool DroverCalled { get; set; }
    public long LastOutingYear { get; set; } = -1;
    public int Columns { get; set; }
    public double[] Grass { get; set; } = [];
    public double[] Room { get; set; } = [];
    public long Day { get; set; } = -1;
}

public sealed class FoxData
{
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public Vec2 Exit { get; set; }
    public int Prey { get; set; }
    public bool Leaving { get; set; }
    public bool Carries { get; set; }
    public double Timer { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
}

public sealed class CockData
{
    public int Id { get; set; }
    public Vec2 Place { get; set; }
    public int Amount { get; set; }
    public double Dry { get; set; }
    public double Rotten { get; set; }
}

public sealed class AnimalData
{
    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public Sex Sex { get; set; }
    public double Born { get; set; }
    public string? Name { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public int? Pen { get; set; }
    public double StraysSince { get; set; }
    public double Satiety { get; set; }
    public double Health { get; set; }
    public double? Due { get; set; }
    public int Young { get; set; }
    public double MilkUntil { get; set; }
    public double Milk { get; set; }
    public double Fleece { get; set; }
    public bool Ox { get; set; }
    public double Trained { get; set; }
    public long LessonDay { get; set; } = -1;
    public int? Mate { get; set; }
    public double Bond { get; set; }
    public int? Owner { get; set; }
    public bool Retired { get; set; }
    public double Sick { get; set; }
    public double CareLeft { get; set; }
    public double ImmuneUntil { get; set; }
    public int? DrivenBy { get; set; }
    public int? Rooting { get; set; }
    public AnimalActivity Activity { get; set; }
    public double Timer { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
}

public sealed class TeamData
{
    public int Left { get; set; }
    public int Right { get; set; }
    public bool Cart { get; set; }
    public Vec2 Oxen { get; set; }
    public Vec2 PreviousOxen { get; set; }
    public Vec2 Rig { get; set; }
    public Vec2 PreviousRig { get; set; }
    public int Dung { get; set; }
    public double Idle { get; set; }
}

public sealed class DroverData
{
    public Vec2 Position { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public Vec2 Exit { get; set; }
    public DroverPhase Phase { get; set; }
    public double LeavesAt { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public List<OfferData> Offers { get; set; } = [];
}

public sealed class OfferData
{
    public AnimalData Animal { get; set; } = new();
    public int Coins { get; set; }
    public int Grain { get; set; }
}
