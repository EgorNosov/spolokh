using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Core.Time;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Population;
using Settlement.Simulation.Systems;
using Settlement.Simulation.World;
using Settlement.Simulation.World.Generation;

namespace Settlement.Simulation.Engine;

/// <summary>
/// Entry point used by the presentation layer: owns the world, clock, event bus, command queue
/// and systems. The host calls <see cref="Update"/> once per frame with real elapsed time.
/// </summary>
public sealed class GameSimulation
{
    private readonly Queue<IGameCommand> _commands = new();

    /// <param name="applyStart">Place the starting buildings, goods and settlers from start.json.</param>
    /// <param name="creative">Creative mode (GDD §13): free, instant building, infinite resources, no threats.</param>
    /// <param name="race">Race of the founders (races.json); null = start.json's.</param>
    /// <param name="factions">Factions of diplomacy.json in this game; null = all.</param>
    /// <param name="tutorial">The first game of tutorial.json, without attacks until it is over.</param>
    public GameSimulation(DefDatabase defs, ulong seed, GameClock? clock = null, bool applyStart = true, bool creative = false, string? race = null,
        string? difficulty = null, IReadOnlyCollection<string>? factions = null, bool tutorial = false)
        : this(Chosen(new GameWorld(defs, MapGenerator.Generate(defs, seed), seed, factions), race, difficulty), clock, applyStart)
    {
        if (tutorial && !creative)
        {
            World.TutorialStep = 0;
            World.ThreatsEnabled = false;
        }
        if (!creative) return;
        World.Creative.Enabled = true;
        World.Creative.InfiniteResources = true;
        World.ThreatsEnabled = false;
    }

    public GameSimulation(GameWorld world, GameClock? clock = null, bool applyStart = false)
    {
        World = world;
        Clock = clock ?? new GameClock();
        Events = new EventBus();
        // Fixed order: close the day, set season and weather, snow and ice underfoot, roll random events, the outside world's day, the settlement's embassies, grow crops, sickness
        // and fires, building combinations, food going bad, update needs, assign jobs and homes, let newcomers in, settlers act on all of that, the herd follows its herder,
        // then soldiers and towers, enemies, factions' parties, and caravans move and trade; last, creative mode refills storages.
        Scheduler = new SystemScheduler(
        [
            new CalendarSystem(), new ClimateSystem(), new GroundCoverSystem(), new TrailSystem(), new WatchSystem(), new EventSystem(), new DiplomacySystem(), new DealSystem(), new EmbassySystem(), new ForestSystem(), new WildlifeSystem(), new FarmingSystem(), new WaterSystem(), new DiseaseSystem(), new WoundSystem(), new MonsterSystem(), new BurialSystem(),
            new NightWorkSystem(), new FireSystem(), new ConditionSystem(), new ComboSystem(), new SpoilageSystem(), new SleepSystem(), new EveningSystem(), new NeedsSystem(), new LaborSystem(), new FamilySystem(), new SkillSystem(), new AgeSystem(), new HousingSystem(), new ImmigrationSystem(),
            new LawSystem(), new CourtSystem(), new SettlerSystem(), new LivestockSystem(), new DuelSystem(), new MilitarySystem(), new WorgSystem(), new EnemySystem(), new MoraleSystem(), new CaptiveSystem(), new GearSystem(), new WarlordSystem(), new WarSystem(), new PartySystem(), new CaravanSystem(), new CreativeSystem(), new TutorialSystem(),
        ]);
        if (applyStart) ApplyStart();
        _ = new Chronicle(World, Events); // after the start: the founding camp is no news
        // Combinations are derived from the buildings: known right away, also for a loaded world.
        ComboRules.Refresh(World);
    }

    private static GameWorld Chosen(GameWorld world, string? race, string? difficulty)
    {
        if (race is not null)
        {
            _ = world.Defs.Race(race); // unknown race: KeyNotFoundException
            world.PlayerRace = race;
            DiplomacyRules.Meet(world);
        }
        if (difficulty is not null) world.Difficulty = world.Defs.Difficulty(difficulty); // unknown: KeyNotFoundException
        return world;
    }

    public GameWorld World { get; }
    public GameClock Clock { get; }
    public EventBus Events { get; }
    public SystemScheduler Scheduler { get; }

    /// <summary>Game time elapsed, in seconds.</summary>
    public double GameSeconds => Clock.CurrentTick * Clock.TickDuration;

