namespace Settlement.Core.Defs;

// Plain data loaded from data/defs/*.json. Only fields that are actually used by the
// implemented stages are defined; later stages extend these records.

public sealed record TerrainDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Hex colour "#RRGGBB" used by the placeholder renderer.</summary>
    public string Color { get; init; } = "#000000";
    public bool Buildable { get; init; }
    public bool Water { get; init; }
    public bool Walkable { get; init; } = true;
    /// <summary>Walking cost multiplier (1 = plain ground; higher is slower).</summary>
    public double MoveCost { get; init; } = 1;
    /// <summary>How well crops grow on this terrain (0 = not at all, 1 = best).</summary>
    public double Fertility { get; init; }
    /// <summary>Damage taken by someone standing here is multiplied by this (forest gives cover).</summary>
    public double Cover { get; init; } = 1;
    /// <summary>Still water: thick ice on it can be walked on (stage R10c, climate.json "ground").</summary>
    public bool Freezes { get; init; }
}

public sealed record ResourceCategoryDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
}

public sealed record ResourceDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    public string Color { get; init; } = "#ffffff";
    /// <summary>How much one unit restores of each need when consumed (e.g. food: 0.5).</summary>
    public Dictionary<string, double> Needs { get; init; } = new();
    /// <summary>Base trade value in the currency resource (0 = merchants do not trade it).</summary>
    public double Price { get; init; }
    /// <summary>Days a home's hearth burns after one unit is used there (fuel; 0 = not burnt).</summary>
    public double BurnDays { get; init; }
    /// <summary>Share of the stock that goes bad per day in an ordinary storehouse (stage С1; 0 = it keeps).</summary>
    public double SpoilPerDay { get; init; }
    /// <summary>Takes too much room for a common store: only buildings that name it in <see cref="BuildingDef.Stores"/> hold it.</summary>
    public bool Bulky { get; init; }
    /// <summary>Clothes: how fast the needs of whoever wears them run down (0.6 = by so much slower; stage С5).</summary>
    public Dictionary<string, double> Slows { get; init; } = new();
}

/// <summary>How the settlement keeps goods that spoil (resources.json, stage С1).</summary>
public sealed record StoringSettings
{
    /// <summary>Goods losing at least this share per day are kept in cellars first and eaten first.</summary>
    public double QuickSpoil { get; init; } = 0.03;
    /// <summary>The loss of a day is told when it is at least this share of what the people eat a day.</summary>
    public double TellShare { get; init; } = 0.15;
}

/// <summary>How fields tire and recover (crops.json, stage С1).</summary>
public sealed record SoilSettings
{
    /// <summary>The least strength of worn out soil (share of the full harvest).</summary>
    public double Floor { get; init; } = 0.4;
    /// <summary>Exhaustion after a crop other than the one before it.</summary>
    public double OtherCropFactor { get; init; } = 0.5;
    /// <summary>Strength regained per day without a crop.</summary>
    public double RecoverPerDay { get; init; }
    /// <summary>How much faster a field recovers that the player lets rest.</summary>
    public double RestFactor { get; init; } = 2;
    /// <summary>Harvest of a field sown without seed, with what is gathered from wild ears (share of the full one).</summary>
    public double WildSowing { get; init; } = 0.4;
    /// <summary>Seed for so many fields is kept in a farming settlement before its first harvest, however few it has yet.</summary>
    public int FirstFields { get; init; } = 8;
    /// <summary>Strength below which the interface warns.</summary>
    public double TiredBelow { get; init; } = 0.7;
}

public sealed record BuildingCategoryDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
}

public sealed record HarvestDef
{
    public string Resource { get; init; } = "";
    /// <summary>Workers look for deposits within this distance of the building (metres).</summary>
    public double Radius { get; init; }
    /// <summary>Game seconds of work per trip.</summary>
    public double WorkTime { get; init; }
    public int AmountPerTrip { get; init; }
    /// <summary>Mows the meadows for hay instead of working deposits (stage С5).</summary>
    public bool Mowing { get; init; }
    /// <summary>Hunts the game of the forests instead of working deposits.</summary>
    public bool Hunting { get; init; }
    /// <summary>Fishes from the banks instead of working deposits (stage С5).</summary>
    public bool Fishing { get; init; }
}

public sealed record BuildingDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    /// <summary>Footprint size along local X, metres.</summary>
    public double Width { get; init; }
    /// <summary>Footprint size along local Y, metres. The entrance is on the +Y side.</summary>
    public double Depth { get; init; }
    /// <summary>What it is for, in a sentence or two for the player.</summary>
    public string About { get; init; } = "";
    public string Color { get; init; } = "#888888";
    /// <summary>Short text drawn on the placeholder shape.</summary>
    public string Label { get; init; } = "";
    /// <summary>Materials that must be delivered to the site before construction work starts.</summary>
    public Dictionary<string, int> Cost { get; init; } = new();
    /// <summary>Builder-seconds of work after all materials are delivered.</summary>
    public double BuildWork { get; init; }
    public int Workers { get; init; }
    /// <summary>A workshop that may work by night too (С4), with as many people more.</summary>
    public bool NightShift { get; init; }
    public int StorageCapacity { get; init; }
    /// <summary>The store takes food only (stage С1).</summary>
    public bool FoodOnly { get; init; }
    /// <summary>The store takes these and nothing else (hay, stage С5); empty = whatever is not bulky.</summary>
    public List<string> Stores { get; init; } = [];
    /// <summary>How fast food goes bad in it (1 = as in a storehouse, less = slower).</summary>
    public double SpoilFactor { get; init; } = 1;
    public int Beds { get; init; }
    public HarvestDef? Harvest { get; init; }
    /// <summary>Workers cannot work here without tools (otherwise tools only speed them up).</summary>
    public bool ToolsRequired { get; init; }
    /// <summary>Default cap on the settlement stock of what this building makes; workers stop at it. Null = none.</summary>
    public int? StockLimit { get; init; }
    /// <summary>
    /// Farms: food crops are limited by what the settlement needs until next year's harvest instead
    /// of <see cref="StockLimit"/>, until the player sets a limit.
    /// </summary>
    public bool AutoLimit { get; init; }
    /// <summary>
    /// Workshops with <see cref="AutoLimit"/>: they make food for so many days of the people's need
    /// (stage С1), so that it does not go bad waiting.
    /// </summary>
    public double AutoDays { get; init; }
    /// <summary>Needs restored by visiting the building (need id → amount per visit).</summary>
    public Dictionary<string, double> Services { get; init; } = new();
    /// <summary>Game seconds one visit takes.</summary>
    public double ServiceTime { get; init; }
    /// <summary>A need satisfied for everyone whose home is within <see cref="CoverageRadius"/>.</summary>
    public string? CoverageNeed { get; init; }
    public double CoverageRadius { get; init; }
    /// <summary>Settlers walk across it (fields); it does not block paths.</summary>
    public bool Walkable { get; init; }
    /// <summary>A crop field: farmers of a nearby farm sow and harvest it.</summary>
    public bool Field { get; init; }
    /// <summary>A farm: its workers tend fields within this radius (metres).</summary>
    public FarmingDef? Farming { get; init; }
    /// <summary>A pen for livestock: its worker is a herder (stage С5).</summary>
    public HerdingDef? Herding { get; init; }
    /// <summary>Carters keep a cart here and drive it with a pair of oxen (С5).</summary>
    public bool Carting { get; init; }
    /// <summary>Workers produce research points for the selected technology.</summary>
    public ResearchDef? Research { get; init; }
    /// <summary>Caravans come here to trade.</summary>
    public bool TradePost { get; init; }
    /// <summary>Cannot be built before this technology is researched.</summary>
    public string? RequiresTech { get; init; }
    /// <summary>Upgrades: level 2, 3… (level 1 is the building itself).</summary>
    public List<LevelDef> Levels { get; init; } = [];
    /// <summary>Hit points: enemies and fire destroy the building at 0.</summary>
    public double Hp { get; init; } = 150;
    /// <summary>Can catch fire.</summary>
    public bool Flammable { get; init; } = true;
    /// <summary>Firefighters fetch water here.</summary>
    public bool WaterSource { get; init; }
    /// <summary>A wall segment: placed along a line, blocks everyone; enemies break through it.</summary>
    public bool Wall { get; init; }
    /// <summary>Settlers walk through, enemies cannot.</summary>
    public bool Gate { get; init; }
    /// <summary>A tower that shoots enemies while soldiers garrison it.</summary>
    public DefenseDef? Defense { get; init; }
    /// <summary>Trains soldiers of these units.</summary>
    public BarracksDef? Barracks { get; init; }
    /// <summary>Sick settlers are treated here while a worker is present.</summary>
    public HealingDef? Healing { get; init; }
    /// <summary>Catches foxes (С6).</summary>
    public TrapDef? Trap { get; init; }
    /// <summary>People wash here in the evenings (С6).</summary>
    public BathDef? Bath { get; init; }
    /// <summary>A house for the sick: so many of them lie here, apart from the rest (С6, Б4).</summary>
    public int SickBeds { get; init; }
    /// <summary>A kennel: so many great wolves live here (Д7).</summary>
    public int Kennel { get; init; }
    /// <summary>Only a settlement founded by this race builds it; null = everybody.</summary>
    public string? Race { get; init; }
    /// <summary>A stockade: so many captives are kept here (С7, К3).</summary>
    public int Cells { get; init; }
    /// <summary>A memorial stone with the names of the fallen (С7, К4).</summary>
    public bool Memorial { get; init; }
    /// <summary>A cemetery: how many graves it has room for.</summary>
    public int Graves { get; init; }
    /// <summary>A bell that warns of enemies.</summary>
    public AlarmDef? Alarm { get; init; }
    /// <summary>
    /// Days a finished building takes to wear out completely (stage R9); null = condition.json's
    /// <see cref="ConditionSettings.WearDays"/>, 0 = it never wears (fields).
    /// </summary>
    public double? WearDays { get; init; }
    /// <summary>How much storms harm the building (stage R10c): 1 = normal, 0 = not at all.</summary>
    public double StormFactor { get; init; } = 1;
}

public sealed record FarmingDef
{
    public double Radius { get; init; }
}

public sealed record ResearchDef
{
    public double PointsPerCycle { get; init; }
    public double WorkTime { get; init; }
}

/// <summary>An upgrade level. Null values keep the previous level's value.</summary>
public sealed record LevelDef
{
    public Dictionary<string, int> Cost { get; init; } = new();
    public double BuildWork { get; init; }
    public string? RequiresTech { get; init; }
    public int? Workers { get; init; }
    public int? Beds { get; init; }
    public int? StorageCapacity { get; init; }
    /// <summary>A pen: places for animals, and how many metres of it from the back are a barn (stage С5).</summary>
    public double? Places { get; init; }
    public double? Barn { get; init; }
    /// <summary>Work speed multiplier of this level (1 = level 1).</summary>
    public double WorkSpeed { get; init; } = 1;
}

public sealed record RoadDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double Width { get; init; }
    public double MinLength { get; init; }
    public double MaxLength { get; init; }
    public string Color { get; init; } = "#8b6b45";
    /// <summary>Walking speed multiplier on the road.</summary>
    public double SpeedMultiplier { get; init; } = 1;
    /// <summary>Rain does not turn it to mud.</summary>
    public bool Paved { get; init; }
    /// <summary>Goods a metre of it takes (one kind at most), which people bring and lay; empty = it is free and there at once.</summary>
    public Dictionary<string, double> Cost { get; init; } = [];
    /// <summary>Seconds to lay one unit of them.</summary>
    public double LayTime { get; init; }
}

/// <summary>Paths people tread by walking: how the ground wears and grows over, and what a trodden one is good for.</summary>
public sealed record TrailSettings
{
    /// <summary>Wear (0..1) a step onto a cell adds; 0 = no paths.</summary>
    public double Tread { get; init; }
    /// <summary>How many walkers a cart counts for.</summary>
    public double Cart { get; init; } = 1;
    /// <summary>Wear that grows over in a day at the growth 1 of a season (none in winter).</summary>
    public double Fade { get; init; }
    /// <summary>Wear from which it is a path, and then a road that snow does not cover.</summary>
    public List<double> Stages { get; init; } = [];
    /// <summary>A stage is lost only when the wear is so much below its limit.</summary>
    public double Keep { get; init; }
    /// <summary>Walking speed multiplier of each stage.</summary>
    public List<double> Speed { get; init; } = [];
    /// <summary>How many walkers one beast of a herd counts for on its way out and home.</summary>
    public double Hoof { get; init; }
    /// <summary>What one walk along the whole of a drawn dirt road adds to its use (0..1), and what it loses in a day at the growth 1; without use it grows over and is gone.</summary>
    public double RoadTread { get; init; }
    public double RoadFade { get; init; }
}

public sealed record RaceDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Color { get; init; } = "#e8c39e";
    /// <summary>Whether the player may start with it; its people may still live among the factions, and with the player.</summary>
    public bool Playable { get; init; } = true;
    public double SpeedMultiplier { get; init; } = 1;
    /// <summary>
    /// Work speed multipliers. Keys: a building id (most specific), a building category, or
    /// <c>construction</c> for building sites. Missing = 1.
    /// </summary>
    public Dictionary<string, double> WorkSpeed { get; init; } = [];
    /// <summary>How fast needs run down (need id → multiplier, missing = 1).</summary>
    public Dictionary<string, double> NeedRates { get; init; } = [];
    /// <summary>Hit points and attack of the race's people, civilians and soldiers alike.</summary>
    public double HpMultiplier { get; init; } = 1;
    public double AttackMultiplier { get; init; } = 1;
    /// <summary>How easily its people catch a disease (disease id → multiplier, missing = 1).</summary>
    public Dictionary<string, double> Sickness { get; init; } = [];
    /// <summary>Given names by sex; see <see cref="NamesOf"/>.</summary>
    public List<string> MaleNames { get; init; } = [];
    public List<string> FemaleNames { get; init; } = [];
    public IReadOnlyList<string> NamesOf(Sex sex) => sex == Sex.Male ? MaleNames : FemaleNames;
    /// <summary>
    /// How often each visual appearance type occurs among newborn settlers (key: masculine,
    /// feminine or neutral; missing = <see cref="AppearanceTypes.DefaultWeight"/>). Purely visual:
    /// no game rule reads it.
    /// </summary>
    public Dictionary<string, double> Appearances { get; init; } = [];
}

