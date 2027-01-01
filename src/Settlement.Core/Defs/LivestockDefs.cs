namespace Settlement.Core.Defs;

/// <summary>Livestock (livestock.json, stage С5).</summary>
public sealed record LivestockSettings
{
    public double StarveDays { get; init; } = 5;
    public double RecoverDays { get; init; } = 8;
    public double StrayDays { get; init; } = 3;
    public double FillTime { get; init; } = 130;
    public double[] GrazeTime { get; init; } = [8, 20];
    public double Spread { get; init; } = 9;
    public double HerderLeaves { get; init; } = 90;
    public double BackBeforeSunset { get; init; }
    public double MaxSnow { get; init; } = 1;
    public List<string> IndoorWeather { get; init; } = [];
    public double BreedHealth { get; init; }
    public double BreedSatiety { get; init; }
    public GrassSettings Grass { get; init; } = new();
    public HaySettings Hay { get; init; } = new();
    public TolokaSettings Toloka { get; init; } = new();
    public ColdSettings Cold { get; init; } = new();
    public HorseSettings Horses { get; init; } = new();
    public HerdHelperSettings Helper { get; init; } = new();
    public NurseSettings Nurse { get; init; } = new();
    public MilkSettings Milk { get; init; } = new();
    public WoolSettings Wool { get; init; } = new();
    public SlaughterSettings Slaughter { get; init; } = new();
    public List<AnimalDef> Kinds { get; init; } = [];
    public DroverSettings Drover { get; init; } = new();
    public OutingSettings Outing { get; init; } = new();
    public DungSettings Dung { get; init; } = new();
    public OxenSettings Oxen { get; init; } = new();
    public CartSettings Cart { get; init; } = new();
    public DowrySettings Dowry { get; init; } = new();
    public YardSettings Yard { get; init; } = new();
    public BeastSettings Beasts { get; init; } = new();
    public DrivingSettings Driving { get; init; } = new();
    public MurrainSettings Murrain { get; init; } = new();
    public FoxSettings Fox { get; init; } = new();
    public RootingSettings Rooting { get; init; } = new();
    public CrowSettings Crow { get; init; } = new();
    public PupSettings Pup { get; init; } = new();
    public LeaderBellSettings Bell { get; init; } = new();

    /// <summary>The kinds that live in pens, and those that live about the houses (Х5).</summary>
    public IEnumerable<AnimalDef> Herded => Kinds.Where(k => k.Yard == 0);
    public IEnumerable<AnimalDef> Yarded => Kinds.Where(k => k.Yard > 0);
}

/// <summary>Wolves among the animals (Х6).</summary>
public sealed record BeastSettings
{
    /// <summary>People within so many metres and dogs that hear the beast guard an animal; a dog counts for so many people, and "safe" of them keep beasts off.</summary>
    public double Radius { get; init; }
    public double Dog { get; init; }
    public double Safe { get; init; } = 1;
    /// <summary>Meat one beast wants before it goes.</summary>
    public double Fill { get; init; } = 1;
    /// <summary>A herd is driven home, and runs so many times faster, when an enemy is seen within so many metres.</summary>
    public double Flight { get; init; }
    public double Panic { get; init; } = 1;
}

/// <summary>Raiders and thieves drive animals away (Х6).</summary>
public sealed record DrivingSettings
{
    /// <summary>Heads one band takes at most.</summary>
    public int Most { get; init; }
    /// <summary>One or two heads are not worth the trouble.</summary>
    public int Least { get; init; }
    /// <summary>An animal is worth it when it is nearer than such a share of the way to the goods.</summary>
    public double Nearer { get; init; } = 1;
    /// <summary>Pace of a robber with an animal, a share of the usual.</summary>
    public double Speed { get; init; } = 1;
}

/// <summary>A sickness of the herds that comes of crowding and dirt (Х6).</summary>
public sealed record MurrainSettings
{
    /// <summary>Shares of the places and of the dung heap from which the danger grows, and the chance a day when both are full. 0 = there is no such sickness.</summary>
    public double Crowd { get; init; }
    public double Dirt { get; init; }
    public double Chance { get; init; }
    public double Days { get; init; } = 1;
    /// <summary>Health lost a day, on the average.</summary>
    public double Harm { get; init; }
    /// <summary>Chance a day that a sick one infects another of its pen, when the pen is crowded and dirty.</summary>
    public double Spread { get; init; }
    public double ImmuneDays { get; init; }
    /// <summary>A herder throws out so much dung at a time when no field waits for it; seconds it takes.</summary>
    public int Muck { get; init; } = 1;
    public double MuckTime { get; init; }
}

