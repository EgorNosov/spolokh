using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.Population;

public readonly record struct SettlerId(int Value)
{
    public override string ToString() => $"S{Value}";
}

/// <summary>What a settler is doing right now (shown in the UI).</summary>
public enum SettlerActivity
{
    Idle,
    GoingHome,
    Resting,
    GoingToWork,
    Harvesting,
    CarryingToStorage,
    FetchingMaterials,
    DeliveringMaterials,
    Building,
    Waiting,
    FetchingInputs,
    Producing,
    CarryingOutputs,
    GettingSupplies,
    Eating,
    Visiting,
    Sowing,
    Reaping,
    /// <summary>Mows a meadow for hay (С5).</summary>
    Mowing,
    Researching,
    Hiding,
    FetchingWater,
    Extinguishing,
    Treating,
    BeingTreated,
    Fighting,
    Marching,
    Garrisoned,
    Departing,
    Recovering,
    FetchingBody,
    CarryingBody,
    Burying,
    // Ideas after С2.
    Gathering,
    FetchingWounded,
    CarryingWounded,
    BeingCarried,
    AwaitingHelp,
    Remembering,
    // Families (С3).
    Celebrating,
    LyingIn,
    Nursed,
    Playing,
    Foraging,
    Learning,
    CarryingWater,
    Fading,
    SayingGoodbye,
    // Day and night (С4).
    Sleeping,
    SleepingRough,
    HavingSupper,
    GoingOut,
    AtTheTavern,
    ByTheFire,
    Kindling,
    TellingTales,
    ListeningToTales,
    KeepingWatch,
    Patrolling,
    /// <summary>Lights the fire the night shift works by.</summary>
    LightingUp,
    Hunting,
    /// <summary>Out with the herd (С5).</summary>
    Herding,
    Milking,
    Shearing,
    Slaughtering,
    Fishing,
    GatheringHay,
    // The yoke (С5, Х4).
    TrainingOx,
    Yoking,
    Ploughing,
    /// <summary>On the way with the cart, empty or loaded.</summary>
    Driving,
    CarryingDung,
    SpreadingDung,
    // Clean water (С6).
    HeatingBath,
    Washing,
    CleaningWell,
    /// <summary>Pulls arrows out of the walls after a fight (Д3).</summary>
    PullingArrows,
    /// <summary>Fills buckets by the well before there is a fire (Д3).</summary>
    FillingBuckets,
    // Herbs and healing (С6).
    GatheringHerbs,
    TreatingBeasts,
    HavingSoup,
    CaringForSick,
    // С7: lost heart in a fight.
    Fleeing,
    // С7, К2: things on the field and in the workshops.
    GatheringGear,
    CarryingGear,
    Mending,
    LeadingCaptive,
    GuardingCaptives,
    FeedingCaptives,
    // С7, К5: by the road of the army.
    SeeingOff,
    Meeting,
    // Д1: by the barracks before a march, and the leader's armour in the workshop.
    Mustering,
    ForgingArmour,
    SpeakingToRanks,
    // Stage "New troops", Д5.
    BeingDragged,
    RunningToHelp,
    WorkingTrophy,
    // Order in the community (С8).
    Sneaking,
    AtCourt,
    StandingTrial,
    LedToJail,
    Imprisoned,
    Banished,
}

/// <summary>A charm for the road: who gave it (settler id and name).</summary>
public sealed record Charm(int From, string Name);

/// <summary>How somebody spent an evening in company.</summary>
public enum EveningKind { Supper, Tavern, Fire, Tale }

public enum StepKind { MoveTo, Harvest, PickUp, Store, Deliver, Build, Wait, Produce, Consume, UseCargo, Visit, Equip, Sow, Reap, Research, Hide, FetchWater, Extinguish, Tend, Treat, Plant, LiftBody, Bury, Gather, LiftWounded, LayWounded, Remember, Celebrate, Play, BringWater, Learn, SayGoodbye, Sleep, SpendEvening, Kindle, LightUp, Hunt, Herd, Mow, MindHerd, Milk, Shear, Slaughter, Fish, GatherHay, TrainOx, Yoke, Harness, TakeDung, SpreadDung, Pave, MuckOut, HeatBath, Wash, CleanWell, GatherHerbs, TreatBeasts, Serve, LiftGear, LayGear, Mend, TakeCaptive, LockUp, FeedCaptives, SeeOff, ForgeArmour, PullArrows, FillBucket, PullOut, WorkTrophy, Steal, HideFood, EatHidden, Court }