/// <summary>Sex of a person (С3): rules (names, couples, births) read this, never the looks.</summary>
public enum Sex { Male, Female }

/// <summary>
/// What a person is born with, rolled as a pure hash of the world and the person: it draws nothing from the
/// simulation's random streams, and an old save without the field gets the same value on every load.
/// </summary>
public static class BirthRoll
{
    /// <summary>0..1 for one trait (<paramref name="salt"/>) of settler <paramref name="settlerId"/>.</summary>
    public static double Unit(ulong worldSeed, int settlerId, ulong salt)
    {
        var z = worldSeed ^ salt ^ ((ulong)(uint)settlerId * 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>The sex that goes with an appearance; people of neutral looks are of either.</summary>
    public static Sex SexFor(Appearance appearance, ulong worldSeed, int settlerId) => appearance switch
    {
        Appearance.Masculine => Sex.Male,
        Appearance.Feminine => Sex.Female,
        _ => Unit(worldSeed, settlerId, 0x5E8_0F_B1A7_0001UL) < 0.5 ? Sex.Male : Sex.Female,
    };

    /// <summary>The age (years, with the fraction) somebody who comes as a grown-up has.</summary>
    public static double AgeWithin(IReadOnlyList<int> range, ulong worldSeed, int settlerId) =>
        range[0] + Unit(worldSeed, settlerId, 0xA6E_0F_B1A7_0002UL) * (range[1] + 1 - range[0]);
}

/// <summary>
/// Visual appearance type of a person, kept apart from the name so a renderer never guesses it.
/// Only presentation reads it; no game rule may depend on it.
/// </summary>
public enum Appearance { Masculine, Feminine, Neutral }

public static class AppearanceTypes
{
    public static readonly IReadOnlyList<Appearance> All = [Appearance.Masculine, Appearance.Feminine, Appearance.Neutral];

    public static string Key(Appearance a) => a switch
    {
        Appearance.Masculine => "masculine",
        Appearance.Feminine => "feminine",
        _ => "neutral",
    };

    /// <summary>Weight of a type a race does not list.</summary>
    public static double DefaultWeight(Appearance a) => a == Appearance.Neutral ? 0.15 : 1;

    public static double Weight(RaceDef race, Appearance a) =>
        race.Appearances.TryGetValue(Key(a), out var w) ? w : DefaultWeight(a);

    /// <summary>
    /// The appearance of settler <paramref name="settlerId"/> in a world of <paramref name="worldSeed"/>:
    /// a pure hash, so it draws nothing from the simulation's random streams and an old save
    /// without the field gets the same value a new game would.
    /// </summary>
    public static Appearance For(RaceDef race, ulong worldSeed, int settlerId)
    {
        var total = All.Sum(a => Weight(race, a));
        var roll = BirthRoll.Unit(worldSeed, settlerId, 0xA77E_A2A9_CE5E_77E1UL) * total;
        foreach (var a in All)
        {
            roll -= Weight(race, a);
            if (roll < 0) return a;
        }
        return All.Last(a => Weight(race, a) > 0);
    }
}

public sealed record PopulationSettings
{
    /// <summary>Base walking speed, metres per game second.</summary>
    public double WalkSpeed { get; init; }
    public int CarryCapacity { get; init; }
    /// <summary>While construction sites exist, at least this many settlers stay free for building.</summary>
    public int MinBuilders { get; init; }
    public int MaxBuildersPerSite { get; init; }
    /// <summary>How close (metres) a settler must be to a building entrance to use it.</summary>
    public double InteractDistance { get; init; }
    /// <summary>Game seconds an idle settler waits before looking for work again.</summary>
    public double IdleWait { get; init; }
    /// <summary>Share of construction materials returned when a finished building is demolished.</summary>
    public double DemolishRefund { get; init; }
    /// <summary>Resource that workers equip as tools.</summary>
    public string ToolResource { get; init; } = "";
    /// <summary>Work seconds one tool lasts.</summary>
    public double ToolLifetime { get; init; }
    /// <summary>Work speed bonus with tools in buildings that do not require them (0.5 = +50 %).</summary>
    public double ToolBonus { get; init; }
    /// <summary>Game seconds to eat or use one unit of a consumable.</summary>
    public double ConsumeTime { get; init; }
    /// <summary>
    /// Share of every storage kept free of raw goods (what is neither made in a workshop nor used by
    /// people), so a big harvest cannot stop the mills and bakeries.
    /// </summary>
    public double FinishedGoodsShare { get; init; }
    /// <summary>The same for raw goods that are no food either (wood, stone, ore): kept for harvests and finished goods.</summary>
    public double FoodAndGoodsShare { get; init; }
    /// <summary>Raw goods with a place of their own: the share of every storage other raw goods leave to each.</summary>
    public IReadOnlyDictionary<string, double> KeptShare { get; init; } = new Dictionary<string, double>();
    public LifeSettings Life { get; init; } = new();
    public FamilySettings Family { get; init; } = new() { Enabled = false };
    public ChildhoodSettings Childhood { get; init; } = new() { Enabled = false };
    public OldAgeSettings OldAge { get; init; } = new() { Enabled = false };
    public SleepSettings Sleep { get; init; } = new() { Enabled = false };
    public EveningSettings Evening { get; init; } = new() { Enabled = false };
    public NightWorkSettings NightWork { get; init; } = new() { Enabled = false };
    public List<NicknameDef> Nicknames { get; init; } = [];
    /// <summary>How much of the difference between today's mood and somebody's temper stays in the temper each day.</summary>
    public double TemperPace { get; init; } = 0.1;
}

/// <summary>Old age and its end (realism stage С3). Ages are years of life.</summary>
public sealed record OldAgeSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>The age it begins at, and the age from which it weighs in full.</summary>
    public int From { get; init; } = 55;
    public int Full { get; init; } = 75;
    /// <summary>Speeds at the full weight: of walking, of heavy and of light work.</summary>
    public double WalkSpeed { get; init; } = 1;
    public double HeavyWork { get; init; } = 1;
    public double LightWork { get; init; } = 1;
    /// <summary>How much more pupils learn from an old master.</summary>
    public double Teaching { get; init; } = 1;
    /// <summary>People die of old age between these ages, most often in the middle.</summary>
    public List<int> Lifespan { get; init; } = [60, 82];
    /// <summary>Game days in bed before the end: the warning.</summary>
    public double FadingDays { get; init; } = 3;
    /// <summary>Share of the usual days of mourning: such a death is expected.</summary>
    public double Grief { get; init; } = 1;
    /// <summary>Seconds the family stays to say goodbye, and the share of its mourning that is left then.</summary>
    public double FarewellTime { get; init; } = 10;
    public double FarewellGrief { get; init; } = 1;
    /// <summary>The need clothes are for, and how much better the clothes of the dead must be than the heir's.</summary>
    public string ClothesNeed { get; init; } = "clothing";
    public double ClothesBetter { get; init; } = 0.3;
    /// <summary>So many respected old people make a council (0 = never), which adds to everybody's mood.</summary>
    public int CouncilSize { get; init; }
    public double CouncilMood { get; init; }
    /// <summary>The settlement is ageing when the old are at least, and the children less than, such a share of the people; told again after so many days.</summary>
    public double AgeingShare { get; init; } = 0.25;
    public double ChildrenShare { get; init; } = 0.1;
    public int AgeingWarnDays { get; init; } = 12;
}

/// <summary>The hours between work and bed (population.json, realism stage С4).</summary>
public sealed record EveningSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>Hours of the day (0..1) between which work ends; within them it follows the sunset.</summary>
    public List<double> From { get; init; } = [0.76, 0.82];
    /// <summary>How far people go for company, in metres, and how far children go for a tale.</summary>
    public double Reach { get; init; } = 45;
    public double TaleReach { get; init; } = 30;
    /// <summary>Whoever has had less of the pleasures goes out; the rest go home.</summary>
    public double OutBelow { get; init; } = 0.6;
    /// <summary>By day people leave their work for pleasures only below this.</summary>
    public double DayPleasure { get; init; } = 0.2;
    /// <summary>In the evening people wait with their meal until they are home, unless they are hungrier than this.</summary>
    public double TooHungry { get; init; } = 0.3;
    public int TavernSeats { get; init; } = 12;
    /// <summary>The bonfire: what it burns, how much, how much a person of it is kept for the homes, how many must come, and how often it is chosen before the tavern.</summary>
    public string Fuel { get; init; } = "firewood";
    public int FireWood { get; init; }
    public double FuelKept { get; init; }
    public int FireCompany { get; init; } = 2;
    public int FireEveryDays { get; init; } = 3;
    public List<string> IndoorWeather { get; init; } = [];
    /// <summary>Mood and pleasure of an evening in company by its kind (supper, tavern, fire, tale); the mood lasts so many days.</summary>
    public Dictionary<string, double> Mood { get; init; } = new();
    public Dictionary<string, double> Leisure { get; init; } = new();
    public double LastsDays { get; init; } = 1;
    /// <summary>How much faster a child learns after an evening of tales.</summary>
    public double TaleLearning { get; init; } = 1;
    /// <summary>Seconds between two looks about.</summary>
    public double Look { get; init; } = 2;
}

/// <summary>Sleep and tiredness (population.json, realism stage С4). Rest goes from 0 to 1.</summary>
public sealed record SleepSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>Hours of the day (0..1) between which the village goes to bed and gets up; within them it follows the sun.</summary>
    public List<double> Bed { get; init; } = [0.87, 0.9];
    public List<double> Wake { get; init; } = [0.19, 0.25];
    /// <summary>How much sooner or later than the others somebody may keep these hours.</summary>
    public double Spread { get; init; }
    /// <summary>Rest lost in a day awake and won in a day asleep in a good bed.</summary>
    public double TirePerDay { get; init; } = 0.8;
    public double SleepPerDay { get; init; } = 2;
    /// <summary>What sleep is worth without a bed, in a cold house and with nightmares.</summary>
    public double Rough { get; init; } = 1;
    public double Cold { get; init; } = 1;
    public double Nightmare { get; init; } = 1;
    /// <summary>Rest at which one gets up in the morning, and at which one falls asleep whatever the hour.</summary>
    /// <summary>What sleep is worth to a soldier at the post, and the rest below which they lie down by turns, by day and by night.</summary>
    public double Post { get; init; } = 0.7;
    public double PostTired { get; init; }
    public double PostTiredNight { get; init; }
    /// <summary>How hard somebody with no rest at all strikes.</summary>
    public double TiredFight { get; init; } = 1;
    public double GetsUp { get; init; } = 0.6;
    public double Collapse { get; init; } = 0.03;
    /// <summary>Below it the want of sleep is felt; work speed and mood lost when none is left.</summary>
    public double TiredBelow { get; init; } = 0.35;
    public double TiredWork { get; init; } = 1;
    public double TiredMood { get; init; }
    /// <summary>Work speed of the waking hours: people who sleep do in the day what they used to do around the clock.</summary>
    public double DayPace { get; init; } = 1;
    /// <summary>Food, water or warmth below it wakes one up; before bed people see to it that it lasts the night.</summary>
    public double WakesBelow { get; init; } = 0.1;
    /// <summary>How much slower needs fall in one's sleep (1 when not listed).</summary>
    public Dictionary<string, double> NeedDecay { get; init; } = new();
    /// <summary>Seconds between two looks at whether to get up.</summary>
    public double Nap { get; init; } = 5;
    /// <summary>Chance that a day in hiding gives nightmares, and for how many days.</summary>
    public double NightmareChance { get; init; }
    public double NightmareDays { get; init; }
    /// <summary>Whoever starts the day with less has slept badly; when so many do it is told, again after so many days.</summary>
    public double GoodMorning { get; init; } = 0.7;
    public double WarnShare { get; init; } = 0.3;
    public int WarnDays { get; init; } = 8;
}

/// <summary>Work by the light of a fire (realism stage С4): a second shift in the workshops the player chooses.</summary>
public sealed record NightWorkSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>What gives light: so much of it burns for so many days (a part of one).</summary>
    public string Fuel { get; init; } = "firewood";
    public int Wood { get; init; } = 1;
    public double LightDays { get; init; } = 0.2;
    /// <summary>So much a person stays in the stores for the homes: with less nobody works by night.</summary>
    public double FuelKept { get; init; }
    /// <summary>Work speed compared with the day's.</summary>
    public double WorkSpeed { get; init; } = 1;
    /// <summary>Chance that a worker sets the workshop on fire in a whole day of such work, and how many times greater it is for one who can hardly stand.</summary>
    public double FirePerDay { get; init; }
    public double TiredFire { get; init; } = 1;
    public CandleSettings Candles { get; init; } = new();
}

/// <summary>Candles for the night shift (С5, Х5): taken before the wood when there are any.</summary>
public sealed record CandleSettings
{
    /// <summary>Empty = there are no candles.</summary>
    public string Resource { get; init; } = "";
    /// <summary>So many give light for as long as the wood does.</summary>
    public int Amount { get; init; } = 1;
    public double WorkSpeed { get; init; } = 1;
    /// <summary>The danger of fire against that of an open one.</summary>
    public double Fire { get; init; } = 1;
}

/// <summary>A nickname people may get (population.json); what earns it is told by the id.</summary>
public sealed record NicknameDef
{
    public string Id { get; init; } = "";
    /// <summary>«бо кульгає після рани», after the nickname.</summary>
    public string For { get; init; } = "";
    /// <summary>The number that earns it: an age, journeys, a temper 0..1.</summary>
    public double From { get; init; }
    /// <summary>Chance a day for one whom it suits.</summary>
    public double PerDay { get; init; }
    /// <summary>[man, woman] each.</summary>
    public List<List<string>> Names { get; init; } = [];
}