/// <summary>A fox comes for a hen by night (Х6).</summary>
public sealed record FoxSettings
{
    /// <summary>The kind it takes; empty = there are no foxes.</summary>
    public string Kind { get; init; } = "";
    /// <summary>Chance a night.</summary>
    public double Chance { get; init; }
    /// <summary>Metres from the house it comes out of the dark.</summary>
    public double From { get; init; }
    public double Speed { get; init; } = 1;
    /// <summary>Runs from people on their feet so near.</summary>
    public double Fears { get; init; }
    /// <summary>Seconds it takes to get into the hen house.</summary>
    public double Time { get; init; }
    /// <summary>How fast the need for warmth runs down for whoever wears its fur as a hat.</summary>
    public double Hat { get; init; } = 1;
}

/// <summary>A bell on the leader of a herd (С6): what it costs and how much faster the herd comes home.</summary>
public sealed record LeaderBellSettings
{
    public Dictionary<string, int> Cost { get; init; } = [];
    public double Speed { get; init; } = 1;
}

/// <summary>Hungry pigs root up the fields (Х6).</summary>
public sealed record RootingSettings
{
    /// <summary>Hungrier than this they go for a field within so many metres of the house.</summary>
    public double Below { get; init; }
    public double Reach { get; init; }
    /// <summary>Health of the crop one full belly costs.</summary>
    public double Harm { get; init; }
}

/// <summary>A cock gets those who hear it up earlier (Х6).</summary>
public sealed record CrowSettings
{
    public double Reach { get; init; }
    /// <summary>Share of a day.</summary>
    public double Earlier { get; init; }
}

/// <summary>A pup for a child: of a litter in the village, or from a friendly faction once a year (Х6).</summary>
public sealed record PupSettings
{
    /// <summary>Empty = no such custom.</summary>
    public string Need { get; init; } = "";
    public double Value { get; init; }
    /// <summary>A faction that thinks so well of us sends one, with this chance a day.</summary>
    public double Attitude { get; init; }
    public double Chance { get; init; }
    /// <summary>The dog goes about with its child so far from home, metres.</summary>
    public double Follow { get; init; }
}

/// <summary>Pigs, hens and dogs about the houses live on what people leave (Х5).</summary>
public sealed record YardSettings
{
    /// <summary>Scraps a meal leaves at home for every unit of the food need, and food gone bad in the stores for every unit it was worth.</summary>
    public double Scraps { get; init; }
    public double Spoilt { get; init; }
    /// <summary>How many scraps a yard keeps.</summary>
    public double Holds { get; init; } = 1;
    /// <summary>Metres from the middle of the house they wander.</summary>
    public double Range { get; init; } = 7;
    /// <summary>Units of eggs, meat and the like that wait at a house to be carried off.</summary>
    public int Larder { get; init; } = 1;
    /// <summary>What hungry ones are given: worth so many scraps a unit, and only what is left over so much a person.</summary>
    public string Grain { get; init; } = "";
    public double GrainWorth { get; init; }
    public double GrainKept { get; init; }
    public string Eggs { get; init; } = "";
    /// <summary>Share of the usual eggs in winter.</summary>
    public double WinterEggs { get; init; }
    /// <summary>So many units are worth a walk to the stores.</summary>
    public int Carry { get; init; } = 1;
}

/// <summary>What the herd leaves in its pen gives the fields their strength back (Х4).</summary>
public sealed record DungSettings
{
    /// <summary>Strength of the soil (0..1) one unit gives 100 m².</summary>
    public double Strength { get; init; }
    /// <summary>A field that wants fewer units is left alone.</summary>
    public int Least { get; init; } = 1;
    /// <summary>Seconds to load or to spread one unit.</summary>
    public double Time { get; init; }
}

/// <summary>Oxen: broken in for days, they work in pairs, and a pair grows used to each other (Х4).</summary>
public sealed record OxenSettings
{
    /// <summary>Days of teaching, one lesson a day, and seconds of a lesson.</summary>
    public double TrainDays { get; init; } = 1;
    public double TrainTime { get; init; }
    /// <summary>Seconds to put a pair to the yoke.</summary>
    public double YokeTime { get; init; }
    /// <summary>How many times faster a field is sown behind the plough, and how much better it bears.</summary>
    public double Plough { get; init; } = 1;
    public double Yield { get; init; } = 1;
    /// <summary>What a pair wholly used to each other adds to the pace, and the days of work together it takes.</summary>
    public double Bond { get; init; }
    public double BondDays { get; init; } = 1;
    /// <summary>Metres a second in the yoke.</summary>
    public double Speed { get; init; } = 1;
    /// <summary>A farmer fetches a pair from so far.</summary>
    public double Reach { get; init; }
    /// <summary>Hungrier than this they are left to graze.</summary>
    public double Satiety { get; init; }
    /// <summary>Seconds without work until they are let go.</summary>
    public double Idle { get; init; } = 1;
    /// <summary>The share of its life after which an ox has earned its rest: it works no more and nobody slaughters it.</summary>
    public double Retire { get; init; } = 1;
}

