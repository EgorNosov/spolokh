using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.Livestock;

public enum AnimalActivity { Standing, Walking, Grazing, Lying }

/// <summary>One animal of a pen or a yard (stage С5). Plain data; <c>LivestockSystem</c> moves it.</summary>
public sealed class Animal(int id, string kind, Sex sex, double born, Vec2 position)
{
    public int Id { get; } = id;
    /// <summary>Id of its kind in livestock.json.</summary>
    public string Kind { get; } = kind;
    public Sex Sex { get; } = sex;
    /// <summary>Game day of birth; the bought ones were born before the game or elsewhere.</summary>
    public double Born { get; } = born;
    /// <summary>What it is called; null = it has no name (sheep).</summary>
    public string? Name { get; init; }
    public Vec2 Position { get; set; } = position;
    public Vec2 PreviousPosition { get; set; } = position;
    /// <summary>The pen or, for those of the yards, the house it belongs to; null = it strays since <see cref="StraysSince"/>.</summary>
    public BuildingId? Pen { get; set; }
    public double StraysSince { get; set; }
    /// <summary>How full it is, 0..1.</summary>
    public double Satiety { get; set; } = 1;
    /// <summary>0..1; hunger wears it down, at 0 it dies.</summary>
    public double Health { get; set; } = 1;
    /// <summary>Game day its young will be born; null = not with young.</summary>
    public double? Due { get; set; }
    /// <summary>How many it has borne here.</summary>
    public int Young { get; set; }
    /// <summary>Game day it runs dry; what is in its udder, in units of milk (of a hen: the egg on its way).</summary>
    public double MilkUntil { get; set; }
    public double Milk { get; set; }
    /// <summary>How far its wool has grown, 0..1.</summary>
    public double Fleece { get; set; }
    // ----- The yoke (Х4) -----
    /// <summary>Broken to the yoke, or being so; it breeds no more.</summary>
    public bool Ox { get; set; }
    /// <summary>How far it has learnt, 0..1, and the day of the last lesson.</summary>
    public double Trained { get; set; }
    public long LessonDay { get; set; } = -1;
    /// <summary>The ox it works with, and how used they are to each other, 0..1.</summary>
    public int? Mate { get; set; }
    public double Bond { get; set; }
    /// <summary>It has worked enough: no yoke, no knife (Х5).</summary>
    public bool Retired { get; set; }
    /// <summary>Days the murrain will last yet, 0 = it is well; until when it cannot fall sick again (Х6).</summary>
    public double Sick { get; set; }
    public double ImmuneUntil { get; set; }
    /// <summary>Days the healer's herbs still work (С6).</summary>
    public double CareLeft { get; set; }
    /// <summary>The robber who drives it away.</summary>
    public int? DrivenBy { get; set; }
    /// <summary>The field it roots up, hungry as it is.</summary>
    public BuildingId? Rooting { get; set; }
    /// <summary>Settler id of the bride it was given to; of a dog: the child it grows up with (Х6).</summary>
    public int? Owner { get; set; }

    public AnimalActivity Activity { get; set; }
    /// <summary>Seconds it goes on standing or grazing here.</summary>
    public double Timer { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
}

/// <summary>Where a herder keeps the herd of a pen; it stays there until <paramref name="Until"/> (game seconds), then goes home.</summary>
public sealed record Pasture(Vec2 Place, double Until);

/// <summary>Mown grass drying on the meadow (Х3).</summary>
public sealed class HayCock(int id, Vec2 place, int amount)
{
    public int Id { get; } = id;
    public Vec2 Place { get; } = place;
    public int Amount { get; set; } = amount;
    /// <summary>0..1; at 1 it can be carried in.</summary>
    public double Dry { get; set; }
    /// <summary>What of a unit has rotted.</summary>
    public double Rotten { get; set; }
}

/// <summary>A pair of oxen in the yoke, by its driver (Х4). It is let go when the driver has had no work for it for a while.</summary>
public sealed class OxTeam(int left, int right)
{
    public int Left { get; } = left;
    public int Right { get; } = right;
    /// <summary>They draw a cart; otherwise a plough.</summary>
    public bool Cart { get; set; }
    /// <summary>Between the two, and where the cart or the plough is.</summary>
    public Vec2 Oxen { get; set; }
    public Vec2 PreviousOxen { get; set; }
    public Vec2 Rig { get; set; }
    public Vec2 PreviousRig { get; set; }
    /// <summary>Dung on the cart.</summary>
    public int Dung { get; set; }
    /// <summary>Seconds without work.</summary>
    public double Idle { get; set; }
}

/// <summary>A fox on its way to a hen house, or home (Х6).</summary>
public sealed class Fox(Vec2 position, int prey)
{
    public Vec2 Position { get; set; } = position;
    public Vec2 PreviousPosition { get; set; } = position;
    public Vec2 Exit { get; init; } = position;
    /// <summary>Id of the animal it comes for.</summary>
    public int Prey { get; } = prey;
    public bool Leaving { get; set; }
    /// <summary>It has the hen in its teeth.</summary>
    public bool Carries { get; set; }
    /// <summary>Seconds it has been at the hen house.</summary>
    public double Timer { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
}

public enum DroverPhase { Arriving, Staying, Leaving }

/// <summary>An animal for sale: for so many coins, or for so much grain.</summary>
public sealed record AnimalOffer(Animal Animal, int Coins, int Grain);

/// <summary>A wandering herder who comes once a year and sells animals.</summary>
public sealed class Drover(Vec2 position, Vec2 exit)
{
    public Vec2 Position { get; set; } = position;
    public Vec2 PreviousPosition { get; set; } = position;
    public Vec2 Exit { get; } = exit;
    public DroverPhase Phase { get; set; }
    /// <summary>Game day he goes on.</summary>
    public double LeavesAt { get; set; }
    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }
    public List<AnimalOffer> Offers { get; } = [];
}

/// <summary>The animals of the settlement and the grass they live on.</summary>
public sealed class LivestockState
{
    public SortedDictionary<int, Animal> Animals { get; } = [];
    internal int NextId { get; set; } = 1;
    /// <summary>By pen: where its herd is out.</summary>
    public SortedDictionary<int, Pasture> Pastures { get; } = [];
    public Drover? Drover { get; internal set; }
    /// <summary>The year (0 = the first) a drover came last.</summary>
    public long LastDroverYear { get; internal set; } = -1;
    /// <summary>A creative player wants him now.</summary>
    public bool DroverCalled { get; internal set; }
    /// <summary>The year the first outing of the spring was celebrated.</summary>
    public long LastOutingYear { get; internal set; } = -1;