/// <summary>Which stock of a building a step or reservation refers to.</summary>
public enum BufferKind { Storage, Input, Output }

/// <summary>One step of a settler's plan. Plain data so plans can be saved later.</summary>
public sealed record TaskStep(StepKind Kind)
{
    public Vec2 Point { get; init; }
    public BuildingId? Building { get; init; }
    public string? Resource { get; init; }
    public int Amount { get; init; }
    public int CellX { get; init; }
    public int CellY { get; init; }
    public double Duration { get; init; }
    public SettlerActivity Activity { get; init; }
    public BufferKind Buffer { get; init; }
    /// <summary>Need a Consume, UseCargo or Visit step satisfies.</summary>
    public string? Need { get; init; }
    public double Value { get; init; }
    /// <summary>Which recipe a Produce step makes.</summary>
    public string? Recipe { get; init; }
    /// <summary>Done with a pair of oxen: they are kept in the yoke till then.</summary>
    public bool Team { get; init; }
}

/// <summary>StorageOut/StorageIn apply to the stock named by <see cref="Reservation.Buffer"/>.</summary>
public enum ReservationKind { StorageOut, StorageIn, SiteDelivery, Deposit, SiteBuilder, FieldWork, Firefighting, Burial, Rescue, Care, Gear, Captive }

/// <summary>A claim a settler holds; released if the plan is abandoned. Burial: a grave of the building for the body <c>Amount</c>. Rescue: the wounded settler <c>Amount</c>. Care: the need <c>Resource</c> of those lying in the building. Gear: the thing <c>Amount</c> on the field. Captive: the one with the id <c>Amount</c> who yielded.</summary>
public sealed record Reservation(ReservationKind Kind)
{
    public BuildingId? Building { get; init; }
    public string? Resource { get; init; }
    public int Amount { get; init; }
    public int CellX { get; init; }
    public int CellY { get; init; }
    public BufferKind Buffer { get; init; }
}

public sealed class Settler(SettlerId id, string name, string raceId, Vec2 position)
{
    public SettlerId Id { get; } = id;
    public string Name { get; } = name;
    public string RaceId { get; } = raceId;
    /// <summary>Visual appearance type, independent of the name. Presentation only: no rule reads it.</summary>
    public Appearance Appearance { get; init; }
    public Sex Sex { get; init; }
    /// <summary>Game day of birth (С3), before the game began for those who came grown up. The age is <c>GameWorld.AgeOf</c>.</summary>
    public double Born { get; set; }

    public Vec2 Position { get; set; } = position;
    /// <summary>Position at the start of the last tick; renderers interpolate between the two.</summary>
    public Vec2 PreviousPosition { get; set; } = position;

    public BuildingId? Home { get; set; }
    public BuildingId? Workplace { get; set; }

    public string? CargoResource { get; set; }
    public int CargoAmount { get; set; }
    public bool HasCargo => CargoAmount > 0 && CargoResource is not null;

    public List<TaskStep> Plan { get; } = [];
    public int StepIndex { get; set; }
    public TaskStep? CurrentStep => StepIndex < Plan.Count ? Plan[StepIndex] : null;

    public List<Vec2>? Path { get; set; }
    public int PathIndex { get; set; }

    /// <summary>Seconds left in the current timed step (work or wait).</summary>
    public double Timer { get; set; }
    public bool StepStarted { get; set; }

    public SettlerActivity Activity { get; set; } = SettlerActivity.Idle;
    public List<Reservation> Reservations { get; } = [];

    /// <summary>Need values 0..1 in the order of <c>DefDatabase.Needs</c>.</summary>
    public double[] Needs { get; set; } = [];
    public double Health { get; set; } = 1;
    /// <summary>Weighted average of needs, 0..1 (updated by the needs system).</summary>
    public double Mood { get; set; } = 1;
    /// <summary>Work speed multiplier from mood (tools are applied on top).</summary>
    public double Efficiency { get; set; } = 1;
    /// <summary>Remaining work seconds of the equipped tool; 0 = no tool.</summary>
    public double ToolLife { get; set; }
    public bool HasTools => ToolLife > 0;
    /// <summary>The clothes it wears, if they are of the kind that slows its needs (С5).</summary>
    public string? Wears { get; set; }