public sealed record CartSettings
{
    public int Load { get; init; } = 1;
    /// <summary>How many times over a soaked ground slows a cart: off the roads, and on a dirt road.</summary>
    public double MudOpen { get; init; }
    public double MudRoad { get; init; }
}

/// <summary>A calf for the newly wed.</summary>
public sealed record DowrySettings
{
    /// <summary>Empty = no such custom.</summary>
    public string Kind { get; init; } = "";
    public string Need { get; init; } = "";
    public double Value { get; init; }
}

public sealed record GrassSettings
{
    public double Square { get; init; } = 8;
    public List<string> Terrain { get; init; } = [];
    public double PerCell { get; init; }
    public double Growth { get; init; }
    public double Roots { get; init; }
    public double Least { get; init; }
    public double Leave { get; init; }
    /// <summary>How much less grass at the edge of the herder's reach is worth than grass by the pen.</summary>
    public double Way { get; init; }
}

public sealed record HaySettings
{
    public string Resource { get; init; } = "";
    /// <summary>Hay of one unit of grass.</summary>
    public double PerGrass { get; init; } = 1;
    /// <summary>Share of the grass that is left standing.</summary>
    public double Leave { get; init; }
    /// <summary>Wetter ground than this is not mown.</summary>
    public double MaxWet { get; init; } = 1;
    /// <summary>Meadows nearer to a pen than this are left to the herd while there are others.</summary>
    public double Pens { get; init; }
    /// <summary>Days the cocks take to dry, the share lost a day in the wet, and seconds to load one.</summary>
    public double DryDays { get; init; } = 1;
    public double Rot { get; init; }
    public double GatherTime { get; init; }
    /// <summary>A load is made up of cocks no farther from each other than this.</summary>
    public double GatherNear { get; init; }
    /// <summary>A herd hungrier than this on the average gets hay in any season.</summary>
    public double Hungry { get; init; }
    /// <summary>Mown against the reckoned need of the winter.</summary>
    public double Reserve { get; init; } = 1;
}

/// <summary>The day the whole village makes hay.</summary>
public sealed record TolokaSettings
{
    public string Season { get; init; } = "";
    /// <summary>Day of the season it may be from.</summary>
    public int FromDay { get; init; } = 1;
    /// <summary>Only when at least so much hay is wanting; 0 = never.</summary>
    public int Hay { get; init; }
    public int People { get; init; } = 1;
    /// <summary>The hour (0..1) work ends that day.</summary>
    public double Until { get; init; } = 1;
    /// <summary>From how far people come to the bonfire that evening, metres.</summary>
    public double Reach { get; init; }
    /// <summary>The need it gladdens, and by how much.</summary>
    public string Need { get; init; } = "";
    public double Value { get; init; }
}

/// <summary>What winter does to a herd without a barn.</summary>
public sealed record ColdSettings
{
    public double Eats { get; init; } = 1;
    public List<string> Weather { get; init; } = [];
    /// <summary>Health lost in a day of such weather.</summary>
    public double Harm { get; init; }
}

public sealed record HorseSettings
{
    /// <summary>Empty = horses eat nothing.</summary>
    public string Resource { get; init; } = "";
    public double Hay { get; init; }
    /// <summary>What they get instead of hay.</summary>
    public string Feed { get; init; } = "";
    public double Grain { get; init; }
    public double StarveDays { get; init; } = 1;
}

public sealed record HerdHelperSettings
{
    /// <summary>Seconds a child stays with the herd; 0 = children do not help.</summary>
    public double Time { get; init; }
    public double Radius { get; init; }
    /// <summary>How close the herd keeps with a child about, a share of the usual.</summary>
    public double Spread { get; init; } = 1;
}

public sealed record NurseSettings
{
    public int Calves { get; init; } = 1;
    /// <summary>0 = nobody mourns a cow.</summary>
    public double GriefDays { get; init; }
}

public sealed record MilkSettings
{
    /// <summary>Empty = no kind gives milk.</summary>
    public string Resource { get; init; } = "";
    /// <summary>Days a cow is in milk after calving, and one just bought.</summary>
    public double Days { get; init; }
    public double BoughtDays { get; init; }
    /// <summary>Days of milk an udder holds.</summary>
    public double Holds { get; init; } = 1;
    /// <summary>Seconds to milk one.</summary>
    public double Time { get; init; }
}

public sealed record WoolSettings
{
    public string Resource { get; init; } = "";
    /// <summary>Days a fleece takes to grow.</summary>
    public double Days { get; init; } = 1;
    public List<string> Seasons { get; init; } = [];
    public double Time { get; init; }
}