/// <summary>How people age (realism stage С3).</summary>
public sealed record LifeSettings
{
    /// <summary>Game days in one year of a person's life: much shorter than the year of the seasons, so that generations change within a game.</summary>
    public double DaysPerYear { get; init; } = 6;
    /// <summary>Ages [from, to] of the founders and of those who come to live here.</summary>
    public List<int> NewcomerAge { get; init; } = [18, 42];
    /// <summary>Ages [from, to] of a bride or a groom from a faction.</summary>
    public List<int> KinAge { get; init; } = [17, 24];
    /// <summary>From this age one works, fights and travels; younger ones are children.</summary>
    public int AdultAge { get; init; } = 14;
    /// <summary>Younger children are nursed: always at home or in their mother's arms, they live as she does.</summary>
    public int NursedAge { get; init; } = 3;
    /// <summary>Share of a grown-up's food a newborn needs; it grows evenly to the whole at <see cref="AdultAge"/>.</summary>
    public double NewbornFood { get; init; } = 0.3;
}

/// <summary>Couples, weddings and births (realism stage С3).</summary>
public sealed record FamilySettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>Ages [from, to] at which people look for a match by themselves.</summary>
    public List<int> MatchAge { get; init; } = [17, 48];
    public int MaxAgeGap { get; init; } = 14;
    /// <summary>First game day on which a couple may be promised: people have to get to know each other.</summary>
    public int FromDay { get; init; } = 4;
    /// <summary>Chance a day that an unmarried woman finds a match, if there is one.</summary>
    public double MatchPerDay { get; init; }
    public double MinMood { get; init; } = 0.5;
    /// <summary>Days from the promise to the wedding.</summary>
    public int BetrothalDays { get; init; } = 3;
    /// <summary>Seconds a guest stays at the wedding.</summary>
    public double WeddingTime { get; init; } = 20;
    /// <summary>Mood of those who were at a wedding, and for how many days.</summary>
    public double WeddingMood { get; init; }
    public double WeddingMoodDays { get; init; }
    /// <summary>Season whose weddings the whole settlement celebrates; "" = none.</summary>
    public string FeastSeason { get; init; } = "";
    /// <summary>Food in the stores per person (in days of eating) without which there is no feast.</summary>
    public double FeastFoodDays { get; init; }
    /// <summary>Days between two feasts at least; weddings between them are quiet.</summary>
    public int FeastEveryDays { get; init; } = 6;
    /// <summary>Ages [from, to] at which women bear children.</summary>
    public List<int> BearingAge { get; init; } = [17, 42];
    /// <summary>Chance a day that a couple under one roof expects a child when there is room, food and peace.</summary>
    public double ConceivePerDay { get; init; }
    public double PregnancyDays { get; init; } = 4.5;
    /// <summary>Days after a birth before the next child may be expected.</summary>
    public double RestDays { get; init; }
    /// <summary>Days the mother stays in bed after the birth.</summary>
    public double LyingInDays { get; init; }
    /// <summary>A couple with so many children under <see cref="LifeSettings.AdultAge"/> has no more.</summary>
    public int MaxChildren { get; init; } = 4;
    /// <summary>Chance that a birth kills the mother or the child; with a healer or somebody who knows the herbs, the other one.</summary>
    public double BirthRisk { get; init; }
    public double BirthRiskHelped { get; init; }
    /// <summary>Of the births that go wrong, the share in which it is the mother who dies.</summary>
    public double RiskIsMothers { get; init; } = 0.5;
    /// <summary>Chance to name the child after a dead grandparent or somebody the settlement buried.</summary>
    public double NamesakeChance { get; init; }
    /// <summary>Goods living parents give a newly wed from the stores: the first of these that is there and of use.</summary>
    public List<string> Blessing { get; init; } = [];
}

/// <summary>Children between the cradle and work (realism stage С3): play, small chores, danger, orphans.</summary>
public sealed record ChildhoodSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>Hours of the day [from, to] children are out of doors, 0..1 (0 = midnight).</summary>
    public List<double> OutTime { get; init; } = [0.3, 0.78];
    /// <summary>Weather in which they stay at home.</summary>
    public List<string> IndoorWeather { get; init; } = [];
    /// <summary>They play within so many metres of a door, together with those who live this near.</summary>
    public double PlayRadius { get; init; } = 7;
    public double FriendsWithin { get; init; } = 30;
    /// <summary>Seconds at one spot, and what it gives which need.</summary>
    public double PlayTime { get; init; } = 5;
    public string PlayNeed { get; init; } = "leisure";
    public double PlayValue { get; init; }
    /// <summary>From this age they do small chores, resting this many days after each.</summary>
    public int HelpAge { get; init; } = 8;
    public double ChorePauseDays { get; init; } = 0.1;
    /// <summary>Farthest from home a chore takes them (m).</summary>
    public double ChoreRadius { get; init; } = 30;
    public string Forage { get; init; } = "berries";
    public int ForageAmount { get; init; } = 2;
    public double ForageTime { get; init; } = 6;
    /// <summary>A bucket brought home gives everybody living there so much of this need.</summary>
    public string WaterNeed { get; init; } = "water";
    public double WaterBrought { get; init; }
    /// <summary>In danger they run to whoever looks after them, or to a grown-up, within so many metres.</summary>
    public double RunToCarer { get; init; } = 45;
    /// <summary>Days of mourning an orphan nobody has taken in always has before it.</summary>
    public double LonelyGrief { get; init; }
}

public sealed record StartBuilding
{
    public string Id { get; init; } = "";
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    public double Rotation { get; init; }
}

public sealed record StartSettings
{
    public string Race { get; init; } = "";
    public int Settlers { get; init; }
    public List<StartBuilding> Buildings { get; init; } = [];
    public Dictionary<string, int> Resources { get; init; } = new();
}

public sealed record NoiseSettings
{
    /// <summary>Noise frequency per map cell.</summary>
    public double Scale { get; init; }
    public int Octaves { get; init; }
    public double Persistence { get; init; } = 0.5;
}

public sealed record ElevationLevels
{
    public double DeepWater { get; init; }
    public double Water { get; init; }
    public double Beach { get; init; }
    public double Hills { get; init; }
    public double Mountain { get; init; }
}

public sealed record RiverSettings
{
    public int Count { get; init; }
    public double MinSourceHeight { get; init; }
    public int MaxLength { get; init; }
    public int MinLength { get; init; }
}

/// <summary>Which terrain id each generated band maps to.</summary>
public sealed record TerrainMapping
{
    public string DeepWater { get; init; } = "";
    public string Water { get; init; } = "";
    public string Beach { get; init; } = "";
    public string Grass { get; init; } = "";
    public string Forest { get; init; } = "";
    public string Hills { get; init; } = "";
    public string Mountain { get; init; } = "";
    public string River { get; init; } = "";
    /// <summary>Terrain of wet lowland; empty when the map has no marsh.</summary>
    public string Marsh { get; init; } = "";
}

/// <summary>Wet lowland: plains above the beach but below <see cref="MaxElevation"/> with enough moisture.</summary>
public sealed record MarshSettings
{
    public double MinMoisture { get; init; }
    public double MaxElevation { get; init; }
}

/// <summary>Natural resource placed on cells of one terrain type.</summary>
public sealed record DepositRule
{
    public string Resource { get; init; } = "";
    public string Terrain { get; init; } = "";
    /// <summary>Fraction of matching cells that get a deposit (0..1).</summary>
    public double Chance { get; init; }
    public int Amount { get; init; }
    /// <summary>Terrain the cell turns into when exhausted (e.g. cleared forest → grass). Null keeps it.</summary>
    public string? DepletedTerrain { get; init; }
    /// <summary>Days until a cell planted anew bears the resource again (0 = it cannot be planted), and seconds of work to plant one.</summary>
    public double RegrowDays { get; init; }
    public double PlantTime { get; init; } = 4;
}

public sealed record WorldGenSettings
{
    public int Width { get; init; }
    public int Height { get; init; }
    /// <summary>Size of one internal map cell in metres. The grid is never shown to the player.</summary>
    public double CellSize { get; init; }
    public NoiseSettings Elevation { get; init; } = new();
    public NoiseSettings Moisture { get; init; } = new();
    public ElevationLevels Levels { get; init; } = new();
    public double ForestMoisture { get; init; }
    /// <summary>Null: no marsh.</summary>
    public MarshSettings? Marsh { get; init; }
    public RiverSettings Rivers { get; init; } = new();
    public TerrainMapping Terrain { get; init; } = new();
    /// <summary>The longest side of a grove marked at once, in cells.</summary>
    public int GroveSide { get; init; } = 16;
    /// <summary>The trees in reach lasting fewer days than this are worth a warning (0 = none), reckoned at the pace of the last days.</summary>
    public double ForestWarningDays { get; init; }
    public int ForestPaceDays { get; init; } = 6;
    /// <summary>The same warning for the stone around the quarries.</summary>
    public double StoneWarningDays { get; init; }
    /// <summary>Side of the square area (metres) that must be fully buildable at the start position.</summary>
    public double StartAreaSize { get; init; }
    public List<DepositRule> Deposits { get; init; } = [];
    public WildlifeSettings Wildlife { get; init; } = new();
    /// <summary>The fish of rivers and lakes, reckoned like the game of the forests (stage С5).</summary>
    public WildlifeSettings Fish { get; init; } = new();
}

/// <summary>The game of the forests, in units of meat (stage «Перші кроки»).</summary>
public sealed record WildlifeSettings
{
    /// <summary>Side of the squares in which game is counted, metres.</summary>
    public double Square { get; init; } = 64;
    /// <summary>How much one cell of forest (or water) feeds.</summary>
    public double PerCell { get; init; }
    /// <summary>Growth a day where few live in much room; × the season's growth, so none in winter.</summary>
    public double Growth { get; init; }
    /// <summary>How readily beasts wander from fuller squares to emptier ones beside them, a day.</summary>
    public double Wander { get; init; }
    /// <summary>Hunters leave a square alone when only this share of its game is left.</summary>
    public double Leave { get; init; }
    /// <summary>A hunt takes 1 / share of the game left times as long, but no longer than 1 / this.</summary>
    public double SlowestHunt { get; init; } = 0.4;
    /// <summary>Fish: how many times longer it takes through the ice, and how far from the bank it is caught, metres.</summary>
    public double IceTime { get; init; } = 1;
    public double Reach { get; init; }
}

/// <summary>Everything the definition files contain, before validation.</summary>
public sealed record DefSet
{
    public List<TerrainDef> Terrains { get; init; } = [];
    public List<ResourceCategoryDef> ResourceCategories { get; init; } = [];
    public List<ResourceDef> Resources { get; init; } = [];
    public List<BuildingCategoryDef> Categories { get; init; } = [];
    public List<BuildingDef> Buildings { get; init; } = [];
    public List<RoadDef> Roads { get; init; } = [];
    public TrailSettings Trails { get; init; } = new();
    public List<RaceDef> Races { get; init; } = [];
    public WorldGenSettings WorldGen { get; init; } = new();
    public PopulationSettings Population { get; init; } = new();
    public StartSettings Start { get; init; } = new();
    public List<RecipeDef> Recipes { get; init; } = [];
    public NeedsSettings Needs { get; init; } = new();
    public CalendarSettings Calendar { get; init; } = new();
    public ClimateSettings Climate { get; init; } = new();
    public List<CropDef> Crops { get; init; } = [];
    public TutorialSettings Tutorial { get; init; } = new();
    public LivestockSettings Livestock { get; init; } = new();
    public WorgSettings Worgs { get; init; } = new();
    public LawSettings Law { get; init; } = new();
    public SoilSettings Soil { get; init; } = new();
    public StoringSettings Storing { get; init; } = new();
    public List<TechDef> Techs { get; init; } = [];
    public TradeSettings Trade { get; init; } = new();
    public MilitarySettings Military { get; init; } = new();
    public ThreatSettings Threats { get; init; } = new();
    public CreativeSettings Creative { get; init; } = new();
    public DiplomacySettings Diplomacy { get; init; } = new() { Enabled = false };
    public CombosSettings Combos { get; init; } = new();
    public ConditionSettings Condition { get; init; } = new();
    public DifficultySettings Difficulty { get; init; } = new();
    public SkillsSettings Skills { get; init; } = new();
}

/// <summary>What the family and its men and women are called after a trade.</summary>
public sealed record SkillNames(string Family, string Man, string Woman);

/// <summary>A trade people grow skilled in (skills.json).</summary>
public sealed record SkillDef
{
    public string Id { get; init; } = "";
    /// <summary>Buildings where it is practised.</summary>
    public List<string> Buildings { get; init; } = [];
    /// <summary>Practised on building sites.</summary>
    public bool Construction { get; init; }
    /// <summary>Asks for skilled hands more than for strength: work for the old.</summary>
    public bool Light { get; init; }
    /// <summary>What a man and a woman of the trade are called.</summary>
    public List<string> Master { get; init; } = [];
    /// <summary>Family names: [family, man, woman] each.</summary>
    public List<List<string>> Names { get; init; } = [];
    public IReadOnlyList<SkillNames> NamesOf => [.. Names.Select(n => new SkillNames(n[0], n[1], n[2]))];
    public string Title(Sex sex) => Master[sex == Sex.Male ? 0 : 1];
}

/// <summary>Something people are remembered for: it may give their family a name (skills.json).</summary>
public sealed record DeedDef
{
    public string Id { get; init; } = "";
    /// <summary>«за двох убитих вовків», after the family's name.</summary>
    public string For { get; init; } = "";
    /// <summary>How many times one has to do it.</summary>
    public int Times { get; init; } = 1;
    /// <summary>Great enough to replace a name after a trade.</summary>
    public bool Great { get; init; }
    /// <summary>Enemies whose killing counts.</summary>
    public List<string> Enemies { get; init; } = [];
    public List<List<string>> Names { get; init; } = [];
    public IReadOnlyList<SkillNames> NamesOf => [.. Names.Select(n => new SkillNames(n[0], n[1], n[2]))];
}