    public void Enqueue(IGameCommand command) => _commands.Enqueue(command);

    /// <summary>
    /// Applies queued commands, then advances time tick by tick. Commands are applied even while
    /// paused, so the player can plan construction on pause (stamped with the current tick).
    /// Returns the number of ticks simulated.
    /// </summary>
    public int Update(double realDeltaSeconds)
    {
        ApplyCommands();
        var startTick = Clock.CurrentTick;
        var ticks = Clock.Advance(realDeltaSeconds);
        for (var i = 1; i <= ticks; i++) Step(startTick + i);
        Events.Flush();
        return ticks;
    }

    /// <summary>Runs exactly one tick without touching the clock's real-time accounting (tests, tools).</summary>
    public void StepOnce()
    {
        ApplyCommands();
        Clock.RestoreTick(Clock.CurrentTick + 1);
        Step(Clock.CurrentTick);
        Events.Flush();
    }

    private void Step(long tick)
    {
        Scheduler.Tick(new SimContext(World, Events, tick, Clock.TickDuration));
        Events.Flush();
    }

    private void ApplyCommands()
    {
        var context = new CommandContext(World, Events, Clock.CurrentTick);
        while (_commands.Count > 0) _commands.Dequeue().Execute(context);
    }

    /// <summary>Starting camp: buildings (finished), goods in storage and settlers around it.</summary>
    private void ApplyStart()
    {
        var start = World.Defs.Start;
        var origin = World.Map.StartPosition;
        foreach (var sb in start.Buildings)
        {
            var b = World.AddBuilding(sb.Id, new Vec2(origin.X + sb.OffsetX, origin.Y + sb.OffsetY), sb.Rotation, complete: true);
            Events.Publish(new BuildingPlaced(b));
            Events.Publish(new BuildingCompleted(b.Id));
        }
        foreach (var (res, amount) in start.Resources.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (World.AddToStorages(res, (int)Math.Round(amount * World.Difficulty.StartGoods), origin) is > 0 and var lost) World.LogLost(res, lost, origin);

        var anchor = World.Buildings.FirstOrDefault() is { } first ? World.AccessPoint(first.Id) ?? origin : origin;
        for (var i = 0; i < start.Settlers; i++)
        {
            // Small deterministic ring around the entrance of the first building.
            var angle = i * (Math.PI * 2 / Math.Max(1, start.Settlers));
            var p = anchor + new Vec2(Math.Cos(angle), Math.Sin(angle)) * 2.5;
            if (!World.Nav.IsWalkable(p)) p = anchor;
            Events.Publish(new SettlerSpawned(World.AddSettler(World.PlayerRace, p)));
        }
        Wolves(origin);
        Events.Flush();
    }

    /// <summary>Orcs come with a pair of great wolves: a kennel by the camp and something to feed them (Д7).</summary>
    private void Wolves(Vec2 origin)
    {
        if (!WorgRules.Keeps(World) || !World.Defs.Worgs.Start.Pair) return;
        var start = World.Defs.Worgs.Start;
        for (var i = 0; i < 200; i++)
        {
            // Round the camp by turns, further out each time.
            var at = origin + new Vec2(Math.Cos(i * 0.7 + 0.6), Math.Sin(i * 0.7 + 0.6)) * (13 + (start.Within - 13) * i / 200);
            if (World.CheckBuildingPlacement(start.Building, at, 0) != PlacementError.None) continue;
            var kennel = World.AddBuilding(start.Building, at, 0, complete: true);
            if (World.AccessPoint(kennel.Id) is not { } door || World.Nav.RegionOf(door) != World.Nav.RegionOf(World.AccessPoint(World.Buildings.First().Id) ?? origin)) { World.RemoveBuilding(kennel.Id); continue; }
            Events.Publish(new BuildingPlaced(kennel));
            Events.Publish(new BuildingCompleted(kennel.Id));
            foreach (var sex in new[] { Sex.Male, Sex.Female }) 
            {
                var beside = sex == Sex.Male ? door : door + (door - at).Normalized() * 2;
                WorgRules.Add(World, sex, -2 * World.Defs.Worgs.GrownDays, 1, World.Nav.IsWalkable(beside) ? beside : door, kennel.Id);
            }
            break;
        }
        foreach (var (res, amount) in start.Food.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (World.AddToStorages(res, (int)Math.Round(amount * World.Difficulty.StartGoods), origin) is > 0 and var lost) World.LogLost(res, lost, origin);
    }
}