public sealed record SlaughterSettings
{
    public string Meat { get; init; } = "";
    public string Hides { get; init; } = "";
    public string Tallow { get; init; } = "";
    /// <summary>When the heads over the number to keep are slaughtered.</summary>
    public List<string> Seasons { get; init; } = [];
    public double Time { get; init; }
}

public sealed record AnimalDef
{
    public string Id { get; init; } = "";
    /// <summary>A grown female.</summary>
    public string Name { get; init; } = "";
    public string Male { get; init; } = "";
    public string Young { get; init; } = "";
    /// <summary>"Five …".</summary>
    public string Many { get; init; } = "";
    /// <summary>Places it takes in a pen.</summary>
    public double Room { get; init; } = 1;
    /// <summary>Units of grass a grown one eats a day.</summary>
    public double Eats { get; init; }
    /// <summary>Days from full to empty.</summary>
    public double HungerDays { get; init; } = 1;
    public double Speed { get; init; } = 1;
    public double AdultDays { get; init; }
    public double LifeDays { get; init; }
    public string BreedSeason { get; init; } = "";
    /// <summary>Chance a day in the season that a female with a male in the herd conceives.</summary>
    public double Conceive { get; init; }
    public double Gestation { get; init; }
    public double Twins { get; init; }
    /// <summary>Milk a day of a well-fed cow in milk; 0 = nobody milks it.</summary>
    public double Milk { get; init; }
    /// <summary>Wool of one shearing; 0 = it is not shorn.</summary>
    public int Wool { get; init; }
    /// <summary>What a grown one gives when slaughtered.</summary>
    public int Meat { get; init; }
    public int Hides { get; init; }
    public int Tallow { get; init; }
    // ----- About the houses (Х5) -----
    /// <summary>How many of them one house keeps; 0 = the kind lives in pens. Such a kind eats "eats" scraps a day.</summary>
    public int Yard { get; init; }
    /// <summary>One for every so many houses at most; 0 = as many as the houses hold.</summary>
    public int EveryHomes { get; init; }
    /// <summary>By season: the share of its food it finds by itself.</summary>
    public Dictionary<string, double> Forage { get; init; } = [];
    /// <summary>Most young at a time.</summary>
    public int Litter { get; init; } = 1;
    /// <summary>[males, females] the village keeps over the winter; the other grown ones are slaughtered. Empty = nobody slaughters them.</summary>
    public int[] Breeders { get; init; } = [];
    /// <summary>Eggs a day of a well-fed hen.</summary>
    public double Eggs { get; init; }
    /// <summary>By night it hears strangers from so far, metres; 0 = it does not care.</summary>
    public double Guards { get; init; }
    /// <summary>What it stands up to, against the attack of a beast.</summary>
    public double Hp { get; init; } = 1;
    /// <summary>When hungry it goes for the fields (Х6).</summary>
    public bool Roots { get; init; }
    /// <summary>The house grieves for it.</summary>
    public bool Mourned { get; init; }
    /// <summary>Names; empty = nobody names them.</summary>
    public List<string> Names { get; init; } = [];
    public List<string> MaleNames { get; init; } = [];
    /// <summary>What a male broken to the yoke is called, and what it may be named; empty = this kind does not work.</summary>
    public string Ox { get; init; } = "";
    public List<string> OxNames { get; init; } = [];
    /// <summary>Units of dung a grown one leaves in its pen in a day spent there.</summary>
    public double Dung { get; init; }
}

public sealed record DroverSettings
{
    /// <summary>First and last day of the year he may come.</summary>
    public int[] Days { get; init; } = [0, 0];
    public double StayDays { get; init; }
    public double WalkSpeed { get; init; } = 1;
    /// <summary>What he takes in place of coins.</summary>
    public string Barter { get; init; } = "";
    /// <summary>Empty = he never comes.</summary>
    public List<DroverOfferDef> Offers { get; init; } = [];
}

public sealed record DroverOfferDef
{
    public string Kind { get; init; } = "";
    /// <summary>"female" or "male".</summary>
    public string Sex { get; init; } = "female";
    public double AgeDays { get; init; }
    /// <summary>An ox, broken in so far (0..1); null = it has never worn a yoke.</summary>
    public double? Trained { get; init; }
    public int Coins { get; init; }
    public int Grain { get; init; }
}

public sealed record OutingSettings
{
    public string Season { get; init; } = "";
    public int Heads { get; init; }
    public string Need { get; init; } = "";
    public double Value { get; init; }
}

/// <summary>A pen: room for a herd, and how far its herder takes it.</summary>
public sealed record HerdingDef
{
    public double Radius { get; init; }
    public double Places { get; init; }
    /// <summary>Units of hay the trough holds.</summary>
    public int Trough { get; init; }
    /// <summary>Units of milk, wool, meat and hides that wait here to be carried off.</summary>
    public int Larder { get; init; }
    /// <summary>Units of dung its heap holds.</summary>
    public int Heap { get; init; }
}