/// <summary>Skill in the trades, teaching and family names (realism stage С3). Days are whole game days of work.</summary>
public sealed record SkillsSettings
{
    public double JourneymanDays { get; init; } = 5;
    public double MasterDays { get; init; } = 14;
    public double JourneymanSpeed { get; init; } = 1;
    public double MasterSpeed { get; init; } = 1;
    /// <summary>Learning speed in the same workplace as a master.</summary>
    public double BesideMaster { get; init; } = 1;
    /// <summary>Learning speed of a journeyman while no master of the trade lives here.</summary>
    public double WithoutMaster { get; init; } = 1;
    public int ApprenticeAge { get; init; } = 10;
    public int PupilsPerMaster { get; init; } = 1;
    /// <summary>Seconds of a lesson, days between lessons, and how much of work a lesson is worth.</summary>
    public double LessonTime { get; init; } = 20;
    public double LessonPauseDays { get; init; } = 0.2;
    public double LessonWorth { get; init; } = 1;
    public double RenameAfterDays { get; init; } = 6;
    /// <summary>Generations of masters in a row that make a trade's secret (0 = never), and what it adds to their work.</summary>
    public int SecretGenerations { get; init; }
    public double SecretBonus { get; init; }
    /// <summary>Chance that a newcomer is a journeyman already.</summary>
    public double SkilledNewcomers { get; init; }
    public List<SkillDef> Skills { get; init; } = [];
    public List<DeedDef> Deeds { get; init; } = [];
    public bool Enabled => Skills.Count > 0;
}

/// <summary>How forgiving a new game can be (difficulty.json).</summary>
public sealed record DifficultySettings
{
    /// <summary>The level of a new game unless chosen otherwise, and of saves older than the choice.</summary>
    public string Default { get; init; } = "normal";
    public List<DifficultyDef> Levels { get; init; } = [new DifficultyDef { Id = "normal", Name = "normal" }];
}

/// <summary>One level of difficulty; its numbers are factors on the common rules.</summary>
public sealed record DifficultyDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Goods the founders bring.</summary>
    public double StartGoods { get; init; } = 1;
    /// <summary>Crop yields.</summary>
    public double Harvest { get; init; } = 1;
    /// <summary>Health lost for lack of food.</summary>
    public double Hunger { get; init; } = 1;
    /// <summary>Chance of a random event a day.</summary>
    public double ThreatChance { get; init; } = 1;
    /// <summary>How many come in a raid.</summary>
    public double RaidSize { get; init; } = 1;
    /// <summary>How often people fall sick.</summary>
    public double Sickness { get; init; } = 1;
}

/// <summary>
/// Condition of buildings (condition.json, redesign stage R9): wear with time, damage, decay of a
/// building worn out completely. The simulation alone decides a building's condition from these.
/// </summary>
public sealed record ConditionSettings
{
    /// <summary>Wear (0..1) from which a building is worn.</summary>
    public double WornAt { get; init; } = 0.5;
    /// <summary>A building below this share of its hit points (or burning) is damaged.</summary>
    public double DamagedBelow { get; init; } = 0.6;
    /// <summary>Workers of a damaged building work slower by this share.</summary>
    public double DamagedWorkPenalty { get; init; } = 0.15;
    /// <summary>Days a building takes to wear out completely, unless its definition says otherwise.</summary>
    public double WearDays { get; init; } = 96;
    /// <summary>Share of its hit points a completely worn building loses per day (not while burning).</summary>
    public double DecayPerDay { get; init; } = 0.02;
    /// <summary>
    /// Each building wears up to this share faster or slower than its type (fixed for the building:
    /// from its id and the world seed), so buildings put up together do not wear out on one day.
    /// </summary>
    public double WearSpread { get; init; } = 0.15;
    /// <summary>A storm (a weather's buildingDamage) harms a building 1 + this × its wear times as much (stage R10c).</summary>
    public double StormWearFactor { get; init; } = 3;
    /// <summary>Each day's storm hits each building up to this share harder or softer than the average.</summary>
    public double StormSpread { get; init; } = 0.8;
    /// <summary>Wear from which a repair is called for (stage R9c).</summary>
    public double RepairAtWear { get; init; } = 0.5;
    /// <summary>A building below this share of its hit points calls for a repair.</summary>
    public double RepairBelowHp { get; init; } = 0.9;
    /// <summary>Repair materials: this share × need × the building's cost up to its level (rounded up).</summary>
    public double RepairCostShare { get; init; } = 0.3;
    /// <summary>Repair work: this share × need × the building's build work up to its level.</summary>
    public double RepairWorkShare { get; init; } = 0.3;
    /// <summary>Movement cost multiplier on a ruin's cells (stage R9d), for settlers and enemies alike.</summary>
    public double RuinMoveCost { get; init; } = 2;
    /// <summary>Clearing a ruin: this share × the building's build work up to its level.</summary>
    public double ClearWorkShare { get; init; } = 0.3;
    /// <summary>A cleared ruin gives back this share of the building's cost up to its level (rounded down).</summary>
    public double ClearSalvageShare { get; init; } = 0.25;
    /// <summary>Restoring a ruin: this share of the building's cost up to its level (rounded up).</summary>
    public double RestoreCostShare { get; init; } = 0.5;
    /// <summary>Restoring a ruin: this share of the building's build work up to its level.</summary>
    public double RestoreWorkShare { get; init; } = 0.5;
    /// <summary>
    /// Wear at which the look steps up (stage R9e): the stage is how many of these the building's
    /// wear has reached. The look has a few fixed steps, not a smooth ramp.
    /// </summary>
    public List<double> WearStages { get; init; } = [0.25, 0.5, 0.75];
    /// <summary>Soot (strongest fire since the last repair) at which the soot look steps up.</summary>
    public List<double> SootStages { get; init; } = [0.05, 0.35, 0.7];
}

/// <summary>Creative mode (creative.json, GDD §13).</summary>
public sealed record CreativeSettings
{
    /// <summary>With infinite resources each storable resource is topped up to this amount.</summary>
    public int KeepStock { get; init; } = 200;
    /// <summary>With infinite resources every storage holds at least this much.</summary>
    public int StorageCapacity { get; init; } = 10000;
    /// <summary>Most settlers one population command may add or remove.</summary>
    public int MaxSettlersPerCommand { get; init; } = 20;
    /// <summary>Most units of a resource one command may add or remove.</summary>
    public int MaxResourcePerCommand { get; init; } = 1000;
    /// <summary>Resources the infinite stock leaves alone (e.g. coins).</summary>
    public List<string> NotInfinite { get; init; } = [];
    /// <summary>Snow covers the creative "snow" button steps through (then back to the climate's own).</summary>
    public List<double> SnowSteps { get; init; } = [0, 0.35, 0.7, 1];
    /// <summary>Strengths of the weather its creative button steps through (then back to the spell's own; stage R10f).</summary>
    public List<double> WeatherSteps { get; init; } = [0.3, 0.6, 1];
    /// <summary>Wind strengths the creative button steps through (then back to the weather's own).</summary>
    public List<double> WindSteps { get; init; } = [0, 0.3, 0.6, 1];
    /// <summary>Degrees the creative button turns the wind by.</summary>
    public double WindTurn { get; init; } = 45;
    /// <summary>Share of its hit points the creative "damage" tool takes from a building (stage R9e).</summary>
    public double DamageStep { get; init; } = 0.25;
}

/// <summary>A production recipe: workers turn inputs (from the building's input buffer) into outputs.</summary>
public sealed record RecipeDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Building that runs the recipe (a building may have several).</summary>
    public string Building { get; init; } = "";
    public Dictionary<string, int> Inputs { get; init; } = new();
    public Dictionary<string, int> Outputs { get; init; } = new();
    /// <summary>Worker-seconds per cycle at full efficiency.</summary>
    public double WorkTime { get; init; }
}

public enum NeedKind
{
    /// <summary>Eat/use a resource that has a value for this need (see <see cref="ResourceDef.Needs"/>).</summary>
    Consume,
    /// <summary>Visit a building that offers it as a service.</summary>
    Visit,
    /// <summary>Satisfied while the settler has a home.</summary>
    Home,
    /// <summary>Satisfied while the settler's home is covered by a building (e.g. a watchtower).</summary>
    Coverage,
}

public sealed record NeedDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public NeedKind Kind { get; init; }
    /// <summary>Loss per game day (needs range 0..1). Passive needs also recover at this rate.</summary>
    public double DecayPerDay { get; init; }
    /// <summary>Settlers act on the need when it drops below this value (active needs only).</summary>
    public double SeekBelow { get; init; }
    /// <summary>Share in mood.</summary>
    public double Weight { get; init; } = 1;
    /// <summary>At zero the settler loses health (food, water).</summary>
    public bool Vital { get; init; }
    /// <summary>Vital needs only: health lost per day at zero; null = <see cref="HealthSettings.DamagePerDay"/>.</summary>
    public double? DamagePerDay { get; init; }
    /// <summary>Work speed of a settler whose need is at zero (1 = no worse than the mood makes it).</summary>
    public double LackWorkSpeed { get; init; } = 1;
    /// <summary>Consume needs only: the resource is carried home and used there (firewood).</summary>
    public bool AtHome { get; init; }
}

public sealed record HealthSettings
{
    /// <summary>Health lost per game day while any vital need is at zero.</summary>
    public double DamagePerDay { get; init; }
    /// <summary>Health regained per game day while vital needs are above <see cref="RecoverAbove"/>.</summary>
    public double RecoveryPerDay { get; init; }
    public double RecoverAbove { get; init; }
    /// <summary>People bear want differently: their loss of health varies by up to this share either way.</summary>
    public double DamageSpread { get; init; }
}

public sealed record MoodSettings
{
    /// <summary>Work speed at mood 0; it rises linearly to 1 at mood 1.</summary>
    public double MinEfficiency { get; init; } = 1;
}

public sealed record ImmigrationSettings
{
    public double IntervalDays { get; init; }
    public double MinMood { get; init; }
    public int MaxPerArrival { get; init; }
    /// <summary>Food units (sum of food values) in storage required per current settler.</summary>
    public double MinFoodPerSettler { get; init; }
    /// <summary>
    /// Newcomers look at the food outlook: of the food needed until next year's harvest so much may be
    /// missing × the share of the year during which more can still be sown (none once it is too late).
    /// </summary>
    public double MaxMissingFood { get; init; } = 1;
    /// <summary>Chance that those who come are a family, if there is room for all of it.</summary>
    public double FamilyChance { get; init; }
    /// <summary>Ages of the couple, and how many children it brings: [from, to].</summary>
    public List<int> FamilyAge { get; init; } = [20, 32];
    public List<int> FamilyChildren { get; init; } = [0, 2];
}

/// <summary>How the food outlook (will the food last until next year's harvest?) is reckoned.</summary>
public sealed record OutlookSettings
{
    /// <summary>Days from a ripe field to bread in the stores.</summary>
    public int HarvestDelayDays { get; init; } = 1;
    /// <summary>Share of a full harvest to count on: frost, storms and late sowing take the rest.</summary>
    public double HarvestShare { get; init; } = 1;
    /// <summary>Days over which the gatherers' pace is averaged.</summary>
    public int PaceDays { get; init; } = 4;
    /// <summary>Farms with an automatic limit stop sowing once this many days of food are to spare.</summary>
    public double ReserveDays { get; init; } = 10;
    /// <summary>
    /// Days of food the player is advised to have to spare where thieves, fires and beasts are about:
    /// the outlook itself knows nothing of them. 0 in a game without threats.
    /// </summary>
    public double ThreatReserveDays { get; init; }
    /// <summary>The player is warned this many days before it is too late to sow.</summary>
    public int SowWarningDays { get; init; } = 4;
    /// <summary>The player is warned this many days ahead of a harvest the stores have no room for (and not more often).</summary>
    public int RoomWarningDays { get; init; } = 4;
}

public sealed record NeedsSettings
{
    public List<NeedDef> Needs { get; init; } = [];
    public HealthSettings Health { get; init; } = new();
    public MoodSettings Mood { get; init; } = new();
    public ImmigrationSettings Immigration { get; init; } = new();
    public OutlookSettings Outlook { get; init; } = new();
    /// <summary>Need whose lack means famine (shown to the player).</summary>
    public string FoodNeed { get; init; } = "";
}

public sealed record CalendarSettings
{
    public double SecondsPerDay { get; init; }
    public int DaysPerYear { get; init; }
    /// <summary>Days of economy statistics kept.</summary>
    public int StatsDays { get; init; }
    /// <summary>Time of day (0..1, 0 = midnight, 0.5 = noon) at which the game starts.</summary>
    public double DayStart { get; init; } = 0.3;
}

// ----- Stage 4: climate, farming, technologies, trade -----

/// <summary>A fixed time of day in creative mode.</summary>
public enum DayPhase { Dawn, Day, Dusk, Night }

public sealed record SeasonDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int Days { get; init; }
    /// <summary>Crop growth speed multiplier (0 = nothing grows).</summary>
    public double Growth { get; init; } = 1;
    /// <summary>Share of crop health lost per day (winter kills what is left on the fields).</summary>
    public double CropDamage { get; init; }
    /// <summary>How fast food goes bad in this season (1 = normal, stage С1).</summary>
    public double Spoil { get; init; } = 1;
    /// <summary>Need decay multipliers (e.g. warmth × 2.5 in winter).</summary>
    public Dictionary<string, double> NeedDecay { get; init; } = new();
    /// <summary>Resources that cannot be gathered in this season (berries in winter).</summary>
    public List<string> BlockedHarvest { get; init; } = [];
    /// <summary>Change of the snow cover per day in this season (share of full cover; negative melts).</summary>
    public double Snow { get; init; }
    /// <summary>Change of the ice on still water per day in this season (negative thaws).</summary>
    public double Ice { get; init; }
    /// <summary>Share of the day the sun is up in the middle of this season (sunrise to sunset).</summary>
    public double Daylight { get; init; } = 0.6;
    /// <summary>How fast buildings wear in this season (1 = the normal rate, stage R9).</summary>
    public double Wear { get; init; } = 1;
}