    // ----- Stage 5 -----
    /// <summary>Non-null for soldiers.</summary>
    public SoldierInfo? Soldier { get; set; }
    public bool IsSoldier => Soldier is not null;
    /// <summary>Disease id while sick.</summary>
    public string? Disease { get; set; }
    /// <summary>Days until the disease passes by itself.</summary>
    public double DiseaseLeft { get; set; }
    /// <summary>Days the care of a healer still works; with herbs or without, and how well it was given (1 = by a healer). <see cref="Cared"/>: it has had some for this disease (С6).</summary>
    public double CareLeft { get; set; }
    public bool CareHerbs { get; set; }
    public double CareQuality { get; set; }
    public bool Cared { get; set; }
    /// <summary>Days a hot soup still helps.</summary>
    public double SoupLeft { get; set; }
    /// <summary>The house for the sick where it lies (С6, Б4).</summary>
    public BuildingId? Ward { get; set; }
    /// <summary>How often it brought something to a sick one.</summary>
    public int SickServed { get; set; }
    /// <summary>It has a hat of fox fur.</summary>
    public bool FurHat { get; set; }
    /// <summary>What the disease came of, and the settler it was caught from or the well (its id).</summary>
    public SicknessCause? SickFrom { get; set; }
    public int? SickBy { get; set; }
    /// <summary>Cannot catch these diseases again before the day (disease id → day).</summary>
    public SortedDictionary<string, double> Immune { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The well its last water came from, and when (game days).</summary>
    public BuildingId? DrankAt { get; set; }
    public double DrankWhen { get; set; }
    /// <summary>It washed in a bathhouse and falls sick less often until this game day (С6).</summary>
    public double CleanUntil { get; set; }
    /// <summary>Hidden in a building from enemies.</summary>
    public bool Hiding { get; set; }
    /// <summary>The embassy it belongs to: it goes to the edge of the map and leaves (Ф3).</summary>
    public int? Embassy { get; set; }
    /// <summary>Journeys with an embassy it came home from: practice makes a better speaker (Ф4).</summary>
    public int Journeys { get; set; }
    /// <summary>Learnt the herbs from the forest folk (Ф4).</summary>
    public bool Herbalist { get; set; }
    /// <summary>The faction whose specialist taught it the craft (Ф5): it works better at the places of that craft.</summary>
    public string? Craft { get; set; }
    /// <summary>Settler id of its wife or husband.</summary>
    public int? Spouse { get; set; }
    // ----- Wounds and mourning (realism stage С2) -----
    public Wound? Wound { get; set; }
    /// <summary>A deep wound left it lame for good: it walks slower.</summary>
    public bool Lame { get; set; }
    /// <summary>The enemy whose scar it bears (told only; no rule reads it).</summary>
    public string? Scar { get; set; }
    /// <summary>Days of mourning left.</summary>
    public double Grief { get; set; }
    /// <summary>Settler id of the one it mourns.</summary>
    public int? GriefFor { get; set; }
    /// <summary>The neighbour in whose arms it is.</summary>
    public SettlerId? Carrier { get; set; }
    /// <summary>The game day it was at the graves on the last day of memory.</summary>
    public long? MemorialDay { get; set; }
    /// <summary>What hurt the settler last (cause of death if health reaches 0).</summary>
    public string? HarmCause { get; set; }
    // ----- Families (С3) -----
    /// <summary>Settler ids of its parents, if it was born here; they may be dead.</summary>
    public int? Mother { get; set; }
    public int? Father { get; set; }
    /// <summary>Settler id of the one it is promised to.</summary>
    public int? Betrothed { get; set; }
    public long WeddingDay { get; set; }
    /// <summary>Game days (with the fraction) at which she gives birth; null = expects nobody.</summary>
    public double? DueAt { get; set; }
    /// <summary>Settler id of the father of the child she expects.</summary>
    public int? ExpectsFrom { get; set; }
    public double? LastBirthAt { get; set; }
    /// <summary>In bed after giving birth until then (game days).</summary>
    public double LyingInUntil { get; set; }
    /// <summary>A baby: at home or in its carer's arms, it does nothing by itself.</summary>
    public bool Nursed { get; set; }
    /// <summary>Whom it was named after.</summary>
    public string? Namesake { get; set; }
    /// <summary>Settler id of the one who took the orphan in.</summary>
    public int? Guardian { get; set; }
    /// <summary>A child's next small chore: not before this time (game days).</summary>
    public double NextChoreAt { get; set; }
    // ----- Trades and lines (С3, П4) -----
    /// <summary>Game days of work done, by trade.</summary>
    public SortedDictionary<string, double> Skills { get; init; } = new(StringComparer.Ordinal);
    /// <summary>What it is remembered for, and how many times.</summary>
    public SortedDictionary<string, int> Deeds { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Goods the family's secret has added that do not make a whole piece yet.</summary>
    public double SecretWork { get; set; }
    /// <summary>Settler id of the master who teaches it, or taught it as a child.</summary>
    public int? Teacher { get; set; }
    /// <summary>The next lesson: not before this time (game days).</summary>
    public double NextLessonAt { get; set; }
    /// <summary>Settler id the line it belongs to begins with; null = its own.</summary>
    public int? Clan { get; set; }
    // ----- Old age and nicknames (С3, П5) -----
    /// <summary>Game days (with the fraction) at which it dies of old age; null = its time has not come.</summary>
    public double? FadesUntil { get; set; }
    /// <summary>Settler ids of those who came to say goodbye in its last days.</summary>
    public List<int> Farewells { get; init; } = [];
    public Heirloom? Heirloom { get; set; }
    // ----- After the battle (С7, К4) -----
    /// <summary>Battles come through as a soldier.</summary>
    public int Battles { get; set; }
    /// <summary>A named weapon that hangs at home: one's own or left by the family.</summary>
    public Military.GearPiece? Arms { get; set; }
    /// <summary>Game days until which the share of the spoils is remembered.</summary>
    public double SpoilsUntil { get; set; }
    /// <summary>The last army it saw off or met (<see cref="CampaignRules.Farewell"/>).</summary>
    public int? SeenOff { get; set; }
    /// <summary>What the family gave for the road (Д1), and the name of the fallen one whose charm came back to this one.</summary>
    public Charm? Charm { get; set; }
    public string? Keepsake { get; set; }
    public Nickname? Nickname { get; set; }
    /// <summary>What its mood has been like for long, 0..1.</summary>
    public double Temper { get; set; } = 0.65;
    /// <summary>The last day it was a guest at a wedding.</summary>
    public long? CelebratedDay { get; set; }
    // ----- Day and night (С4) -----
    /// <summary>How rested it is, 0..1.</summary>
    public double Rest { get; set; } = 1;
    /// <summary>Belongs to the night shift of its workplace.</summary>
    public bool NightShift { get; set; }
    /// <summary>Sleeps badly after a fright until then (game days).</summary>
    public double BadDreamsUntil { get; set; }
    /// <summary>The last evening spent in company, and when it was (game days).</summary>
    public EveningKind? Evening { get; set; }
    public double EveningAt { get; set; }
    /// <summary>The last game day it had its ale at the tavern.</summary>
    public long? TavernDay { get; set; }
    /// <summary>Enemies cannot reach the settler (hiding, in the cradle or inside a tower, asleep behind its own door).</summary>
    public bool Sheltered => Hiding || Nursed || this is { Activity: SettlerActivity.Sleeping, CurrentStep.Kind: StepKind.Sleep, StepStarted: true } || this is { Activity: SettlerActivity.Imprisoned, CurrentStep.Kind: StepKind.Wait, StepStarted: true } || Soldier?.GarrisonedIn is not null;
}

/// <param name="Age">Years it lived, if known.</param>
public sealed record SettlerDied(SettlerId Id, string Name, string Cause, Vec2 Position, int? Age = null, Sex? Sex = null) : IDomainEvent;
public sealed record CouplePromised(SettlerId Bride, SettlerId Groom) : IDomainEvent;
public sealed record WeddingHeld(SettlerId Bride, SettlerId Groom, bool Feast, Vec2 Place) : IDomainEvent;
public sealed record ChildExpected(SettlerId Mother) : IDomainEvent;
public sealed record ChildBorn(SettlerId Child, SettlerId? Mother) : IDomainEvent;
/// <summary>An orphan found a new home.</summary>
public sealed record OrphanTakenIn(SettlerId Child, SettlerId Guardian) : IDomainEvent;
/// <summary>The parents of a newly wed gave it something from the stores.</summary>
public sealed record BlessingGiven(SettlerId Id, string Resource) : IDomainEvent;
/// <summary>The child did not live.</summary>
public sealed record ChildLost(SettlerId Mother) : IDomainEvent;
public sealed record SettlerArrived(Settler Settler) : IDomainEvent;

public sealed record SettlerSpawned(Settler Settler) : IDomainEvent;