    public Fox? Fox { get; internal set; }
    /// <summary>The last night it was drawn whether a fox comes, and the year a faction sent a pup last.</summary>
    internal long FoxDay { get; set; } = -1;
    internal long PupYear { get; set; } = -1;

    public SortedDictionary<int, HayCock> Cocks { get; } = [];
    internal int NextCock { get; set; } = 1;
    /// <summary>Oxen at work, by the settler id of the driver.</summary>
    public SortedDictionary<int, OxTeam> Teams { get; } = [];
    /// <summary>Hay the rain has spoilt in the cocks since the last morning.</summary>
    internal int HayRotted { get; set; }
    /// <summary>The day the village last made hay together.</summary>
    public long TolokaDay { get; set; } = -1;

    /// <summary>By pen: what of a unit of hay is eaten already.</summary>
    internal SortedDictionary<int, double> Nibbled { get; } = [];
    /// <summary>What of a unit the horses have eaten, and for how many days they had nothing.</summary>
    internal double HorsesAte { get; set; }
    internal double HorsesHungry { get; set; }

    /// <summary>Squares of grass across the map; 0 = not reckoned yet.</summary>
    public int Columns { get; internal set; }
    /// <summary>What stands in each square, row by row, in units of grass.</summary>
    public double[] Grass { get; internal set; } = [];
    /// <summary>What each could bear, as of the last morning.</summary>
    public double[] Room { get; internal set; } = [];
    public long Day { get; internal set; } = -1;
}

public sealed record TolokaCalled(BuildingId Barn, Vec2 Place) : IDomainEvent;
/// <summary>The wet has spoilt so much hay in the cocks since yesterday.</summary>
public sealed record HaySpoilt(int Amount) : IDomainEvent;
public sealed record DroverArrived(Vec2 Place) : IDomainEvent;
public sealed record DroverLeft : IDomainEvent;
public sealed record AnimalBought(int Id) : IDomainEvent;
/// <summary>A horse died: neither hay nor grain was left.</summary>
public sealed record HorseLost : IDomainEvent;
public sealed record AnimalBorn(int Id, int Mother) : IDomainEvent;
/// <summary>Cause: one of <see cref="Hunger"/>, <see cref="Cold"/>, <see cref="Age"/>, <see cref="Strayed"/>.</summary>
public sealed record AnimalLost(Animal Animal, string Cause) : IDomainEvent
{
    public const string Hunger = "hunger", Cold = "cold", Age = "age", Strayed = "strayed", Beasts = "beasts", Stolen = "stolen", Murrain = "murrain", Fox = "fox", Worg = "worg";
}
/// <summary>An ox has learnt all there is to learn.</summary>
public sealed record OxTrained(int Id) : IDomainEvent;
/// <summary>The village gave a calf to a newly wed couple.</summary>
public sealed record CalfGiven(int Animal, int Bride) : IDomainEvent;
public sealed record AnimalSlaughtered(Animal Animal, int Meat, int Hides, int Tallow = 0) : IDomainEvent;
/// <summary>An old ox has earned its rest.</summary>
public sealed record OxRetired(int Id) : IDomainEvent;
/// <summary>A dog has heard strangers in the night.</summary>
public sealed record DogBarked(int Dog, Vec2 Place) : IDomainEvent;
/// <summary>The murrain has broken out in a pen that had been well.</summary>
public sealed record MurrainBroke(BuildingId Pen, int Animal, bool Crowded, bool Dirty) : IDomainEvent;
/// <summary>The healer gave herbs to so many sick animals of a pen (С6).</summary>
public sealed record BeastsTreated(BuildingId Pen, Population.SettlerId By, int Count) : IDomainEvent;
/// <summary>A fox was caught in a trap; its fur made a hat for somebody.</summary>
public sealed record FoxTrapped(BuildingId Trap, Vec2 Place, Population.SettlerId? HatFor) : IDomainEvent;
/// <summary>A fox ran away; from a dog, or from people (null).</summary>
public sealed record FoxScared(int? Dog, Vec2 Place) : IDomainEvent;
/// <summary>A hungry pig has got into a field.</summary>
public sealed record FieldRooted(int Animal, BuildingId Field) : IDomainEvent;
/// <summary>A child has a pup of its own; of a litter in the village, or from a faction.</summary>
public sealed record PupGiven(int Animal, int Child, string? Faction) : IDomainEvent;
/// <summary>The herd goes out for the first time this spring, and the village makes a feast of it.</summary>
public sealed record SpringOuting(BuildingId Pen, Vec2 Place) : IDomainEvent;