public sealed record WeatherDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Chance of this weather on a day of each season (season id → weight).</summary>
    public Dictionary<string, double> Chance { get; init; } = new();
    public double Growth { get; init; } = 1;
    public double CropDamage { get; init; }
    public Dictionary<string, double> NeedDecay { get; init; } = new();
    /// <summary>Walking speed multiplier.</summary>
    public double WalkSpeed { get; init; } = 1;
    /// <summary>Fire intensity put out per second by the weather (rain).</summary>
    public double FireDamp { get; init; }
    /// <summary>Change of the snow cover on a day of this weather, added to the season's (snowfall +, rain and heat −).</summary>
    public double Snow { get; init; }
    /// <summary>Change of the ice on a day of this weather, added to the season's (frost +).</summary>
    public double Ice { get; init; }
    /// <summary>How fast this weather wets the ground, in full soakings per day (rain +, sun and frost −: it dries).</summary>
    public double Wet { get; init; }
    /// <summary>How strongly it chills those outdoors (stage С6), 1 = a steady rain.</summary>
    public double Chill { get; init; }
    /// <summary>
    /// Stage R10: chance that a day of this weather is followed by another (fronts last for days).
    /// Otherwise the next weather is drawn from the season's chances × <see cref="Next"/>.
    /// </summary>
    public double Persist { get; init; } = 0.5;
    /// <summary>Weights of the weather that follows this one (weather id → multiplier of its season chance; default 1).</summary>
    public Dictionary<string, double> Next { get; init; } = new();
    /// <summary>Strength range [min, max] of a spell (0..1]; the effects above are those at full strength.</summary>
    public List<double> Intensity { get; init; } = [1, 1];
    /// <summary>Wind strength range [min, max] (0..1) of a spell.</summary>
    public List<double> Wind { get; init; } = [0, 0.3];
    /// <summary>
    /// A weather of the morning only (fog): it forms at the start of the day and gives way to the
    /// next weather at this share of the day. Null: it lasts until the front changes.
    /// </summary>
    public double? Until { get; init; }
    /// <summary>
    /// How far one can see (1 = clear; fog and blizzards less): multiplies how far soldiers, enemies
    /// and civilians notice each other and how far towers and archers shoot (stage R10c).
    /// </summary>
    public double Visibility { get; init; } = 1;
    /// <summary>Share of its hit points a new building loses in a day of this weather (condition.json: stormWearFactor, stormSpread).</summary>
    public double BuildingDamage { get; init; }
}

/// <summary>What snow and ice do to walking (stage R10c, climate.json "ground").</summary>
public sealed record GroundCoverSettings
{
    /// <summary>Snow covers (0..1, rising) at which walking off the roads gets harder.</summary>
    public List<double> SnowStages { get; init; } = [];
    /// <summary>Walking cost multiplier off the roads at each of <see cref="SnowStages"/>.</summary>
    public List<double> SnowMoveCost { get; init; } = [];
    /// <summary>Ice (0..1) from which still water can be walked on.</summary>
    public double IceHolds { get; init; } = 0.86;
    /// <summary>Ice that held breaks up below this; between the two it is thin and paths avoid it.</summary>
    public double IceBreaks { get; init; } = 0.78;
    /// <summary>Walking cost on firm ice (1 = plain ground).</summary>
    public double IceMoveCost { get; init; } = 1.3;
    /// <summary>Walking cost on thin ice.</summary>
    public double ThinIceMoveCost { get; init; } = 4;
}

/// <summary>What soaked ground does (stage R10f, climate.json "wet"); half as wet, half the effect.</summary>
public sealed record WetGroundSettings
{
    /// <summary>Crop growth multiplier.</summary>
    public double CropGrowth { get; init; } = 1;
    /// <summary>Fire intensity put out per second.</summary>
    public double FireDamp { get; init; }
    /// <summary>Multiplier of how often a fire jumps to another building.</summary>
    public double FireSpread { get; init; } = 1;
}

/// <summary>How weather fronts change (stage R10, climate.json "fronts").</summary>
public sealed record WeatherFrontSettings
{
    /// <summary>How long a change of weather takes, in days.</summary>
    public double TransitionDays { get; init; } = 0.1;
    /// <summary>A morning weather (fog) forms this fast, in days.</summary>
    public double FormDays { get; init; } = 0.03;
    /// <summary>Earliest and latest share of the day a planned change begins.</summary>
    public List<double> ChangeWindow { get; init; } = [0.05, 0.75];
    /// <summary>How long a change chosen in creative mode takes, in game seconds.</summary>
    public double CreativeTransitionSeconds { get; init; } = 8;
    /// <summary>Direction the wind mostly blows towards, degrees in world coordinates (0 = +X, 90 = +Y).</summary>
    public double PrevailingWind { get; init; } = 30;
    /// <summary>Share of the way a new front's wind turns back towards the prevailing one (0..1).</summary>
    public double WindReturn { get; init; } = 0.3;
    /// <summary>Largest random turn of the wind from one front to the next, degrees.</summary>
    public double WindDrift { get; init; } = 50;
}

public sealed record ClimateSettings
{
    public List<SeasonDef> Seasons { get; init; } = [];
    public List<WeatherDef> Weather { get; init; } = [];
    public WeatherFrontSettings Fronts { get; init; } = new();
    public GroundCoverSettings Ground { get; init; } = new();
    public WetGroundSettings Wet { get; init; } = new();
}

public sealed record CropDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Resource the harvest gives.</summary>
    public string Resource { get; init; } = "";
    /// <summary>Days from sowing to ripe at growth 1.</summary>
    public double GrowDays { get; init; }
    /// <summary>Harvest of a 100 m² field at fertility 1 and full crop health.</summary>
    public double YieldPer100M2 { get; init; }
    /// <summary>Units of its own harvest needed to sow 100 m² (stage С1; 0 = needs no seed).</summary>
    public double SeedPer100M2 { get; init; }
    /// <summary>Strength one harvest takes out of the soil (0..1).</summary>
    public double Exhausts { get; init; }
    /// <summary>Worker-seconds to sow 100 m².</summary>
    public double SowWork { get; init; }
    /// <summary>Worker-seconds to harvest one carried load.</summary>
    public double HarvestWork { get; init; }
    public List<string> SowSeasons { get; init; } = [];
}

public sealed record TechDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Research points needed.</summary>
    public double Cost { get; init; }
    public List<string> Requires { get; init; } = [];
}

public sealed record CaravanGoods
{
    public string Resource { get; init; } = "";
    public int Amount { get; init; }
}

public sealed record TradeSettings
{
    /// <summary>Resource used as money.</summary>
    public string Currency { get; init; } = "";
    public double IntervalDays { get; init; }
    /// <summary>Seasons in which caravans travel.</summary>
    public List<string> Seasons { get; init; } = [];
    /// <summary>Game seconds a caravan stays at the trading post.</summary>
    public double StaySeconds { get; init; }
    public double WalkSpeed { get; init; }
    /// <summary>Most units the caravan buys from the settlement per visit.</summary>
    public int BuyCapacity { get; init; }
    /// <summary>Merchants sell at base price × markup.</summary>
    public double Markup { get; init; } = 1;
    /// <summary>Each unit traded moves that resource's price by this share.</summary>
    public double PriceStep { get; init; }
    /// <summary>Share of the gap to the base price recovered per day.</summary>
    public double PriceRecoveryPerDay { get; init; }
    public double MinPriceFactor { get; init; } = 0.2;
    public double MaxPriceFactor { get; init; } = 3;
    /// <summary>What each caravan brings to sell.</summary>
    public List<CaravanGoods> Goods { get; init; } = [];
}

/// <summary>A bell (ideas after С2): it tolls while an enemy is within sight of it, and whoever hears it hides.</summary>
public sealed record AlarmDef
{
    /// <summary>Enemies this close to the bell set it tolling (fog shortens it).</summary>
    public double Notice { get; init; }
    /// <summary>People this close to the bell hear it.</summary>
    public double Hearing { get; init; }
}

public sealed record DefenseDef
{
    public double Range { get; init; }
    /// <summary>Damage of one shot per garrisoned soldier.</summary>
    public double Damage { get; init; }
    public double Cooldown { get; init; }
    /// <summary>How many soldiers fit inside.</summary>
    public int Garrison { get; init; }
}

public sealed record BarracksDef
{
    public List<string> Units { get; init; } = [];
}

public sealed record BathDef
{
    public string Fuel { get; init; } = "firewood";
    /// <summary>One heating: so much fuel, hot for so many days.</summary>
    public int Wood { get; init; }
    public double HotDays { get; init; }
    /// <summary>It is heated only while the homes have fuel left for so many days of the present season.</summary>
    public double KeptDays { get; init; }
    public int Places { get; init; }
    /// <summary>Game seconds one washes.</summary>
    public double Time { get; init; }
    /// <summary>A well with good water must be this near, metres between the walls.</summary>
    public double WellReach { get; init; }
    /// <summary>For how many days one stays clean.</summary>
    public double LastsDays { get; init; }
    public Dictionary<string, double> Needs { get; init; } = [];
}

public sealed record HealingDef
{
    /// <summary>Game seconds a patient spends being treated.</summary>
    public double TreatTime { get; init; }
    /// <summary>Length of the healer's work cycle.</summary>
    public double WorkTime { get; init; }
    // ----- Herbs (С6, Б3) -----
    public string Herb { get; init; } = "";
    /// <summary>Herbs the hut keeps at hand.</summary>
    public int Shelf { get; init; }
    /// <summary>Metres from the hut herbs are gathered within, seconds a bunch takes where they stand thick, and units in it.</summary>
    public double Radius { get; init; }
    public double GatherTime { get; init; } = 1;
    public int PerTrip { get; init; }
    /// <summary>Gathers until the village has so many for each person.</summary>
    public double PerPerson { get; init; }
    /// <summary>Days one visit works; then the sick one comes again.</summary>
    public double CareDays { get; init; } = 1;
    /// <summary>How much faster a sickness passes and what share of its harm is left, with a unit of herbs and without any.</summary>
    public double Cure { get; init; } = 1;
    public double Harm { get; init; } = 1;
    public double BareCure { get; init; } = 1;
    public double BareHarm { get; init; } = 1;
    /// <summary>How much of that a pupil or another who stands in for an ill healer manages.</summary>
    public double StandIn { get; init; }
    /// <summary>The same for a sick animal: seconds each takes, days it works, speed and harm.</summary>
    public double BeastTime { get; init; } = 1;
    public double BeastDays { get; init; } = 1;
    public double BeastCure { get; init; } = 1;
    public double BeastHarm { get; init; } = 1;
}

/// <summary>A trap for foxes (С6).</summary>
public sealed record TrapDef
{
    /// <summary>Metres from the way of a fox, and the chance a night that it is caught.</summary>
    public double Reach { get; init; }
    public double Chance { get; init; }
}

/// <summary>Hot soup of meat or fish in a warm home (С6): what goes in, what it helps against and how much faster that passes.</summary>
public sealed record SoupSettings
{
    public List<string> Resources { get; init; } = [];
    public List<string> Diseases { get; init; } = [];
    public double Cure { get; init; } = 1;
    /// <summary>Days one bowl helps, seconds it takes.</summary>
    public double Days { get; init; }
    public double Time { get; init; } = 1;
    /// <summary>The need for warmth at least so: otherwise there is no fire to cook on. Eaten when the need for food is below eatsBelow.</summary>
    public double Warm { get; init; }
    public double EatsBelow { get; init; }
}

/// <summary>Combat statistics shared by soldiers and enemies.</summary>
public interface ICombatStats
{
    double Hp { get; }
    double Attack { get; }
    double Defense { get; }
    double Range { get; }
    double Cooldown { get; }
    double Speed { get; }
}

/// <summary>A soldier type trained in barracks (military.json).</summary>
public sealed record UnitDef : ICombatStats
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Letter drawn on the soldier's disc.</summary>
    public string Label { get; init; } = "";
    public double Hp { get; init; }
    public double Attack { get; init; }
    public double Defense { get; init; }
    /// <summary>Metres; melee units have about 1.5.</summary>
    public double Range { get; init; }
    /// <summary>Seconds between attacks.</summary>
    public double Cooldown { get; init; }
    /// <summary>Multiplier of the settlers' walking speed.</summary>
    public double Speed { get; init; } = 1;
    /// <summary>Rides a great wolf (Д7; worgs.json): on foot it is as slow as anybody.</summary>
    public bool Mount { get; init; }
    /// <summary>How easily it loses heart (1 = as a trained footman; more = sooner).</summary>
    public double Fear { get; init; } = 1;
    /// <summary>Coins a season (С7, К4); 0 = serves for nothing.</summary>
    public int Pay { get; init; }
    /// <summary>Taken from storage when a settler is trained, returned when disbanded.</summary>
    public Dictionary<string, int> Equipment { get; init; } = new();
    public string? RequiresTech { get; init; }
    /// <summary>How many times harder it strikes a kind of enemy (Д3; threats.json, "kinds"); a kind that is not here: 1.</summary>
    public Dictionary<string, double> Against { get; init; } = new();
    public ShieldDef? Shield { get; init; }
    /// <summary>Brings home the head of a monster they helped to slay (Д4).</summary>
    public bool TakesHeads { get; init; }
}

/// <summary>A shield big enough for more than one (Д3).</summary>
public sealed record ShieldDef
{
    /// <summary>Share of the harm of an arrow it takes off.</summary>
    public double Arrows { get; init; }
    /// <summary>For everybody within so many metres.</summary>
    public double Radius { get; init; }
    public ShieldWallDef? Wall { get; init; }
}

/// <summary>So many shield-bearers side by side close their shields when archers are about (Д4): hardly an arrow gets through, but they walk slowly.</summary>
public sealed record ShieldWallDef
{
    public int From { get; init; }
    public double Arrows { get; init; }
    public double Speed { get; init; } = 1;
}

/// <summary>Arrows that stick in wooden walls (Д3; military.json, "arrows"). Sticks 0 = none do.</summary>
public sealed record ArrowSettings
{
    public double Sticks { get; init; }
    /// <summary>Metres between the mark and the wall.</summary>
    public double Reach { get; init; }
    /// <summary>In one building.</summary>
    public int Most { get; init; }
    public double Days { get; init; }
    /// <summary>Metres from home children go for them, seconds each takes.</summary>
    public double ReachHome { get; init; }
    public double PullTime { get; init; }
    public string Gives { get; init; } = "";
    /// <summary>So many make one of <see cref="Gives"/>.</summary>
    public int PerOne { get; init; } = 1;
}

/// <summary>What an enemy is (Д3; threats.json, "kinds"): soldiers may be better or worse against it.</summary>
public sealed record EnemyKindDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>The word after "against": "людей".</summary>
    public string Whom { get; init; } = "";
}

/// <summary>The spirit of fighters, 0..1 (stage С7, К1; military.json, "morale"). BreaksBelow 0 = nobody ever runs.</summary>
public sealed record MoraleSettings
{
    public double BreaksBelow { get; init; }
    public double RalliesAt { get; init; } = 0.5;
    /// <summary>Metres within which fighters see what befalls the others.</summary>
    public double Near { get; init; } = 15;
    /// <summary>Lost with the whole of one's health; a blow takes its share.</summary>
    public double Hurt { get; init; }
    public double Fallen { get; init; }
    public double Fled { get; init; }
    /// <summary>The fright is so many times greater when the leader falls or runs.</summary>
    public double LeaderLost { get; init; } = 1;
    /// <summary>Lost a second before enemies twice as strong; at most <see cref="OddsMost"/> times as much.</summary>
    public double Outnumbered { get; init; }
    public double OddsMost { get; init; } = 2;
    /// <summary>Won when a foe near falls or runs.</summary>
    public double Cheer { get; init; }
    public double CalmPerDay { get; init; }
    /// <summary>What hunger, want of sleep (both below <see cref="WeakBelow"/>) and a wound take off the most spirit one can have.</summary>
    public double Hungry { get; init; }
    public double Tired { get; init; }
    public double Wounded { get; init; }
    public double WeakBelow { get; init; } = 0.3;
    /// <summary>Share of every fright that still gets through: with the commander near, by a wall or tower, under the bell.</summary>
    public double Commander { get; init; } = 1;
    public double Walls { get; init; } = 1;
    public double WallReach { get; init; } = 6;
    public double Bell { get; init; } = 1;
    /// <summary>Every deed of <see cref="Deeds"/> takes off so much of a fright, at most <see cref="SeasonedMost"/>.</summary>
    public double Seasoned { get; init; }
    public double SeasonedMost { get; init; }
    public List<string> Deeds { get; init; } = [];
    /// <summary>Speed of those who run.</summary>
    public double RunSpeed { get; init; } = 1;
}

/// <summary>A thing that wears out in fights (stage С7, К2; military.json, "gear").</summary>
public sealed record GearDef
{
    /// <summary>Share of the unit's blow and of its armour left when the thing is of no more use (1 = does not matter).</summary>
    public double Attack { get; init; } = 1;
    public double Defense { get; init; } = 1;
    /// <summary>Wear of a blow given and of a blow taken.</summary>
    public double Strike { get; init; }
    public double Struck { get; init; }
    /// <summary>Material of one mending, how many pieces it serves and seconds it takes.</summary>
    public Dictionary<string, int> Mend { get; init; } = new();
    public int Pieces { get; init; } = 1;
    public double MendTime { get; init; } = 1;
    /// <summary>What it is called and which resource it looks like, when it is no resource itself (made to order, never kept in the stores).</summary>
    public string? Name { get; init; }
    public string? Like { get; init; }
    /// <summary>Points of armour it adds to the unit's own (then "defense" is the share of these left when it is useless), and how much harder its wearer strikes.</summary>
    public double Armour { get; init; }
    public double Power { get; init; } = 1;
    /// <summary>How many times harder its wearer strikes a kind of enemy (Д5).</summary>
    public Dictionary<string, double> Against { get; init; } = new();
}

/// <summary>What sets a squad's leader apart (Д1, Д2; military.json, "leader"): armour and a weapon of their own, and a word to the ranks before a march.</summary>
public sealed record LeaderSettings
{
    public LeaderPiece Armour { get; init; } = new();
    public LeaderPiece Weapon { get; init; } = new();
    public SpeechSettings Speech { get; init; } = new();
    public IEnumerable<LeaderPiece> Pieces => new[] { Armour, Weapon }.Where(p => p.Enabled);
}

public sealed record SpeechSettings
{
    /// <summary>Seconds it takes; 0 = nobody makes any.</summary>
    public double Time { get; init; }
    /// <summary>Share of the spirit missing at a storm that it makes up for.</summary>
    public double Heart { get; init; }
}

/// <summary>A thing for a squad's leader: made to order in one workshop, handed on with the command.</summary>
public sealed record LeaderPiece
{
    /// <summary>Its entry in gear.items.</summary>
    public string Gear { get; init; } = "";
    public string Building { get; init; } = "";
    public Dictionary<string, int> Cost { get; init; } = new();
    public double WorkTime { get; init; } = 1;
    public bool Enabled => Gear.Length > 0;
}

/// <summary>What the family gives a soldier who marches (Д1; military.json, "charm").</summary>
public sealed record CharmSettings
{
    /// <summary>Share of a fright that gets through to who carries it.</summary>
    public double Holds { get; init; } = 1;
    /// <summary>Share of the spirit missing at a storm that it makes up for.</summary>
    public double Heart { get; init; }
    /// <summary>Share of the mourning left to the one it comes back to.</summary>
    public double Grief { get; init; } = 1;
    /// <summary>Metres within which it is handed over; 0 = nobody gives any.</summary>
    public double Reach { get; init; }
}

public sealed record GearSettings
{
    public Dictionary<string, GearDef> Items { get; init; } = new();
    /// <summary>Down to this condition a thing serves as a new one.</summary>
    public double GoodFrom { get; init; } = 1;
    public double MendBelow { get; init; } = 1;
    /// <summary>From here on it goes back among the new ones in the stores; below fitFrom nobody is armed with it.</summary>
    public double AsNewFrom { get; init; } = 1;
    public double FitFrom { get; init; }
    /// <summary>What is left of the condition of a fallen soldier's things; below scrapBelow they are scrap.</summary>
    public double Fallen { get; init; } = 1;
    public double ScrapBelow { get; init; }
    /// <summary>Condition of what enemies leave, and how many times likelier their leader does.</summary>
    public double TrophyFrom { get; init; }
    public double TrophyTo { get; init; } = 1;
    public double ChiefDrops { get; init; } = 1;
    /// <summary>Days things lie on the field before they rust away; those at work go for them after so many.</summary>
    public double FieldDays { get; init; } = 1;
    public double WorkersAfterDays { get; init; }
    /// <summary>Metres around the first thing within which others are taken along, and how many at a time.</summary>
    public double Reach { get; init; } = 1;
    public int PerTrip { get; init; } = 1;
}

/// <summary>The banner of a squad (С7, К2; military.json, "banner").</summary>
public sealed record BannerSettings
{
    public Dictionary<string, int> Cost { get; init; } = new();
    /// <summary>Share of a fright that gets through to those who see it, and what its loss takes from everybody in the squad.</summary>
    public double Holds { get; init; } = 1;
    /// <summary>How much harder those strike who see it.</summary>
    public double Strike { get; init; } = 1;
    public double Lost { get; init; }
    public bool Enabled => Cost.Count > 0;
}

/// <summary>The duel of leaders (С7, К2; military.json, "duel").</summary>
public sealed record DuelSettings
{
    /// <summary>Chance that a leader is of that sort; 0 = there are no duels.</summary>
    public double Chance { get; init; }
    public int BandFrom { get; init; } = 2;
    /// <summary>Metres between the two when the call comes.</summary>
    public double Within { get; init; }
    public double AnswerSeconds { get; init; }
    /// <summary>Fought longer than this, it is a draw.</summary>
    public double FightSeconds { get; init; }
    public double HealthFrom { get; init; }
    /// <summary>The share of health at which one yields.</summary>
    public double YieldsBelow { get; init; }
    /// <summary>A leader fights for his name: his blow is so many times stronger.</summary>
    public double ChiefAttack { get; init; } = 1;
    /// <summary>Nobody knows beforehand quite how good he is: his blow differs by up to so much.</summary>
    public double Luck { get; init; }
    /// <summary>Spirit the band loses when its leader is beaten; ours when the commander is, or did not go; what the victors gain.</summary>
    public double Won { get; init; }
    /// <summary>Chance that the band goes home when its leader is beaten (Д3).</summary>
    public double Withdraws { get; init; }
    public double Lost { get; init; }
    public double Refused { get; init; }
    public double Cheer { get; init; }
    /// <summary>What it is remembered as (skills.json, "deeds").</summary>
    public string Deed { get; init; } = "";
    public bool Enabled => Chance > 0;
}

/// <summary>Enemies who yield (С7, К3; military.json, "captives").</summary>
public sealed record CaptiveSettings
{
    /// <summary>Chance that one is of the sort that yields rather than runs on; the leader beaten in a duel has his own.</summary>
    public double Yields { get; init; }
    public double ChiefYields { get; init; }
    /// <summary>Of those who run: a soldier so near (metres), and hurt below this health or so many times more of ours about.</summary>
    public double Near { get; init; }
    public double Hurt { get; init; }
    public double Surrounded { get; init; } = 2;
    /// <summary>Days one waits to be led away before he gets up and goes; people at work go for him after so many.</summary>
    public double WaitDays { get; init; } = 1;
    public double WorkersAfterDays { get; init; }
    /// <summary>He is brought food below this; below <see cref="Hungry"/> he goes hungry, and at nothing loses so much health a day.</summary>
    public double FeedBelow { get; init; } = 0.6;
    public double Hungry { get; init; } = 0.2;
    public double StarvePerDay { get; init; }
    public double HealPerDay { get; init; }
    public double FeedTime { get; init; } = 1;
    /// <summary>Chance a night to break out, and what it is multiplied by: a warder, a watchman awake, hard labour, hunger, the leader.</summary>
    public double Escape { get; init; }
    public double Warder { get; init; } = 1;
    public double Watchman { get; init; } = 1;
    public double LabourEscape { get; init; } = 1;
    public double HungryEscape { get; init; } = 1;
    public double ChiefEscape { get; init; } = 1;
    /// <summary>Soldiers so near catch one who runs; how fast he is.</summary>
    public double Catch { get; init; }
    public double RunSpeed { get; init; } = 1;
    /// <summary>Coins his people pay, for a leader and for the rest; attitude of his faction to one let go, set to labour or starved.</summary>
    public int Ransom { get; init; }
    public int ChiefRansom { get; init; }
    public double Freed { get; init; }
    public double Worked { get; init; }
    public double Starved { get; init; }
    /// <summary>How many of ours a leader is given back for.</summary>
    public int ChiefWorth { get; init; } = 1;
    /// <summary>Hard labour: what it yields a day.</summary>
    public string LabourResource { get; init; } = "";
    public double LabourPerDay { get; init; }
    /// <summary>After so many days fed and without labour he may ask to stay, with this chance.</summary>
    public double AsksAfterDays { get; init; }
    public double Asks { get; init; }
    /// <summary>Stolen cattle is bought back for this share of the price.</summary>
    public double CattlePrice { get; init; } = 1;
    public bool Enabled => Yields > 0;
}

/// <summary>Banners taken from the enemy (С7, К3; military.json, "trophies").</summary>
public sealed record TrophySettings
{
    /// <summary>A faction's band of so many or more has a banner; 0 = none has.</summary>
    public int BandFrom { get; init; }
    /// <summary>Each in the barracks takes this share off every fright of our soldiers, up to so many of them.</summary>
    public double Holds { get; init; }
    public int Most { get; init; }
    /// <summary>Heads of monsters: each adds so much to everybody's mood, up to so many of them (Д4).</summary>
    public double HeadMood { get; init; }
    public int HeadsMost { get; init; }
    /// <summary>Attitude of the faction to whom its banner is given back.</summary>
    public double Returned { get; init; }
}

/// <summary>Wages of soldiers (С7, К4; military.json, "pay"; how much: "pay" of a unit).</summary>
public sealed record PaySettings
{
    /// <summary>What a season's debt takes off the most spirit one can have, and the most it takes.</summary>
    public double Unpaid { get; init; }
    public double UnpaidMost { get; init; }
    /// <summary>Owed for more seasons than this, one lays the arms down.</summary>
    public int LeavesAfter { get; init; } = 3;
}

/// <summary>The part of a campaign's coins given to those who went (С7, К4; military.json, "spoils").</summary>
public sealed record SpoilsSettings
{
    public double Share { get; init; }
    public double Days { get; init; }
    public double Mood { get; init; }
    /// <summary>Share of a fright that gets through to those who got theirs.</summary>
    public double Holds { get; init; } = 1;
}

/// <summary>The settlement tires of war (С7, К4; military.json, "weariness").</summary>
public sealed record WearinessSettings
{
    /// <summary>Added by one fallen and one captured, divided by the number of people; and by a campaign for every day away.</summary>
    public double Fallen { get; init; }
    public double Captured { get; init; }
    public double AwayPerDay { get; init; }
    public double FadePerDay { get; init; }
    /// <summary>So many times faster with a memorial stone.</summary>
    public double Stone { get; init; } = 1;
    public double Victory { get; init; }
    public double Peace { get; init; }
    /// <summary>Felt from here on; told of from <see cref="TellFrom"/>.</summary>
    public double From { get; init; }
    public double TellFrom { get; init; } = 1;
    /// <summary>What the greatest weariness takes from everybody's mood and from the most spirit of soldiers.</summary>
    public double Mood { get; init; }
    public double Spirit { get; init; }
}

/// <summary>Those who came through many battles (С7, К4; military.json, "veterans").</summary>
public sealed record VeteranSettings
{
    /// <summary>0 = nobody is one.</summary>
    public int Battles { get; init; }
    public double Strike { get; init; } = 1;
    /// <summary>Whoever is trained while a veteran lives here begins as if seasoned by so many deeds.</summary>
    public int Drill { get; init; }
}

/// <summary>Weapons with a name (С7, К4; military.json, "named").</summary>
public sealed record NamedSettings
{
    public List<string> Deeds { get; init; } = [];
    public double Strike { get; init; } = 1;
    public double Wear { get; init; } = 1;
    /// <summary>Share of a fright that gets through to one with a weapon left by the family.</summary>
    public double Heir { get; init; } = 1;
    /// <summary>Names by item.</summary>
    public Dictionary<string, List<string>> Names { get; init; } = new();
}

/// <summary>The one over the whole army, ours and the enemy's (Д4; military.json, "warlord"). No tempers = there are none.</summary>
public sealed record WarlordSettings
{
    public bool Enabled => Tempers.Count > 0;
    /// <summary>From so many squads on the army wants one.</summary>
    public int Squads { get; init; } = 1;
    /// <summary>One of those put forward has come through so many battles, the others through so many.</summary>
    public int Battles { get; init; }
    public int OtherBattles { get; init; }
    public int Bids { get; init; } = 3;
    /// <summary>The panel has room for so many to choose from.</summary>
    public const int MostBids = 4;
    /// <summary>Days of the feast when one is chosen, and days after one is gone before there can be another.</summary>
    public double FeastDays { get; init; }
    public int MourningDays { get; init; }
    /// <summary>The temper works on those within so many metres.</summary>
    public double Near { get; init; }
    /// <summary>So many times tougher and stronger than others of the same training.</summary>
    public double Hp { get; init; } = 1;
    public double Power { get; init; } = 1;
    /// <summary>Spirit everybody loses with a warlord, wherever they stand.</summary>
    public double Lost { get; init; }
    public LeaderPiece Armour { get; init; } = new();
    public LeaderPiece Weapon { get; init; } = new();
    public List<TemperDef> Tempers { get; init; } = [];
    /// <summary>The enemy's: with so many plain warriors or more, in place of the leader of a band (diplomacy.json, "bandLeader").</summary>
    public BandLeaderSettings Enemy { get; init; } = new() { From = 0 };
    /// <summary>A capital held by so many warriors has the warlord of its people in it (Д8).</summary>
    public int HomeFrom { get; init; } = 1;
    public IEnumerable<LeaderPiece> Pieces => new[] { Armour, Weapon }.Where(p => p.Enabled);
}

/// <summary>What a warlord gives to those beside them.</summary>
public sealed record TemperDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>So many times harder they strike.</summary>
    public double Strike { get; init; } = 1;
    /// <summary>The share of the harm that gets through to them, and of a fright.</summary>
    public double Harm { get; init; } = 1;
    public double Holds { get; init; } = 1;
    /// <summary>They advise a march when ours are so many times stronger than the most the enemy may have (Д5).</summary>
    public double Dares { get; init; } = 1;
}

/// <summary>What a workshop makes of the trophy left by a monster (Д5; military.json, "crafts"). Exactly one of goods, gear and relic.</summary>
public sealed record CraftDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string About { get; init; } = "";
    /// <summary>The monster whose trophy goes for it.</summary>
    public string From { get; init; } = "";
    public string Building { get; init; } = "";
    public Dictionary<string, int> Cost { get; init; } = new();
    public double WorkTime { get; init; } = 1;
    public Dictionary<string, int> Goods { get; init; } = new();
    public string Gear { get; init; } = "";
    public RelicDef? Relic { get; init; }
}

/// <summary>What a thing gives to the whole village as long as it is there.</summary>
public sealed record RelicDef
{
    /// <summary>A watchman with a torch sees so many times farther.</summary>
    public double Watch { get; init; } = 1;
    /// <summary>The chance that an unburied body rises is multiplied by this.</summary>
    public double Rises { get; init; } = 1;
}

public sealed record MilitarySettings
{
    public List<CraftDef> Crafts { get; init; } = [];
    public WarlordSettings Warlord { get; init; } = new();
    /// <summary>All that is made to order: for leaders of squads and for the warlord.</summary>
    public IEnumerable<LeaderPiece> Ordered => Leader.Pieces.Concat(Warlord.Pieces);
    public CaptiveSettings Captives { get; init; } = new();
    public TrophySettings Trophies { get; init; } = new();
    public PaySettings Pay { get; init; } = new();
    public SpoilsSettings Spoils { get; init; } = new();
    public WearinessSettings Weariness { get; init; } = new();
    public VeteranSettings Veterans { get; init; } = new();
    public NamedSettings Named { get; init; } = new();
    public GearSettings Gear { get; init; } = new();
    public BannerSettings Banner { get; init; } = new();
    public LeaderSettings Leader { get; init; } = new();
    public CharmSettings Charm { get; init; } = new();
    public DuelSettings Duel { get; init; } = new();
    public MoraleSettings Morale { get; init; } = new();
    public List<UnitDef> Units { get; init; } = [];
    public ArrowSettings Arrows { get; init; } = new();
    /// <summary>Most soldiers in one squad.</summary>
    public int SquadSize { get; init; }
    /// <summary>Unit that settlers called to arms become (equipment taken from storage); empty = no levy.</summary>
    public string LevyUnit { get; init; } = "";
    /// <summary>Idle and guarding soldiers engage enemies this close.</summary>
    public double AggroRadius { get; init; }
    /// <summary>Attacks up to this far are hand to hand: fog does not shorten them, and they need a way to the target.</summary>
    public double MeleeRange { get; init; } = 3;
    /// <summary>Guarding soldiers do not chase enemies further than this from their post.</summary>
    public double GuardRadius { get; init; }
    /// <summary>Every hit does at least this much damage.</summary>
    public double MinDamage { get; init; } = 1;
    /// <summary>This share of a blow gets through any armour.</summary>
    public double MinShare { get; init; }
    /// <summary>Hit points of a settler who is not a soldier.</summary>
    public double CivilianHp { get; init; }
    /// <summary>A civilian who is hit strikes back with this attack (with whatever is at hand).</summary>
    public double CivilianAttack { get; init; }
}

public enum EnemyBehavior
{
    /// <summary>Steals from storages, fights who comes close, runs away with the loot.</summary>
    Raider,
    /// <summary>Hunts settlers.</summary>
    Predator,
    /// <summary>Smashes buildings.</summary>
    Monster,
    /// <summary>Sneaks to the fullest store by night and away with its sack; fights nobody and scares nobody, and walls keep it out.</summary>
    Thief,
    /// <summary>One of our own dead who was not buried (Д5): goes from house to house by night and drinks the strength of the sleepers.</summary>
    Haunter,
    /// <summary>Lies in its lair and drags off whoever comes near alone (Д5).</summary>
    Lurker,
}

/// <summary>Where a lurker lies and how it is robbed of its prey (Д5).</summary>
public sealed record LairDef
{
    public string Terrain { get; init; } = "";
    /// <summary>Metres from the heart of the village at most, and from any building at least.</summary>
    public double Within { get; init; }
    public double Apart { get; init; }
    /// <summary>Its pace with somebody in its arms, a share of its own.</summary>
    public double Drag { get; init; } = 1;
    /// <summary>So many grown-ups within so many metres pull the victim out; one soldier is enough.</summary>
    public int Helpers { get; init; }
    public double Reach { get; init; }
    /// <summary>The cry is heard this far.</summary>
    public double Calls { get; init; }
}

/// <summary>The dead who are not buried (Д5; threats.json, "risen"). No enemy = they lie still.</summary>
public sealed record RisenSettings
{
    public string Enemy { get; init; } = "";
    public double WarnDays { get; init; }
    public double AfterDays { get; init; }
    /// <summary>Chance a night for each of them.</summary>
    public double Chance { get; init; }
    /// <summary>Health and rest taken from one sleeper in a house, and seconds under the door.</summary>
    public double Drink { get; init; }
    public double Tires { get; init; }
    public double DrinkTime { get; init; }
    public int Houses { get; init; }
    /// <summary>Whoever has less health than this, is ill or wounded, it leaves alone: there is nothing to take.</summary>
    public double Spares { get; init; }
    /// <summary>After one has walked, so many days pass before any can again.</summary>
    public int EveryDays { get; init; } = 1;
}

/// <summary>What is seen or heard before an event (Д5).</summary>
public sealed record OmenDef
{
    public int Days { get; init; }
    public string Message { get; init; } = "";
}

/// <summary>A rider struck down: with "chance" he falls from the saddle and fights on as "rider", with "beastChance" the beast fights on without him as "beast". health: what is left of each.</summary>
public sealed record ThrownDef
{
    public string Rider { get; init; } = "";
    public double Chance { get; init; }
    public string Beast { get; init; } = "";
    public double BeastChance { get; init; }
    public double Health { get; init; } = 0.5;
}

/// <summary>Hunters find the tracks of a band so many days before it comes. message: "{0}" is their number; apart: metres from the heart of the village.</summary>
public sealed record TracksDef
{
    public int Days { get; init; } = 1;
    public double Apart { get; init; } = 40;
    public string Message { get; init; } = "";
}

public sealed record EnemyDef : ICombatStats
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>What several of them are called.</summary>
    public string Names { get; init; } = "";
    /// <summary>What is brought home when a hunter slays it: "голова троля"; empty = nothing.</summary>
    public string Head { get; init; } = "";
    /// <summary>What it is: <see cref="ThreatSettings.Kinds"/>.</summary>
    public string Kind { get; init; } = "man";
    /// <summary>How many plain warriors one of a faction's fighters is worth: so many fewer of them come (Д2).</summary>
    public double Worth { get; init; } = 1;
    /// <summary>Seconds it takes to set a building on fire, which each does once; 0 = it does not.</summary>
    public double Torch { get; init; }
    public string Color { get; init; } = "#aa0000";
    public string Label { get; init; } = "";
    public double Hp { get; init; }
    public double Attack { get; init; }
    public double Defense { get; init; }
    public double Range { get; init; }
    public double Cooldown { get; init; }
    public double Speed { get; init; } = 1;
    public EnemyBehavior Behavior { get; init; }
    /// <summary>Attacks settlers and soldiers within this distance.</summary>
    public double AggroRadius { get; init; }
    /// <summary>Units of goods one raider carries away.</summary>
    public int Loot { get; init; }
    /// <summary>The group runs when its remaining hit points fall below this share.</summary>
    public double FleeBelow { get; init; }
    /// <summary>Only of a <see cref="EnemyBehavior.Lurker"/>.</summary>
    public LairDef? Lair { get; init; }
    /// <summary>Of a rider (Д6): what may become of him and his beast when one of them falls.</summary>
    public ThrownDef? Thrown { get; init; }
    public TracksDef? Tracks { get; init; }
    /// <summary>A watchman with a torch drives it off.</summary>
    public bool FearsTorch { get; init; }
    /// <summary>Weapons and armour it may leave when slain: resource and chance.</summary>
    public Dictionary<string, double> Drops { get; init; } = new();
    /// <summary>How easily one of them loses heart and runs alone (military.json, "morale"); 0 = never: the band goes together, below <see cref="FleeBelow"/>.</summary>
    public double Fear { get; init; }
    /// <summary>Multiplier of the attack against buildings.</summary>
    public double BuildingDamage { get; init; } = 1;
    /// <summary>Leaves after this long on the map (a monster: among the houses, the way there is not counted); 0 = <see cref="ThreatSettings.MaxStaySeconds"/>.</summary>
    public double MaxStaySeconds { get; init; }
    /// <summary>Seconds it takes to fill the sack; 0 = <see cref="ThreatSettings.StealTime"/>.</summary>
    public double StealTime { get; init; }
    /// <summary>Soldiers notice it from this far (if it is farther than their usual aggro radius), metres.</summary>
    public double NoticedFrom { get; init; }
    /// <summary>A predator that kills someone carries the prey off and leaves.</summary>
    public bool LeavesAfterKill { get; init; }
    /// <summary>Kinds of livestock a predator kills, and those a robber drives away (Х6).</summary>
    public List<string> Preys { get; init; } = [];
    public List<string> Drives { get; init; } = [];
}

/// <summary>What a sickness comes of (stage С6). Neighbour and Sent are never in the data: one is the spreading, the other the creative tools.</summary>
public enum SicknessCause { Cold, Wet, Rough, Water, Bodies, Strangers, Neighbour, Sent }

/// <summary>When the causes of sickness work and who is weak before them (threats.json "sickness").</summary>
public sealed record SicknessSettings
{
    public SoupSettings Soup { get; init; } = new();
    /// <summary>The first game day anybody may fall sick.</summary>
    public int FromDay { get; init; }
    public string WarmthNeed { get; init; } = "warmth";
    /// <summary>The cold begins to tell when the need for warmth is below this.</summary>
    public double ColdBelow { get; init; }
    public string ClothesNeed { get; init; } = "clothing";
    /// <summary>Share of rain and frost that good clothes keep off.</summary>
    public double ClothesShelter { get; init; }
    /// <summary>Foul water may tell so many days after the last drink.</summary>
    public double WaterDays { get; init; }
    /// <summary>Metres between the walls within which herds and graves spoil a well (half as much at the very end).</summary>
    public double WaterReach { get; init; }
    /// <summary>How much a clean pen with animals spoils a well next to it, 0..1; dung adds the rest.</summary>
    public double WaterPen { get; init; }
    /// <summary>So many graves spoil it fully.</summary>
    public int WaterGraves { get; init; }
    /// <summary>Days that the wells of a game from before foul water stay clean.</summary>
    public int WaterGrace { get; init; }
    /// <summary>A body is dangerous after so many days, within so many metres.</summary>
    public double BodyDays { get; init; }
    public double BodyRadius { get; init; }
    public double StrangerRadius { get; init; }
    /// <summary>Shares of caravans and of newcomers that bring a sickness.</summary>
    public double SickCaravans { get; init; }
    public double SickNewcomers { get; init; }
    /// <summary>Food or rest below this makes people weaker.</summary>
    public double WeakBelow { get; init; }
    /// <summary>How much more often the starving, the sleepless, the wounded and children or old people fall sick (1 = twice as often).</summary>
    public double Hungry { get; init; }
    public double Tired { get; init; }
    public double Wounded { get; init; }
    public double Tender { get; init; }
    /// <summary>A sickness harms the weak more too: how much of the above counts for that (0 = it harms everybody alike).</summary>
    public double WeakHarm { get; init; }
    /// <summary>How often those who washed lately fall sick (1 = as others).</summary>
    public double Washed { get; init; } = 1;
    public SiltSettings Silt { get; init; } = new();
    public QuarantineSettings Quarantine { get; init; } = new();
}

/// <summary>The sick in their beds, those who look after them, and outbreaks (С6, Б4).</summary>
public sealed record QuarantineSettings
{
    /// <summary>Needs that others bring to the sick.</summary>
    public IReadOnlyList<string> Needs { get; init; } = [];
    /// <summary>The family brings it when there is less than this left, other neighbours within "reach" metres below the second; below the third the sick one gets up itself.</summary>
    public double KinBelow { get; init; }
    public double NeighbourBelow { get; init; }
    public double RisesBelow { get; init; }
    /// <summary>0 = nobody brings anything.</summary>
    public double Reach { get; init; }
    /// <summary>Game seconds at the bedside.</summary>
    public double ServeTime { get; init; } = 5;
    /// <summary>An outbreak: so large a share of the people, and at least so many.</summary>
    public double OutbreakShare { get; init; } = 1;
    public int OutbreakLeast { get; init; } = 1;
    /// <summary>With so many dead the year is remembered for them.</summary>
    public int Deadly { get; init; } = 1;
}

/// <summary>Mud in the wells (С6, Б2); shares of a well as foul as can be.</summary>
public sealed record SiltSettings
{
    /// <summary>Weather that soaks the ground faster than this a day washes mud into the wells.</summary>
    public double Above { get; init; }
    /// <summary>Mud a day for each unit over that.</summary>
    public double Rate { get; init; }
    /// <summary>What gathers by itself in a day.</summary>
    public double PerDay { get; init; }
    public double Most { get; init; }
    /// <summary>From here on those without a trade clear the well, from "urgent" on anybody.</summary>
    public double Clean { get; init; } = 1;
    public double Urgent { get; init; } = 1;
    /// <summary>Game seconds.</summary>
    public double CleanTime { get; init; } = 30;
    /// <summary>How dangerous mud is against dung and graves (1 = as much).</summary>
    public double Harm { get; init; } = 1;
    /// <summary>Water worse than this is talked about, and nobody washes in it.</summary>
    public double Foul { get; init; } = 1;
}

public sealed record DiseaseDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double DurationDays { get; init; }
    public double HealthLossPerDay { get; init; }
    /// <summary>Chance per day to infect each healthy settler within the radius (or sharing a home).</summary>
    public double SpreadChancePerDay { get; init; }
    public double SpreadRadius { get; init; }
    /// <summary>Work speed multiplier while sick.</summary>
    public double WorkSpeed { get; init; } = 1;
    /// <summary>Keeps people in bed: no work till it is over (С6, Б4).</summary>
    public bool InBed { get; init; }
    /// <summary>Days a recovered settler cannot catch it again.</summary>
    public double ImmuneDays { get; init; }
    /// <summary>What it comes of: chance a day while the cause works at full strength.</summary>
    public Dictionary<SicknessCause, double> From { get; init; } = [];
}

/// <summary>Wounds left by enemies (realism stage С2).</summary>
public sealed record WoundSettings
{
    /// <summary>A blow that leaves no more health than this share leaves a wound too.</summary>
    public double From { get; init; } = 0.7;
    public double HealDays { get; init; } = 6;
    /// <summary>The same with a wound dressed by a healer.</summary>
    public double TreatedHealDays { get; init; } = 3;
    /// <summary>Chance per day that a wound nobody dressed festers.</summary>
    public double FesterPerDay { get; init; }
    public double FesterLossPerDay { get; init; }
    /// <summary>Days until festering passes by itself, if the settler lives.</summary>
    public double FesterDays { get; init; } = 1;
    /// <summary>Health comes back this much slower with a wound.</summary>
    public double RecoverFactor { get; init; } = 1;
    public double WalkSpeed { get; init; } = 1;
    /// <summary>Attack of a wounded soldier on duty.</summary>
    public double Attack { get; init; } = 1;
    /// <summary>A wound that left less health than this is deep: it leaves a scar or cripples.</summary>
    public double DeepBelow { get; init; }
    public double LameChance { get; init; }
    public double LameChanceTreated { get; init; }
    public double LameSpeed { get; init; } = 1;
    /// <summary>One with less health than this and a wound to dress is carried to the healer by a neighbour (0 = nobody is).</summary>
    public double CarryBelow { get; init; }
    /// <summary>Walking speed with somebody in the arms.</summary>
    public double CarrySpeed { get; init; } = 1;
    /// <summary>Neighbours come from no farther than this, and only when the healer is farther than <see cref="CarryBeyond"/>.</summary>
    public double CarryRadius { get; init; }
    public double CarryBeyond { get; init; }
}

/// <summary>Beasts and people who keep together (ideas after С2).</summary>
public sealed record CompanySettings
{
    /// <summary>People this close to each other are in company.</summary>
    public double Radius { get; init; }
    /// <summary>So many together a predator does not dare to attack (0 = it always dares).</summary>
    public int Safe { get; init; }
    /// <summary>For a predator each companion makes a person look this much farther away.</summary>
    public double Shy { get; init; }
    /// <summary>In the seasons of beasts woodcutters and gatherers wait for each other so many seconds before they set out.</summary>
    public double Wait { get; init; }
}

/// <summary>The day the village remembers its dead at the cemetery (ideas after С2).</summary>
public sealed record MemorialSettings
{
    /// <summary>Season id and its day (1 = the first); empty = there is no such day.</summary>
    public string Season { get; init; } = "";
    public int Day { get; init; } = 1;
    /// <summary>Seconds spent at the graves.</summary>
    public double Time { get; init; }
    /// <summary>Mood it gives to those who came, and for how many days.</summary>
    public double Mood { get; init; }
    public double Days { get; init; }
}

/// <summary>The dead: how long they lie, who buries them, how they are mourned (realism stage С2).</summary>
public sealed record BurialSettings
{
    /// <summary>Days after which a body nobody buried is gone.</summary>
    public double LieDays { get; init; } = 5;
    /// <summary>Free hands bury first; after so many days people leave their work for it, and the sight weighs on everybody.</summary>
    public double WorkersAfterDays { get; init; }
    /// <summary>Seconds to dig a grave.</summary>
    public double DigTime { get; init; }
    /// <summary>Mood everybody loses for each body lying about, and the most of it.</summary>
    public double UnburiedMood { get; init; }
    public double UnburiedMoodMost { get; init; }
    /// <summary>Mood a mourner loses.</summary>
    public double GriefMood { get; init; }
    /// <summary>Days of mourning for a wife or husband, and for one of the same house.</summary>
    public double GriefDays { get; init; }
    public double HouseGriefDays { get; init; }
    /// <summary>Days of mourning left once the dead one is buried.</summary>
    public double BuriedGriefDays { get; init; }
}

public sealed record FireSettings
{
    /// <summary>Intensity of a new fire (0..1).</summary>
    public double StartIntensity { get; init; }
    public double GrowthPerSecond { get; init; }
    /// <summary>Hit points lost per second at full intensity.</summary>
    public double DamagePerSecond { get; init; }
    /// <summary>Chance per second, at full intensity, to set a building within the radius alight.</summary>
    public double SpreadChancePerSecond { get; init; }
    public double SpreadRadius { get; init; }
    /// <summary>Stage R10c: in the strongest wind a fire jumps 1 + this times as often.</summary>
    public double WindChance { get; init; }
    /// <summary>Stage R10c: the spread radius grows downwind and shrinks upwind by up to this share (0..1).</summary>
    public double WindReach { get; init; }
    /// <summary>Stage R10c: buildings downwind are likelier targets, upwind less, by up to this share (0..1).</summary>
    public double WindBias { get; init; }
    /// <summary>Settlers this close come to help.</summary>
    public double AlarmRadius { get; init; }
    /// <summary>Most firefighters per fire.</summary>
    public int Firefighters { get; init; }
    /// <summary>A water source must be this close to the fire.</summary>
    public double WaterRadius { get; init; }
    public double FetchTime { get; init; }
    /// <summary>Intensity removed by one bucket.</summary>
    public double ExtinguishPerTrip { get; init; }
    public ReadyWaterSettings Ready { get; init; } = new();
}

/// <summary>Buckets filled beforehand, when somebody with a torch is seen (Д3; threats.json, "fire", "ready"). Buckets 0 = nobody does.</summary>
public sealed record ReadyWaterSettings
{
    /// <summary>By one well.</summary>
    public int Buckets { get; init; }
    /// <summary>So many fill them at one well, from within so many metres.</summary>
    public int People { get; init; }
    public double Within { get; init; }
    public double FillTime { get; init; }
    /// <summary>Whoever takes a full one puts out so many times as much.</summary>
    public double Worth { get; init; } = 1;
    /// <summary>They stand so long.</summary>
    public double Days { get; init; }
}

public enum ThreatKind { Raid, Disease, Fire, Hail, Migrants, Risen }

public sealed record EventDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public ThreatKind Kind { get; init; }
    public double Weight { get; init; } = 1;
    /// <summary>Never happens by itself: only the creative tools and tests start it.</summary>
    public bool OnDemand { get; init; }
    public int MinDay { get; init; }
    public double CooldownDays { get; init; }
    /// <summary>Seasons when it may happen; empty = any.</summary>
    public List<string> Seasons { get; init; } = [];
    /// <summary>Weather it needs on the day; empty = any.</summary>
    public List<string> Weather { get; init; } = [];
    public int MinPopulation { get; init; }
    /// <summary>Raid: enemy id.</summary>
    public string? Enemy { get; init; }
    /// <summary>The raiders are of the faction of brigands, if the game has one: it can be paid off or beaten.</summary>
    public bool Brigands { get; init; }
    /// <summary>Raid enemies / infected / migrants.</summary>
    public int Count { get; init; }
    /// <summary>Raid: a band of so many or more brings one of another kind along (Д2).</summary>
    public string? Along { get; init; }
    public int AlongFrom { get; init; } = 5;
    /// <summary>One more enemy per this many settlers (0 = fixed size).</summary>
    public int CountPerSettlers { get; init; }
    /// <summary>Disease id.</summary>
    public string? Disease { get; init; }
    /// <summary>Hail: crop health lost.</summary>
    public double Amount { get; init; }
    public string Message { get; init; } = "";
    /// <summary>Chance that it comes by night instead of at dawn (С4).</summary>
    public double NightChance { get; init; }
    public OmenDef? Omen { get; init; }
}

/// <summary>The night watch (realism stage С4): how far an enemy or a fire is noticed in the dark, and by whom. Metres.</summary>
public sealed record WatchSettings
{
    /// <summary>Off: everything is noticed at once at any hour, as by day.</summary>
    public bool Enabled { get; init; }
    /// <summary>Somebody awake and out of doors without a light.</summary>
    public double Awake { get; init; }
    /// <summary>Somebody asleep or hiding is woken by the noise; a thief makes none.</summary>
    public double Asleep { get; init; }
    /// <summary>A watchman on the round with a torch.</summary>
    public double Torch { get; init; }
    /// <summary>The watchman by the bell, from above.</summary>
    public double Bell { get; init; }
    /// <summary>A soldier awake at the post.</summary>
    public double Post { get; init; }
    /// <summary>A fire is seen from this far; one stronger than <see cref="FireRoars"/> wakes everybody.</summary>
    public double Fire { get; init; }
    public double FireRoars { get; init; }
    /// <summary>The rounds go as far as this from the bell, with a stop of <see cref="Stop"/> seconds at each house.</summary>
    public double Beat { get; init; }
    public double Stop { get; init; }
    /// <summary>A watchman goes for a thief this far away; one this close to it scares it off and it drops the loot.</summary>
    public double Chase { get; init; }
    public double Scares { get; init; }
    /// <summary>For beasts a torch is worth so many companions.</summary>
    public int TorchCompany { get; init; }
    /// <summary>Those who come by night are met this far (along the way) from the heart of the settlement.</summary>
    public double From { get; init; }
    /// <summary>Beasts prowl this far from the houses while nobody is out.</summary>
    public double Prowl { get; init; }
}

public sealed record ThreatSettings
{
    /// <summary>Random events on; tests and peaceful games switch it off.</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>Chance per day that some event happens.</summary>
    public double DailyChance { get; init; }
    /// <summary>Days with no event after one happened.</summary>
    public double MinDaysBetween { get; init; }
    /// <summary>Settlers hide when an enemy is this close.</summary>
    public double AlarmRadius { get; init; }
    /// <summary>Enemies leave after this long on the map.</summary>
    public double MaxStaySeconds { get; init; }
    /// <summary>Seconds a raider spends filling its sack.</summary>
    public double StealTime { get; init; }
    /// <summary>Share of the goods in a storage wrecked by enemies that settlers save to other storages (fire burns all).</summary>
    public double SalvageShare { get; init; }
    public int LogSize { get; init; } = 30;
    public List<EnemyDef> Enemies { get; init; } = [];
    public List<EnemyKindDef> Kinds { get; init; } = [];
    public List<DiseaseDef> Diseases { get; init; } = [];
    public SicknessSettings Sickness { get; init; } = new();
    public WoundSettings Wounds { get; init; } = new();
    public BurialSettings Burial { get; init; } = new();
    public RisenSettings Risen { get; init; } = new();
    public CompanySettings Company { get; init; } = new();
    public WatchSettings Watch { get; init; } = new();
    public MemorialSettings Memorial { get; init; } = new();
    public FireSettings Fire { get; init; } = new();
    public List<EventDef> Events { get; init; } = [];
}

/// <summary>tutorial.json: the first game, one thing at a time (stage «Перші кроки»).</summary>
public sealed record TutorialSettings
{
    public ulong Seed { get; init; } = 1;
    public string Difficulty { get; init; } = "";
    public string Race { get; init; } = "";
    public List<TutorialStepDef> Steps { get; init; } = [];
}

public sealed record TutorialStepDef
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    /// <summary>What to do.</summary>
    public string Text { get; init; } = "";
    /// <summary>What it is good for.</summary>
    public string Why { get; init; } = "";
    /// <summary>Empty: the step waits for the button.</summary>
    public List<TutorialGoalDef> Goals { get; init; } = [];
}

public enum TutorialGoalKind { Placed, Built, Staffed, Produced, Stocked }

public sealed record TutorialGoalDef
{
    public TutorialGoalKind Kind { get; init; }
    /// <summary>A building, or a resource for <see cref="TutorialGoalKind.Produced"/> and <see cref="TutorialGoalKind.Stocked"/>.</summary>
    public string Id { get; init; } = "";
    public int Count { get; init; } = 1;

    public bool OfBuilding => Kind is TutorialGoalKind.Placed or TutorialGoalKind.Built or TutorialGoalKind.Staffed;
}
