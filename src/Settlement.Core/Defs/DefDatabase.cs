using System.Text.Json;
using System.Text.RegularExpressions;

namespace Settlement.Core.Defs;

public sealed class DefValidationException(IReadOnlyList<string> errors)
    : Exception("Invalid game definitions:\n - " + string.Join("\n - ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>
/// All static game data. Loaded once at startup and validated as a whole: any broken
/// reference fails loading with a full list of problems instead of failing mid-game.
/// </summary>
public sealed partial class DefDatabase
{
    public const string TerrainFile = "terrain.json";
    public const string ResourcesFile = "resources.json";
    public const string BuildingsFile = "buildings.json";
    public const string RacesFile = "races.json";
    public const string WorldGenFile = "worldgen.json";
    public const string PopulationFile = "population.json";
    public const string StartFile = "start.json";
    public const string RecipesFile = "recipes.json";
    public const string NeedsFile = "needs.json";
    public const string CalendarFile = "calendar.json";
    public const string ClimateFile = "climate.json";
    public const string CropsFile = "crops.json";
    public const string TechsFile = "techs.json";
    public const string TradeFile = "trade.json";
    public const string MilitaryFile = "military.json";
    public const string ThreatsFile = "threats.json";
    public const string CreativeFile = "creative.json";
    public const string DiplomacyFile = "diplomacy.json";
    public const string CombosFile = "combos.json";
    public const string ConditionFile = "condition.json";
    public const string DifficultyFile = "difficulty.json";
    public const string SkillsFile = "skills.json";
    public const string TutorialFile = "tutorial.json";
    public const string LivestockFile = "livestock.json";
    public const string WorgsFile = "worgs.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly Dictionary<string, int> _terrainIndex;
    private readonly Dictionary<string, BuildingDef> _buildings;
    private readonly Dictionary<string, RoadDef> _roads;
    private readonly Dictionary<string, ResourceDef> _resources;
    private readonly Dictionary<string, RaceDef> _races;
    private readonly Dictionary<string, List<RecipeDef>> _recipesByBuilding;
    private readonly Dictionary<string, int> _needIndex;
    private readonly Dictionary<string, CropDef> _crops;
    private readonly Dictionary<string, TechDef> _techs;
    private readonly Dictionary<string, UnitDef> _units;
    private readonly Dictionary<string, EnemyDef> _enemies;
    private readonly Dictionary<string, DiseaseDef> _diseases;
    private readonly Dictionary<string, SkillDef> _skills;
    private readonly Dictionary<string, AnimalDef> _animals;
    private readonly Dictionary<string, SkillDef> _skillByBuilding;

    public DefDatabase(DefSet set)
    {
        Set = set;
        var errors = Validate(set);
        if (errors.Count > 0) throw new DefValidationException(errors);

        _terrainIndex = set.Terrains.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i);
        _buildings = set.Buildings.ToDictionary(b => b.Id);
        _roads = set.Roads.ToDictionary(r => r.Id);
        _resources = set.Resources.ToDictionary(r => r.Id);
        _races = set.Races.ToDictionary(r => r.Id);
        _recipesByBuilding = set.Recipes.GroupBy(r => r.Building).ToDictionary(g => g.Key, g => g.ToList());
        _needIndex = set.Needs.Needs.Select((n, i) => (n.Id, i)).ToDictionary(x => x.Id, x => x.i);
        _crops = set.Crops.ToDictionary(c => c.Id);
        _techs = set.Techs.ToDictionary(t => t.Id);
        _units = set.Military.Units.ToDictionary(u => u.Id);
        _enemies = set.Threats.Enemies.ToDictionary(e => e.Id);
        _diseases = set.Threats.Diseases.ToDictionary(d => d.Id);
        _animals = set.Livestock.Kinds.ToDictionary(x => x.Id);
        _skills = set.Skills.Skills.ToDictionary(x => x.Id);
        _skillByBuilding = set.Skills.Skills.SelectMany(x => x.Buildings.Select(b => (b, x))).ToDictionary(x => x.b, x => x.x);
        ConstructionSkill = set.Skills.Skills.FirstOrDefault(x => x.Construction);
        foreach (var r in set.Resources)
        {
            _foodWorth[r.Id] = WorthOf(r.Id, 0);
            if (r.Needs.Count == 0 && !set.Recipes.Any(x => x.Outputs.ContainsKey(r.Id))) _raw.Add(r.Id);
        }
    }

    private readonly Dictionary<string, double> _foodWorth = new();
    private readonly HashSet<string> _raw = [];

    /// <summary>Food the settlers get out of one unit, straight or after milling and baking it (0 = not food).</summary>
    public double FoodWorth(string resource) => _foodWorth.GetValueOrDefault(resource);

    /// <summary>Neither made in a workshop nor used by people as it is: grain, wood, ore…</summary>
    public bool IsRaw(string resource) => _raw.Contains(resource);

    private double WorthOf(string resource, int depth)
    {
        var own = _resources[resource].Needs.GetValueOrDefault(NeedSettings.FoodNeed);
        if (depth > Recipes.Count) return own; // a circle of recipes
        // Only what is made of this alone: the food in bread belongs to its flour, not to its salt.
        foreach (var r in Recipes)
            if (r.Inputs.Count == 1 && r.Inputs.TryGetValue(resource, out var used))
                own = Math.Max(own, r.Outputs.Sum(o => o.Value * WorthOf(o.Key, depth + 1)) / used);
        return own;
    }

    /// <summary>The raw definitions (useful to derive modified copies in tests and tools).</summary>
    public DefSet Set { get; }

    public IReadOnlyList<TerrainDef> Terrains => Set.Terrains;
    public IReadOnlyList<ResourceCategoryDef> ResourceCategories => Set.ResourceCategories;
    /// <summary>Resources in file order (also the order of the resource bar).</summary>
    public IReadOnlyList<ResourceDef> Resources => Set.Resources;
    public IReadOnlyList<BuildingCategoryDef> Categories => Set.Categories;
    /// <summary>Buildings in file order (also the build menu order).</summary>
    public IReadOnlyList<BuildingDef> Buildings => Set.Buildings;
    public IReadOnlyList<RoadDef> Roads => Set.Roads;
    public TrailSettings Trails => Set.Trails;
    public IReadOnlyList<RaceDef> Races => Set.Races;
    public WorldGenSettings WorldGen => Set.WorldGen;
    public PopulationSettings Population => Set.Population;
    public StartSettings Start => Set.Start;
    public IReadOnlyList<RecipeDef> Recipes => Set.Recipes;
    /// <summary>Needs in file order; settlers store need values in this order.</summary>
    public IReadOnlyList<NeedDef> Needs => Set.Needs.Needs;
    public NeedsSettings NeedSettings => Set.Needs;
    public CalendarSettings Calendar => Set.Calendar;
    public ClimateSettings Climate => Set.Climate;
    /// <summary>Seasons in calendar order.</summary>
    public IReadOnlyList<SeasonDef> Seasons => Set.Climate.Seasons;
    public IReadOnlyList<WeatherDef> Weather => Set.Climate.Weather;
    public IReadOnlyList<CropDef> Crops => Set.Crops;
    public SoilSettings Soil => Set.Soil;
    public StoringSettings Storing => Set.Storing;
    public IReadOnlyList<TechDef> Techs => Set.Techs;
    public TradeSettings Trade => Set.Trade;
    public MilitarySettings Military => Set.Military;
    public IReadOnlyList<UnitDef> Units => Set.Military.Units;
    public ThreatSettings Threats => Set.Threats;
    public CreativeSettings Creative => Set.Creative;
    public TutorialSettings Tutorial => Set.Tutorial;
    public LivestockSettings Livestock => Set.Livestock;
    public WorgSettings Worgs => Set.Worgs;
    public AnimalDef Animal(string id) => _animals[id];
    public DiplomacySettings Diplomacy => Set.Diplomacy;
    public IReadOnlyList<FactionDef> Factions => Set.Diplomacy.Factions;
    public CombosSettings CombosSettings => Set.Combos;
    public ConditionSettings Condition => Set.Condition;
    /// <summary>Levels of difficulty, from the easiest.</summary>
    public IReadOnlyList<DifficultyDef> Difficulties => Set.Difficulty.Levels;
    public DifficultyDef DefaultDifficulty => Difficulty(Set.Difficulty.Default);
    public DifficultyDef Difficulty(string id) =>
        Set.Difficulty.Levels.FirstOrDefault(d => d.Id == id) ?? throw new KeyNotFoundException($"Unknown difficulty '{id}'.");
    /// <summary>Days the building takes to wear out completely; 0 = it never wears.</summary>
    public double WearDaysOf(BuildingDef def) => def.WearDays ?? Set.Condition.WearDays;
    /// <summary>Building combinations (empty when disabled).</summary>
    public IReadOnlyList<ComboDef> Combos => Set.Combos.Enabled ? Set.Combos.Combos : [];
    public ComboDef Combo(string id) => Set.Combos.Combos.First(c => c.Id == id);

    public static DefDatabase LoadFromDirectory(string directory)
    {
        var terrain = Read<TerrainFileModel>(directory, TerrainFile);
        var resources = Read<ResourcesFileModel>(directory, ResourcesFile);
        var buildings = Read<BuildingsFileModel>(directory, BuildingsFile);
        var races = Read<RacesFileModel>(directory, RacesFile);
        var crops = Read<CropsFileModel>(directory, CropsFile);
        return new DefDatabase(new DefSet
        {
            Terrains = terrain.Terrains,
            ResourceCategories = resources.Categories,
            Resources = resources.Resources,
            Categories = buildings.Categories,
            Buildings = buildings.Buildings,
            Roads = buildings.Roads,
            Trails = buildings.Trails,
            Races = races.Races,
            WorldGen = Read<WorldGenSettings>(directory, WorldGenFile),
            Population = Read<PopulationSettings>(directory, PopulationFile),
            Start = Read<StartSettings>(directory, StartFile),
            Recipes = Read<RecipesFileModel>(directory, RecipesFile).Recipes,
            Needs = Read<NeedsSettings>(directory, NeedsFile),
            Calendar = Read<CalendarSettings>(directory, CalendarFile),
            Climate = Read<ClimateSettings>(directory, ClimateFile),
            Crops = crops.Crops,
            Soil = crops.Soil,
            Storing = resources.Storing,
            Techs = Read<TechsFileModel>(directory, TechsFile).Techs,
            Trade = Read<TradeSettings>(directory, TradeFile),
            Military = Read<MilitarySettings>(directory, MilitaryFile),
            Threats = Read<ThreatSettings>(directory, ThreatsFile),
            Creative = Read<CreativeSettings>(directory, CreativeFile),
            Diplomacy = Read<DiplomacySettings>(directory, DiplomacyFile),
            Combos = Read<CombosSettings>(directory, CombosFile),
            Condition = Read<ConditionSettings>(directory, ConditionFile),
            Difficulty = Read<DifficultySettings>(directory, DifficultyFile),
            Skills = Read<SkillsSettings>(directory, SkillsFile),
            Tutorial = Read<TutorialSettings>(directory, TutorialFile),
            Livestock = Read<LivestockSettings>(directory, LivestockFile),
            Worgs = Read<WorgSettings>(directory, WorgsFile),
            Law = Read<LawSettings>(directory, LawFile),
        });
    }

    private static T Read<T>(string directory, string file)
    {
        var path = Path.Combine(directory, file);
        if (!File.Exists(path)) throw new DefValidationException([$"{file}: file not found at '{path}'"]);
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions)
                   ?? throw new DefValidationException([$"{file}: empty document"]);
        }
        catch (JsonException ex)
        {
            throw new DefValidationException([$"{file}: {ex.Message}"]);
        }
    }

    public int TerrainIndexOf(string id) => _terrainIndex[id];
    public bool TryGetTerrainIndex(string id, out int index) => _terrainIndex.TryGetValue(id, out index);
    public TerrainDef Terrain(int index) => Set.Terrains[index];
    public BuildingDef Building(string id) => _buildings[id];
    public bool TryGetBuilding(string id, out BuildingDef def) => _buildings.TryGetValue(id, out def!);
    public RoadDef Road(string id) => _roads[id];
    public bool TryGetRoad(string id, out RoadDef def) => _roads.TryGetValue(id, out def!);
    public ResourceDef Resource(string id) => _resources[id];
    public bool HasResource(string id) => _resources.ContainsKey(id);
    public RaceDef Race(string id) => _races[id];
    public bool TryGetResource(string id, out ResourceDef def) => _resources.TryGetValue(id, out def!);
    /// <summary>All that comes out of a building: what it gathers, grows, makes, or what its herd gives.</summary>
    public IEnumerable<string> GoodsOf(BuildingDef b)
    {
        var all = new List<string>();
        if (b.Harvest is { } h) all.Add(h.Resource);
        if (b.Farming is not null) all.AddRange(Crops.Select(c => c.Resource));
        all.AddRange(RecipesFor(b.Id).SelectMany(r => r.Outputs.Keys));
        if (b.Herding is not null)
        {
            if (Livestock.Kinds.Any(k => k.Milk > 0)) all.Add(Livestock.Milk.Resource);
            if (Livestock.Kinds.Any(k => k.Wool > 0)) all.Add(Livestock.Wool.Resource);
            if (Livestock.Herded.Any(k => k.Meat > 0)) all.Add(Livestock.Slaughter.Meat);
            if (Livestock.Herded.Any(k => k.Hides > 0)) all.Add(Livestock.Slaughter.Hides);
            if (Livestock.Herded.Any(k => k.Tallow > 0)) all.Add(Livestock.Slaughter.Tallow);
        }
        return all.Distinct();
    }

    /// <summary>Room in a workshop for what it works on: two cycles of inputs (one being worked, one fetched), or a load of each of them.</summary>
    public static int InputRoom(IReadOnlyCollection<RecipeDef> recipes, int carry) =>
        Math.Max(recipes.Max(r => r.Inputs.Values.Sum()) * 2, carry * Math.Max(1, recipes.SelectMany(r => r.Inputs.Keys).Distinct().Count()));

    /// <summary>The recipes a building runs, in file order; none for non-production buildings.</summary>
    public IReadOnlyList<RecipeDef> RecipesFor(string buildingId) => _recipesByBuilding.TryGetValue(buildingId, out var all) ? all : [];
    public int NeedIndex(string id) => _needIndex[id];
    public bool TryGetNeedIndex(string id, out int index) => _needIndex.TryGetValue(id, out index);
    public CropDef Crop(string id) => _crops[id];
    public bool TryGetCrop(string id, out CropDef def) => _crops.TryGetValue(id, out def!);
    public TechDef Tech(string id) => _techs[id];
    public bool TryGetTech(string id, out TechDef def) => _techs.TryGetValue(id, out def!);
    public UnitDef Unit(string id) => _units[id];
    public bool TryGetUnit(string id, out UnitDef def) => _units.TryGetValue(id, out def!);
    public EnemyDef Enemy(string id) => _enemies[id];
    public DiseaseDef Disease(string id) => _diseases[id];
    public SkillsSettings Skills => Set.Skills;
    public DeedDef? Deed(string id) => Set.Skills.Deeds.FirstOrDefault(d => d.Id == id);
    public SkillDef? Skill(string id) => _skills.GetValueOrDefault(id);
    /// <summary>The trade practised in a building, null if there is none.</summary>
    public SkillDef? SkillOf(string buildingId) => _skillByBuilding.GetValueOrDefault(buildingId);
    /// <summary>The builders' trade.</summary>
    public SkillDef? ConstructionSkill { get; }

    /// <summary>First day of a season within the year (0-based).</summary>
    public int SeasonStartDay(int season) => Seasons.Take(season).Sum(s => s.Days);

    /// <summary>
    /// Position in the year, 0..1 from the first day of the first season: the day and the share of
    /// it gone. A season fixed in creative mode stands at its middle.
    /// </summary>
    public double YearPosition(long day, double dayFraction, int? fixedSeason = null)
    {
        double d = fixedSeason is { } s
            ? SeasonStartDay(s) + Seasons[s].Days / 2.0
            : day % Calendar.DaysPerYear + Math.Clamp(dayFraction, 0, 1);
        return d / Calendar.DaysPerYear % 1.0;
    }

    /// <summary>How much of a need a grown person uses up in a whole day: less than while awake, as it falls slower in one's sleep. For reckoning ahead.</summary>
    public double NeedPerDay(string needId)
    {
        var (perDay, sleep) = (Needs[NeedIndex(needId)].DecayPerDay, Population.Sleep);
        if (!sleep.Enabled) return perDay;
        var night = 1 - sleep.Bed.Average() + sleep.Wake.Average();
        return perDay * (1 - night * (1 - sleep.NeedDecay.GetValueOrDefault(needId, 1)));
    }

    /// <summary>
    /// Time of day, 0..1 (0 = midnight, 0.5 = noon), of a game time in seconds: the calendar's
    /// day starts at <see cref="CalendarSettings.DayStart"/>. A creative phase stands still at its
    /// moment of the season's day (<see cref="PhaseAt"/>).
    /// </summary>
    public double DayPosition(double gameSeconds, double yearPosition, DayPhase? fixedPhase = null) =>
        fixedPhase is { } phase
            ? PhaseAt(phase, yearPosition)
            : ((Calendar.DayStart + gameSeconds / Calendar.SecondsPerDay) % 1.0 + 1.0) % 1.0;

    /// <summary>
    /// Share of the day the sun is up at a position in the year: each season's daylight holds at its
    /// middle and eases (cosine) into the next one's, so the days lengthen and shorten smoothly.
    /// </summary>
    public double Daylight(double yearPosition)
    {
        var day = ((yearPosition % 1.0) + 1.0) % 1.0 * Calendar.DaysPerYear;
        var n = Seasons.Count;
        double Middle(int i) => SeasonStartDay(i) + Seasons[i].Days / 2.0;
        for (var i = 0; i < n; i++)
        {
            var from = Middle(i);
            var j = (i + 1) % n;
            var to = Middle(j) + (j == 0 ? Calendar.DaysPerYear : 0);
            var d = day < from ? day + Calendar.DaysPerYear : day;
            if (d >= from && d < to)
            {
                var t = (d - from) / (to - from);
                var ease = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                return Seasons[i].Daylight + (Seasons[j].Daylight - Seasons[i].Daylight) * ease;
            }
        }
        return Seasons[0].Daylight;
    }

    /// <summary>Sunrise and sunset (times of day, 0..1) at a position in the year, around noon.</summary>
    public (double Sunrise, double Sunset) SunTimes(double yearPosition)
    {
        var half = Daylight(yearPosition) / 2;
        return (0.5 - half, 0.5 + half);
    }

    /// <summary>The moment of the day a creative phase shows: just after sunrise, late morning, just before sunset, midnight.</summary>
    public double PhaseAt(DayPhase phase, double yearPosition)
    {
        var (rise, set) = SunTimes(yearPosition);
        return phase switch
        {
            DayPhase.Dawn => rise + 0.015,
            DayPhase.Day => 0.45,
            DayPhase.Dusk => set - 0.015,
            _ => 0.0,
        };
    }

    /// <summary>Whether a weather can happen in a season (its chance there is above zero).</summary>
    public bool WeatherPossible(int weather, int season) => Weather[weather].Chance.GetValueOrDefault(Seasons[season].Id) > 0;

    /// <summary>
    /// Whether snow can lie in a season: some weather there brings snow, or the season melts it
    /// slower than in a day (spring keeps the winter's snow for a while; summer does not).
    /// </summary>
    public bool SnowCanLie(int season) =>
        Seasons[season].Snow > -1 || Enumerable.Range(0, Weather.Count).Any(w => WeatherPossible(w, season) && Seasons[season].Snow + Weather[w].Snow > 0);

    /// <summary>Season of a 0-based game day.</summary>
    public int SeasonIndexOfDay(long day)
    {
        var d = (int)(day % Calendar.DaysPerYear);
        for (var i = 0; i < Seasons.Count; i++)
        {
            if (d < Seasons[i].Days) return i;
            d -= Seasons[i].Days;
        }
        return Seasons.Count - 1;
    }

    /// <summary>Which day of its season a 0-based game day is (1 = the first).</summary>
    public int DayOfSeason(long day) => (int)(day % Calendar.DaysPerYear) - SeasonStartDay(SeasonIndexOfDay(day)) + 1;

    private static List<string> Validate(DefSet s)
    {
        var errors = new List<string>();
        var colour = ColourRegex();

        CheckUniqueIds(s.Terrains.Select(t => t.Id), "terrain", errors);
        CheckUniqueIds(s.ResourceCategories.Select(c => c.Id), "resource category", errors);
        CheckUniqueIds(s.Resources.Select(r => r.Id), "resource", errors);
        CheckUniqueIds(s.Categories.Select(c => c.Id), "category", errors);
        CheckUniqueIds(s.Buildings.Select(b => b.Id), "building", errors);
        CheckUniqueIds(s.Roads.Select(r => r.Id), "road", errors);
        CheckUniqueIds(s.Races.Select(r => r.Id), "race", errors);

        // ----- Terrain -----
        if (s.Terrains.Count == 0) errors.Add("terrain: at least one terrain is required");
        if (s.Terrains.Count > 255) errors.Add("terrain: at most 255 terrains are supported");
        foreach (var t in s.Terrains)
        {
            if (!colour.IsMatch(t.Color)) errors.Add($"terrain '{t.Id}': colour '{t.Color}' is not #RRGGBB");
            if (t.Walkable && t.MoveCost <= 0) errors.Add($"terrain '{t.Id}': moveCost must be positive");
        }
        var terrainIds = s.Terrains.Select(t => t.Id).ToHashSet();

        // ----- Resources -----
        var resourceCategoryIds = s.ResourceCategories.Select(c => c.Id).ToHashSet();
        foreach (var r in s.Resources)
        {
            if (!resourceCategoryIds.Contains(r.Category)) errors.Add($"resource '{r.Id}': unknown category '{r.Category}'");
            if (!colour.IsMatch(r.Color)) errors.Add($"resource '{r.Id}': colour '{r.Color}' is not #RRGGBB");
            if (r.BurnDays is < 0 or > 10) errors.Add($"resource '{r.Id}': burnDays must be within 0..10");
        }
        var resourceIds = s.Resources.Select(r => r.Id).ToHashSet();

        // ----- Buildings -----
        var categoryIds = s.Categories.Select(c => c.Id).ToHashSet();
        foreach (var b in s.Buildings)
        {
            if (!categoryIds.Contains(b.Category)) errors.Add($"building '{b.Id}': unknown category '{b.Category}'");
            if (b.Width <= 0 || b.Depth <= 0) errors.Add($"building '{b.Id}': width and depth must be positive");
            if (!colour.IsMatch(b.Color)) errors.Add($"building '{b.Id}': colour '{b.Color}' is not #RRGGBB");
            if (string.IsNullOrWhiteSpace(b.Name)) errors.Add($"building '{b.Id}': name is required");
            foreach (var (res, amount) in b.Cost)
            {
                if (!resourceIds.Contains(res)) errors.Add($"building '{b.Id}': cost uses unknown resource '{res}'");
                if (amount <= 0) errors.Add($"building '{b.Id}': cost of '{res}' must be positive");
            }
            if (b.BuildWork < 0) errors.Add($"building '{b.Id}': buildWork must not be negative");
            if (b.Workers < 0 || b.StorageCapacity < 0 || b.Beds < 0) errors.Add($"building '{b.Id}': workers, storageCapacity and beds must not be negative");
            if (b.Harvest is { } h)
            {
                if (!resourceIds.Contains(h.Resource)) errors.Add($"building '{b.Id}': harvests unknown resource '{h.Resource}'");
                if (h.Radius <= 0 || h.WorkTime <= 0 || h.AmountPerTrip <= 0) errors.Add($"building '{b.Id}': harvest radius, workTime and amountPerTrip must be positive");
                if (b.Workers <= 0) errors.Add($"building '{b.Id}': a harvesting building needs workers");
                if (h.Hunting && s.WorldGen.Wildlife.PerCell <= 0) errors.Add($"building '{b.Id}': hunts, but worldgen has no wildlife");
                if (h.Fishing && s.WorldGen.Fish is { PerCell: <= 0 } or { Reach: <= 0 }) errors.Add($"building '{b.Id}': fishes, but worldgen has no fish");
                if (new[] { h.Hunting, h.Mowing, h.Fishing }.Count(x => x) > 1) errors.Add($"building '{b.Id}': hunts, mows or fishes, one of them");
            }
        }
        var buildingIds = s.Buildings.Select(b => b.Id).ToHashSet();

        ValidateLivestock(s, resourceIds, errors);
        ValidateWorgs(s, resourceIds, errors);
        ValidateLaw(s.Law, errors);
        if (s.Tutorial.Steps.Count > 0)
        {
            if (s.Difficulty.Levels.All(l => l.Id != s.Tutorial.Difficulty)) errors.Add($"tutorial: unknown difficulty '{s.Tutorial.Difficulty}'");
            if (s.Races.All(r => r.Id != s.Tutorial.Race)) errors.Add($"tutorial: unknown race '{s.Tutorial.Race}'");
            foreach (var dup in s.Tutorial.Steps.GroupBy(x => x.Id).Where(g => g.Count() > 1)) errors.Add($"tutorial: step '{dup.Key}' is there twice");
        }
        foreach (var step in s.Tutorial.Steps)
        {
            if (step.Id.Length == 0 || step.Title.Length == 0 || step.Text.Length == 0) errors.Add($"tutorial step '{step.Id}': needs id, title and text");
            foreach (var goal in step.Goals)
            {
                if (goal.Count <= 0) errors.Add($"tutorial step '{step.Id}': the count of '{goal.Id}' must be positive");
                if (!(goal.OfBuilding ? buildingIds : resourceIds).Contains(goal.Id)) errors.Add($"tutorial step '{step.Id}': unknown {(goal.OfBuilding ? "building" : "resource")} '{goal.Id}'");
            }
        }

        foreach (var r in s.Roads)
        {
            if (r.Cost.Count > 1 || r.Cost.Count == 1 && r.LayTime <= 0) errors.Add($"road '{r.Id}': costs one kind of goods at most, with a layTime > 0");
            if (r.Width <= 0) errors.Add($"road '{r.Id}': width must be positive");
            if (r.MinLength <= 0 || r.MaxLength < r.MinLength) errors.Add($"road '{r.Id}': need 0 < minLength <= maxLength");
            if (!colour.IsMatch(r.Color)) errors.Add($"road '{r.Id}': colour '{r.Color}' is not #RRGGBB");
            if (r.SpeedMultiplier <= 0) errors.Add($"road '{r.Id}': speedMultiplier must be positive");
            foreach (var (res, n) in r.Cost)
                if (n <= 0 || s.Resources.All(x => x.Id != res)) errors.Add($"road '{r.Id}': cost needs known goods and positive amounts, not '{res}'");
        }
        var trails = s.Trails;
        if (trails.Tread < 0 || trails.Cart < 0 || trails.Fade < 0 || trails.Keep < 0 || trails.Hoof < 0 || trails.RoadTread < 0 || trails.RoadFade < 0) errors.Add("trails: tread, cart, hoof, fade, keep, roadTread and roadFade must not be negative");
        if (trails.Speed.Count != trails.Stages.Count || trails.Speed.Any(x => x < 1)) errors.Add("trails: every stage needs a speed of 1 or more");
        if (trails.Stages.Any(x => x is <= 0 or > 1) || trails.Stages.Zip(trails.Stages.Skip(1)).Any(p => p.First >= p.Second) || trails.Stages.Any(x => x <= trails.Keep)) errors.Add("trails: stages must rise within (keep, 1]");
        if (s.Roads.Count == 0) errors.Add("road: at least one road type is required");

        // ----- Races -----
        if (s.Races.Count == 0) errors.Add("race: at least one race is required");
        foreach (var r in s.Races)
        {
            foreach (var (key, names) in new[] { ("maleNames", r.MaleNames), ("femaleNames", r.FemaleNames) })
            {
                if (names.Count == 0) errors.Add($"race '{r.Id}': {key} list is empty");
                if (names.Distinct().Count() != names.Count || names.Any(string.IsNullOrWhiteSpace)) errors.Add($"race '{r.Id}': {key} must be filled and different");
            }
            if (r.SpeedMultiplier <= 0) errors.Add($"race '{r.Id}': speedMultiplier must be positive");
            if (!colour.IsMatch(r.Color)) errors.Add($"race '{r.Id}': colour '{r.Color}' is not #RRGGBB");
            if (r.HpMultiplier <= 0 || r.AttackMultiplier <= 0) errors.Add($"race '{r.Id}': hpMultiplier and attackMultiplier must be positive");
            foreach (var (key, x) in r.WorkSpeed)
            {
                if (key != "construction" && s.Buildings.All(b => b.Id != key) && s.Categories.All(c => c.Id != key))
                    errors.Add($"race '{r.Id}': workSpeed key '{key}' is not a building, a category or 'construction'");
                if (x <= 0) errors.Add($"race '{r.Id}': workSpeed '{key}' must be positive");
            }
            foreach (var (key, x) in r.NeedRates)
            {
                if (s.Needs.Needs.All(n => n.Id != key)) errors.Add($"race '{r.Id}': needRates key '{key}' is not a need");
                if (x < 0) errors.Add($"race '{r.Id}': needRates '{key}' must not be negative");
            }
            foreach (var (key, x) in r.Appearances)
            {
                if (AppearanceTypes.All.All(a => AppearanceTypes.Key(a) != key))
                    errors.Add($"race '{r.Id}': appearances key '{key}' is not masculine, feminine or neutral");
                if (x < 0) errors.Add($"race '{r.Id}': appearances '{key}' must not be negative");
            }
            if (AppearanceTypes.All.Sum(a => AppearanceTypes.Weight(r, a)) <= 0)
                errors.Add($"race '{r.Id}': appearances weights add up to zero");
        }
        if (s.Races.All(r => r.Id != s.Start.Race)) errors.Add($"start: unknown race '{s.Start.Race}'");

        // ----- World generation -----
        var w = s.WorldGen;
        foreach (var game in new[] { w.Wildlife, w.Fish })
        if (game.Square <= 0 || game.PerCell < 0 || game.Growth is < 0 or > 1 || game.Wander is < 0 or > 1 || game.Leave is < 0 or >= 1 || game.SlowestHunt is <= 0 or > 1 || game.IceTime < 1 || game.Reach < 0)
            errors.Add("worldgen: wildlife and fish need square > 0, perCell >= 0, growth and wander in 0..1, leave in 0..<1, slowestHunt in 0<..1 and iceTime >= 1");
        if (w.Width < 16 || w.Height < 16) errors.Add("worldgen: map must be at least 16x16 cells");
        if (w.CellSize <= 0) errors.Add("worldgen: cellSize must be positive");
        if (w.Elevation.Octaves <= 0 || w.Moisture.Octaves <= 0) errors.Add("worldgen: octaves must be positive");
        if (w.Elevation.Scale <= 0 || w.Moisture.Scale <= 0) errors.Add("worldgen: noise scale must be positive");
        var l = w.Levels;
        if (!(l.DeepWater <= l.Water && l.Water <= l.Beach && l.Beach <= l.Hills && l.Hills <= l.Mountain))
            errors.Add("worldgen: levels must satisfy deepWater <= water <= beach <= hills <= mountain");
        if (w.StartAreaSize <= 0) errors.Add("worldgen: startAreaSize must be positive");

        var m = w.Terrain;
        foreach (var (band, id) in new[]
                 {
                     ("deepWater", m.DeepWater), ("water", m.Water), ("beach", m.Beach), ("grass", m.Grass),
                     ("forest", m.Forest), ("hills", m.Hills), ("mountain", m.Mountain), ("river", m.River),
                 })
        {
            if (!terrainIds.Contains(id)) errors.Add($"worldgen: terrain.{band} refers to unknown terrain '{id}'");
        }
        if (w.Marsh is { } marsh)
        {
            if (!terrainIds.Contains(m.Marsh)) errors.Add($"worldgen: terrain.marsh refers to unknown terrain '{m.Marsh}'");
            if (marsh.MaxElevation < l.Beach || marsh.MaxElevation > l.Hills)
                errors.Add("worldgen: marsh.maxElevation must lie between levels.beach and levels.hills");
        }
        foreach (var d in w.Deposits)
        {
            if (!resourceIds.Contains(d.Resource)) errors.Add($"worldgen: deposit uses unknown resource '{d.Resource}'");
            if (!terrainIds.Contains(d.Terrain)) errors.Add($"worldgen: deposit uses unknown terrain '{d.Terrain}'");
            if (d.DepletedTerrain is not null && !terrainIds.Contains(d.DepletedTerrain))
                errors.Add($"worldgen: deposit depletedTerrain '{d.DepletedTerrain}' is unknown");
            if (d.Chance is < 0 or > 1) errors.Add($"worldgen: deposit '{d.Resource}' chance must be within 0..1");
            if (d.Amount is <= 0 or > ushort.MaxValue) errors.Add($"worldgen: deposit '{d.Resource}' amount must be 1..65535");
        }
        if (w.Deposits.Select(d => (d.Terrain, d.Resource)).Distinct().Count() != w.Deposits.Count)
            errors.Add("worldgen: duplicate deposit rule (same terrain and resource)");
        foreach (var g in w.Deposits.GroupBy(d => d.Terrain).Where(g => g.Sum(d => d.Chance) > 1 + 1e-9))
            errors.Add($"worldgen: deposit chances on terrain '{g.Key}' add up to more than 1");

        // ----- Population and start -----
        var p = s.Population;
        if (p.WalkSpeed <= 0) errors.Add("population: walkSpeed must be positive");
        if (p.CarryCapacity <= 0) errors.Add("population: carryCapacity must be positive");
        if (p.Life.DaysPerYear <= 0) errors.Add("population: life.daysPerYear must be positive");
        foreach (var (key, ages) in new[] { ("newcomerAge", p.Life.NewcomerAge), ("kinAge", p.Life.KinAge) })
            if (ages.Count != 2 || ages[0] < 1 || ages[1] < ages[0]) errors.Add($"population: life.{key} must be [from, to] with 1 <= from <= to");
        if (p.Life.NursedAge < 0 || p.Life.AdultAge < p.Life.NursedAge || p.Life.NewcomerAge is [var youngest, ..] && youngest < p.Life.AdultAge)
            errors.Add("population: life needs 0 <= nursedAge <= adultAge <= newcomerAge");
        if (p.Life.NewbornFood is < 0 or > 1) errors.Add("population: life.newbornFood must be within 0..1");
        var fam = p.Family;
        foreach (var (key, ages) in new[] { ("matchAge", fam.MatchAge), ("bearingAge", fam.BearingAge) })
            if (ages.Count != 2 || ages[0] < p.Life.AdultAge || ages[1] < ages[0]) errors.Add($"population: family.{key} must be [from, to] of grown-ups");
        foreach (var (key, x) in new[] { ("matchPerDay", fam.MatchPerDay), ("minMood", fam.MinMood), ("weddingMood", fam.WeddingMood), ("conceivePerDay", fam.ConceivePerDay),
                     ("birthRisk", fam.BirthRisk), ("birthRiskHelped", fam.BirthRiskHelped), ("riskIsMothers", fam.RiskIsMothers), ("namesakeChance", fam.NamesakeChance) })
            if (x is < 0 or > 1) errors.Add($"population: family.{key} must be within 0..1");
        if (fam.PregnancyDays <= 0 || fam.BetrothalDays < 0 || fam.RestDays < 0 || fam.LyingInDays < 0 || fam.WeddingTime < 0 || fam.WeddingMoodDays < 0 || fam.FeastFoodDays < 0 || fam.MaxChildren < 0 || fam.MaxAgeGap < 0)
            errors.Add("population: family times and numbers must not be negative");
        if (fam.FeastSeason.Length > 0 && s.Climate.Seasons.All(x => x.Id != fam.FeastSeason)) errors.Add($"population: family.feastSeason '{fam.FeastSeason}' is unknown");
        foreach (var gift in fam.Blessing)
            if (s.Resources.All(r => r.Id != gift)) errors.Add($"population: family.blessing: unknown resource '{gift}'");
        var kid = p.Childhood;
        if (kid.OutTime is not [>= 0 and var morning, <= 1 and var evening] || evening < morning) errors.Add("population: childhood.outTime must be [from, to] within 0..1");
        if (kid.PlayRadius <= 0 || kid.PlayTime <= 0 || kid.ForageTime <= 0 || kid.ForageAmount <= 0 || kid.ChorePauseDays <= 0) errors.Add("population: childhood radii, times and amounts must be positive");
        if (kid.PlayValue is < 0 or > 1 || kid.WaterBrought is < 0 or >= 1 || kid.LonelyGrief < 0 || kid.FriendsWithin < 0 || kid.ChoreRadius < 0 || kid.RunToCarer < 0) errors.Add("population: a childhood number is out of range");
        if (kid.HelpAge < p.Life.NursedAge || kid.HelpAge > p.Life.AdultAge) errors.Add("population: childhood.helpAge must be between nursedAge and adultAge");
        if (kid.Enabled)
        {
            foreach (var need in new[] { kid.PlayNeed, kid.WaterNeed })
                if (s.Needs.Needs.All(n => n.Id != need)) errors.Add($"population: childhood: unknown need '{need}'");
            if (s.Resources.All(r => r.Id != kid.Forage)) errors.Add($"population: childhood.forage: unknown resource '{kid.Forage}'");
            foreach (var id in kid.IndoorWeather)
                if (s.Climate.Weather.All(x => x.Id != id)) errors.Add($"population: childhood.indoorWeather: unknown weather '{id}'");
        }
        var old = p.OldAge;
        if (old.From <= p.Life.AdultAge || old.Full <= old.From) errors.Add("population: oldAge needs adultAge < from < full");
        if (old.Lifespan is not [var soonest, var latest] || soonest < old.From || latest < soonest) errors.Add("population: oldAge.lifespan must be [from, to], not before oldAge.from");
        if (new[] { old.WalkSpeed, old.HeavyWork, old.LightWork }.Any(x => x is <= 0 or > 1) || old.Teaching < 1 || old.FadingDays <= 0 || old.Grief is < 0 or > 1
            || old.FarewellTime <= 0 || old.FarewellGrief is < 0 or > 1 || old.CouncilSize < 0 || old.CouncilMood < 0 || old.AgeingShare is <= 0 or > 1 || old.AgeingWarnDays <= 0) errors.Add("population: an oldAge number is out of range");
        var hours = p.Evening;
        if (hours.Enabled)
        {
            if (hours.From is not [var first, var last] || first <= 0 || last < first || last >= p.Sleep.Bed[0]) errors.Add("population: evening.from must be [from, to] before bedtime");
            if (hours.Reach <= 0 || hours.TaleReach <= 0 || hours.TavernSeats < 0 || hours.FireWood < 0 || hours.FireWood > p.CarryCapacity || hours.FuelKept < 0 || hours.FireCompany < 1 || hours.FireEveryDays < 1
                || hours.LastsDays <= 0 || hours.TaleLearning < 1 || hours.Look <= 0 || new[] { hours.OutBelow, hours.DayPleasure, hours.TooHungry }.Concat(hours.Mood.Values).Concat(hours.Leisure.Values).Any(x => x is < 0 or > 1))
                errors.Add("population: an evening number is out of range");
            foreach (var key in hours.Mood.Keys.Concat(hours.Leisure.Keys).Where(k => k is not ("supper" or "tavern" or "fire" or "tale")).Distinct()) errors.Add($"population: evening: unknown kind '{key}'");
            if (s.Resources.All(r => r.Id != hours.Fuel)) errors.Add($"population: evening.fuel: unknown resource '{hours.Fuel}'");
        }
        var shift = p.NightWork;
        if (shift.Enabled)
        {
            if (shift.Wood < 1 || shift.Wood > p.CarryCapacity || shift.LightDays is <= 0 or > 1 || shift.FuelKept < 0 || shift.WorkSpeed is <= 0 or > 1 || shift.FirePerDay is < 0 or > 1 || shift.TiredFire < 1)
                errors.Add("population: a nightWork number is out of range");
            if (s.Resources.All(r => r.Id != shift.Fuel)) errors.Add($"population: nightWork.fuel: unknown resource '{shift.Fuel}'");
            if (shift.Candles is { Resource.Length: > 0 } light && (s.Resources.All(r => r.Id != light.Resource) || light.Amount < 1 || light.Amount > p.CarryCapacity || light.WorkSpeed is <= 0 or > 1 || light.Fire is < 0 or > 1))
                errors.Add("population: nightWork.candles need a known resource and numbers in range");
            foreach (var b in s.Buildings.Where(b => b.NightShift && s.Recipes.All(r => r.Building != b.Id))) errors.Add($"building '{b.Id}': only a workshop with a recipe can have a nightShift");
        }
        var sleep = p.Sleep;
        if (sleep.Bed is not [var soon, var late] || sleep.Wake is not [var early, var lazy] || early < 0 || lazy < early || soon <= lazy || late < soon || late >= 1 || sleep.Spread < 0 || sleep.Spread > early || late + sleep.Spread >= 1)
            errors.Add("population: sleep.bed and sleep.wake must be [from, to] within the evening and the morning");
        if (sleep.TirePerDay <= 0 || sleep.SleepPerDay <= 0 || sleep.Nap <= 0 || sleep.DayPace <= 0 || sleep.NightmareDays < 0 || sleep.WarnDays <= 0
            || new[] { sleep.Rough, sleep.Cold, sleep.Nightmare, sleep.TiredWork, sleep.TiredBelow, sleep.GetsUp, sleep.Post, sleep.TiredFight }.Any(x => x is <= 0 or > 1)
            || new[] { sleep.Collapse, sleep.TiredMood, sleep.PostTired, sleep.PostTiredNight, sleep.WakesBelow, sleep.NightmareChance, sleep.GoodMorning, sleep.WarnShare }.Any(x => x is < 0 or > 1)
            || sleep.Collapse >= sleep.GetsUp) errors.Add("population: a sleep number is out of range");
        CheckNeedFactors("population: sleep", sleep.NeedDecay, s.Needs.Needs.Select(n => n.Id).ToHashSet(), errors);
        if (p.TemperPace is < 0 or > 1) errors.Add("population: temperPace must be within 0..1");
        foreach (var n in p.Nicknames)
        {
            if (n.Id.Length == 0 || p.Nicknames.Count(y => y.Id == n.Id) > 1) errors.Add($"nickname '{n.Id}': needs an id of its own");
            if (n.PerDay is < 0 or > 1 || n.Names.Count == 0 || n.Names.Any(x => x.Count != 2 || x.Any(string.IsNullOrWhiteSpace))) errors.Add($"nickname '{n.Id}': needs perDay within 0..1 and names [man, woman]");
        }
        var sk = s.Skills;
        if (sk.JourneymanDays <= 0 || sk.MasterDays <= sk.JourneymanDays) errors.Add("skills: needs 0 < journeymanDays < masterDays");
        if (sk.JourneymanSpeed < 1 || sk.MasterSpeed < sk.JourneymanSpeed) errors.Add("skills: needs 1 <= journeymanSpeed <= masterSpeed");
        if (sk.BesideMaster < 1 || sk.WithoutMaster is <= 0 or > 1) errors.Add("skills: besideMaster must be at least 1, withoutMaster within (0, 1]");
        if (sk.LessonTime <= 0 || sk.LessonPauseDays <= 0 || sk.LessonWorth < 0 || sk.PupilsPerMaster < 0 || sk.RenameAfterDays < 0) errors.Add("skills: lesson and renaming numbers must not be negative");
        if (sk.Enabled && (sk.ApprenticeAge < p.Life.NursedAge || sk.ApprenticeAge > p.Life.AdultAge)) errors.Add("skills: apprenticeAge must be between nursedAge and adultAge");
        if (sk.Skills.Count(x => x.Construction) > 1) errors.Add("skills: only one trade can be the builders'");
        if (sk.SecretGenerations < 0 || sk.SecretBonus is < 0 or > 1 || sk.SkilledNewcomers is < 0 or > 1) errors.Add("skills: secretGenerations must not be negative, secretBonus and skilledNewcomers must be within 0..1");
        foreach (var x in sk.Deeds)
        {
            if (x.Id.Length == 0 || sk.Deeds.Count(y => y.Id == x.Id) > 1) errors.Add($"deed '{x.Id}': needs an id of its own");
            if (x.Times < 1 || x.Names.Count == 0 || x.Names.Any(n => n.Count != 3 || n.Any(string.IsNullOrWhiteSpace))) errors.Add($"deed '{x.Id}': needs times and names [family, man, woman]");
            foreach (var e in x.Enemies.Where(e => s.Threats.Enemies.All(d => d.Id != e))) errors.Add($"deed '{x.Id}': unknown enemy '{e}'");
        }
        foreach (var x in sk.Skills)
        {
            if (x.Id.Length == 0 || sk.Skills.Count(y => y.Id == x.Id) > 1) errors.Add($"skill '{x.Id}': needs an id of its own");
            if (x.Master.Count != 2 || x.Names.Count == 0 || x.Names.Any(n => n.Count != 3 || n.Any(string.IsNullOrWhiteSpace))) errors.Add($"skill '{x.Id}': needs master [man, woman] and names [family, man, woman]");
            foreach (var b in x.Buildings)
            {
                if (s.Buildings.All(d => d.Id != b)) errors.Add($"skill '{x.Id}': unknown building '{b}'");
                if (sk.Skills.Sum(y => y.Buildings.Count(o => o == b)) > 1) errors.Add($"skill '{x.Id}': building '{b}' belongs to several trades");
            }
        }
        if (p.MinBuilders < 0) errors.Add("population: minBuilders must not be negative");
        if (p.MaxBuildersPerSite <= 0) errors.Add("population: maxBuildersPerSite must be positive");
        if (p.InteractDistance <= 0) errors.Add("population: interactDistance must be positive");
        if (p.IdleWait <= 0) errors.Add("population: idleWait must be positive");
        if (p.DemolishRefund is < 0 or > 1) errors.Add("population: demolishRefund must be within 0..1");

        if (s.Difficulty.Levels.All(d => d.Id != s.Difficulty.Default)) errors.Add($"difficulty: unknown default '{s.Difficulty.Default}'");
        foreach (var d in s.Difficulty.Levels)
        {
            if (d.Id.Length == 0 || d.Name.Length == 0) errors.Add($"difficulty '{d.Id}': needs an id and a name");
            if (s.Difficulty.Levels.Count(x => x.Id == d.Id) > 1) errors.Add($"difficulty '{d.Id}': duplicate id");
            if (d.StartGoods < 0 || d.Harvest <= 0 || d.Hunger <= 0 || d.ThreatChance < 0 || d.RaidSize <= 0 || d.Sickness < 0) errors.Add($"difficulty '{d.Id}': factor out of range");
        }

        var st = s.Start;
        if (!s.Races.Any(r => r.Id == st.Race)) errors.Add($"start: unknown race '{st.Race}'");
        if (st.Settlers < 0) errors.Add("start: settlers must not be negative");
        foreach (var b in st.Buildings)
            if (!buildingIds.Contains(b.Id)) errors.Add($"start: unknown building '{b.Id}'");
        foreach (var (res, amount) in st.Resources)
        {
            if (!resourceIds.Contains(res)) errors.Add($"start: unknown resource '{res}'");
            if (amount < 0) errors.Add($"start: amount of '{res}' must not be negative");
        }
        if (st.Resources.Values.Sum() > 0 && !st.Buildings.Any(b => buildingIds.Contains(b.Id) && s.Buildings.First(x => x.Id == b.Id).StorageCapacity > 0))
            errors.Add("start: starting resources need at least one starting storage building");

        if (!resourceIds.Contains(p.ToolResource)) errors.Add($"population: toolResource '{p.ToolResource}' is unknown");
        if (p.ToolLifetime <= 0) errors.Add("population: toolLifetime must be positive");
        if (p.ToolBonus < 0) errors.Add("population: toolBonus must not be negative");
        if (p.ConsumeTime <= 0) errors.Add("population: consumeTime must be positive");

        // ----- Recipes -----
        CheckUniqueIds(s.Recipes.Select(r => r.Id), "recipe", errors);
        foreach (var r in s.Recipes)
        {
            if (!buildingIds.Contains(r.Building)) { errors.Add($"recipe '{r.Id}': unknown building '{r.Building}'"); continue; }
            var b = s.Buildings.First(x => x.Id == r.Building);
            if (b.Workers <= 0) errors.Add($"recipe '{r.Id}': building '{r.Building}' has no workers");
            if (b.Harvest is not null) errors.Add($"recipe '{r.Id}': building '{r.Building}' already harvests");
            if (r.Outputs.Count == 0) errors.Add($"recipe '{r.Id}': needs at least one output");
            if (r.WorkTime <= 0) errors.Add($"recipe '{r.Id}': workTime must be positive");
            foreach (var (res, n) in r.Inputs.Concat(r.Outputs))
            {
                if (!resourceIds.Contains(res)) errors.Add($"recipe '{r.Id}': unknown resource '{res}'");
                if (n <= 0) errors.Add($"recipe '{r.Id}': amount of '{res}' must be positive");
            }
            if (r.Inputs.Values.Sum() > 0 && r.Inputs.Values.Max() > p.CarryCapacity * 4)
                errors.Add($"recipe '{r.Id}': an input amount is too large to fetch");
        }

        // ----- Needs -----
        var n0 = s.Needs;
        CheckUniqueIds(n0.Needs.Select(x => x.Id), "need", errors);
        var needIds = n0.Needs.Select(x => x.Id).ToHashSet();
        foreach (var need in n0.Needs)
        {
            if (need.DecayPerDay < 0) errors.Add($"need '{need.Id}': decayPerDay must not be negative");
            if (need.SeekBelow is < 0 or > 1) errors.Add($"need '{need.Id}': seekBelow must be within 0..1");
            if (need.Weight < 0) errors.Add($"need '{need.Id}': weight must not be negative");
            if (need.AtHome && need.Kind != NeedKind.Consume) errors.Add($"need '{need.Id}': atHome applies to consume needs only");
        }
        if (n0.Needs.Count > 0 && n0.Needs.Sum(x => x.Weight) <= 0) errors.Add("needs: total weight must be positive");
        if (!needIds.Contains(n0.FoodNeed)) errors.Add($"needs: foodNeed '{n0.FoodNeed}' is unknown");
        if (n0.Health.DamagePerDay <= 0) errors.Add("needs: health.damagePerDay must be positive");
        if (n0.Health.RecoveryPerDay < 0) errors.Add("needs: health.recoveryPerDay must not be negative");
        if (n0.Health.DamageSpread is < 0 or >= 1) errors.Add("needs: health.damageSpread must be within [0, 1)");
        foreach (var need in n0.Needs)
        {
            if (need.DamagePerDay is <= 0) errors.Add($"need '{need.Id}': damagePerDay must be positive");
            if (need.LackWorkSpeed is <= 0 or > 1) errors.Add($"need '{need.Id}': lackWorkSpeed must be within (0, 1]");
        }
        if (n0.Immigration.MaxMissingFood < 0) errors.Add("needs: immigration.maxMissingFood must not be negative");
        if (n0.Outlook.HarvestDelayDays < 0 || n0.Outlook.PaceDays < 1 || n0.Outlook.ReserveDays < 0 || n0.Outlook.ThreatReserveDays < 0 || n0.Outlook.SowWarningDays < 1 || n0.Outlook.RoomWarningDays < 1 || n0.Outlook.HarvestShare is <= 0 or > 1)
            errors.Add("needs: outlook needs harvestDelayDays, reserveDays and threatReserveDays of 0 or more, paceDays and sowWarningDays of 1 or more, harvestShare within (0, 1]");
        foreach (var (id, share) in s.Population.KeptShare)
            if (s.Resources.All(r => r.Id != id) || share is <= 0 or > 0.25) errors.Add($"population: keptShare '{id}' must be a resource with a share within 0..0.25");
        if (s.Population.FinishedGoodsShare is < 0 or > 0.5 || s.Population.FoodAndGoodsShare is < 0 or > 0.5)
            errors.Add("population: finishedGoodsShare and foodAndGoodsShare must be within 0..0.5");
        if (n0.Mood.MinEfficiency is <= 0 or > 1) errors.Add("needs: mood.minEfficiency must be within (0, 1]");
        if (n0.Immigration.FamilyChance is < 0 or > 1 || n0.Immigration.FamilyAge is not [var young, var ripe] || young < p.Life.AdultAge || ripe < young
            || n0.Immigration.FamilyChildren is not [var fewest, var most] || fewest < 0 || most < fewest) errors.Add("needs: an immigration number about families is out of range");
        if (n0.Immigration.IntervalDays <= 0) errors.Add("needs: immigration.intervalDays must be positive");
        if (n0.Immigration.MaxPerArrival < 0) errors.Add("needs: immigration.maxPerArrival must not be negative");
        foreach (var r in s.Resources)
        foreach (var (need, value) in r.Needs)
        {
            if (!needIds.Contains(need)) errors.Add($"resource '{r.Id}': unknown need '{need}'");
            if (value <= 0) errors.Add($"resource '{r.Id}': value for need '{need}' must be positive");
        }
        foreach (var r in s.Resources)
        foreach (var (need, share) in r.Slows)
        {
            if (!needIds.Contains(need)) errors.Add($"resource '{r.Id}': slows unknown need '{need}'");
            if (share is <= 0 or > 1) errors.Add($"resource '{r.Id}': slows '{need}' by a share within (0, 1]");
            if (r.Needs.Count == 0) errors.Add($"resource '{r.Id}': only what is worn slows a need");
        }
        foreach (var b in s.Buildings)
        {
            foreach (var (need, value) in b.Services)
            {
                if (!needIds.Contains(need)) errors.Add($"building '{b.Id}': service for unknown need '{need}'");
                if (value <= 0) errors.Add($"building '{b.Id}': service value for '{need}' must be positive");
            }
            if (b.Services.Count > 0 && b.ServiceTime <= 0) errors.Add($"building '{b.Id}': serviceTime must be positive");
            if (b.CoverageNeed is { } cn && (!needIds.Contains(cn) || b.CoverageRadius <= 0))
                errors.Add($"building '{b.Id}': coverage needs a known need and a positive radius");
            if (b.StockLimit is < 0) errors.Add($"building '{b.Id}': stockLimit must not be negative");
        }

        // ----- Calendar -----
        var cal = s.Calendar;
        if (cal.SecondsPerDay <= 0) errors.Add("calendar: secondsPerDay must be positive");
        if (cal.DaysPerYear <= 0) errors.Add("calendar: daysPerYear must be positive");
        if (cal.StatsDays <= 0) errors.Add("calendar: statsDays must be positive");

        ValidateStage4(s, errors, colour, terrainIds, resourceIds, needIds);
        ValidateStage5(s, errors, colour, resourceIds);
        ValidateDiplomacy(s, errors, colour, resourceIds);
        ValidateCombos(s, errors);
        ValidateCondition(s, errors);

        return errors;
    }

    private static void ValidateStage4(DefSet s, List<string> errors, Regex colour, HashSet<string> terrainIds,
        HashSet<string> resourceIds, HashSet<string> needIds)
    {
        // ----- Climate -----
        var c = s.Climate;
        CheckUniqueIds(c.Seasons.Select(x => x.Id), "season", errors);
        CheckUniqueIds(c.Weather.Select(x => x.Id), "weather", errors);
        var seasonIds = c.Seasons.Select(x => x.Id).ToHashSet();
        if (c.Seasons.Count == 0) errors.Add("climate: at least one season is required");
        if (s.Calendar.DayStart is < 0 or >= 1) errors.Add("calendar: dayStart must be within 0..1");
        if (c.Seasons.Sum(x => x.Days) != s.Calendar.DaysPerYear)
            errors.Add($"climate: season days add up to {c.Seasons.Sum(x => x.Days)}, but calendar.daysPerYear is {s.Calendar.DaysPerYear}");
        foreach (var season in c.Seasons)
        {
            if (season.Days <= 0) errors.Add($"season '{season.Id}': days must be positive");
            if (season.Growth < 0 || season.CropDamage < 0) errors.Add($"season '{season.Id}': growth and cropDamage must not be negative");
            CheckNeedFactors($"season '{season.Id}'", season.NeedDecay, needIds, errors);
            if (Math.Abs(season.Snow) > 1 || Math.Abs(season.Ice) > 1) errors.Add($"season '{season.Id}': snow and ice change per day must be within -1..1");
            if (season.Daylight is < 0.1 or > 0.9) errors.Add($"season '{season.Id}': daylight must be within 0.1..0.9");
            foreach (var r in season.BlockedHarvest)
                if (!resourceIds.Contains(r)) errors.Add($"season '{season.Id}': blockedHarvest uses unknown resource '{r}'");
        }
        if (c.Weather.Count == 0) errors.Add("climate: at least one weather type is required");
        foreach (var w in c.Weather)
        {
            foreach (var (season, chance) in w.Chance)
            {
                if (!seasonIds.Contains(season)) errors.Add($"weather '{w.Id}': unknown season '{season}'");
                if (chance < 0) errors.Add($"weather '{w.Id}': chance must not be negative");
            }
            if (w.Growth < 0 || w.CropDamage < 0 || w.WalkSpeed <= 0) errors.Add($"weather '{w.Id}': growth, cropDamage must be >= 0 and walkSpeed > 0");
            CheckNeedFactors($"weather '{w.Id}'", w.NeedDecay, needIds, errors);
            if (Math.Abs(w.Snow) > 1 || Math.Abs(w.Ice) > 1) errors.Add($"weather '{w.Id}': snow and ice change per day must be within -1..1");
            // Stage R10: fronts.
            if (w.Persist is < 0 or >= 1) errors.Add($"weather '{w.Id}': persist must be within 0..1 (below 1)");
            if (w.Intensity.Count != 2 || w.Intensity[0] <= 0 || w.Intensity[1] > 1 || w.Intensity[0] > w.Intensity[1])
                errors.Add($"weather '{w.Id}': intensity must be [min, max] within (0, 1]");
            if (w.Wind.Count != 2 || w.Wind[0] < 0 || w.Wind[1] > 1 || w.Wind[0] > w.Wind[1])
                errors.Add($"weather '{w.Id}': wind must be [min, max] within 0..1");
            if (w.Until is <= 0 or >= 1) errors.Add($"weather '{w.Id}': until must be within (0, 1)");
            if (w.Visibility is <= 0 or > 1) errors.Add($"weather '{w.Id}': visibility must be within (0, 1]");
            foreach (var (next, k) in w.Next)
            {
                if (!c.Weather.Any(x => x.Id == next)) errors.Add($"weather '{w.Id}': next uses unknown weather '{next}'");
                if (k < 0) errors.Add($"weather '{w.Id}': next weights must not be negative");
            }
            // A morning weather must give way to a weather that lasts, in every season it can come in.
            if (w.Until is not null)
                foreach (var season in c.Seasons.Where(x => w.Chance.GetValueOrDefault(x.Id) > 0))
                    if (!c.Weather.Any(x => x.Until is null && x.Chance.GetValueOrDefault(season.Id) * w.Next.GetValueOrDefault(x.Id, 1) > 0))
                        errors.Add($"weather '{w.Id}': nothing to follow it in season '{season.Id}'");
        }
        foreach (var w in c.Weather)
            if (!(Math.Abs(w.Wet) <= 100)) errors.Add($"weather '{w.Id}': wet must be within -100..100");
        foreach (var w in c.Weather)
            if (w.BuildingDamage is < 0 or > 1) errors.Add($"weather '{w.Id}': buildingDamage must be within 0..1");
        var ground = c.Ground;
        if (ground.SnowStages.Count != ground.SnowMoveCost.Count || ground.SnowStages.Any(x => x is <= 0 or > 1)
            || ground.SnowStages.Zip(ground.SnowStages.Skip(1)).Any(p => p.Second <= p.First))
            errors.Add("climate: ground snowStages must rise within (0, 1], with one snowMoveCost each");
        if (ground.SnowMoveCost.Any(x => x < 1)) errors.Add("climate: ground snowMoveCost must be at least 1");
        if (!(c.Wet.CropGrowth is >= 0 and <= 5) || !(c.Wet.FireSpread is >= 0 and <= 5) || !(c.Wet.FireDamp is >= 0 and <= 1))
            errors.Add("climate wet: cropGrowth and fireSpread must be within 0..5, fireDamp within 0..1");
        if (ground.IceBreaks <= 0 || ground.IceHolds > 1 || ground.IceBreaks >= ground.IceHolds)
            errors.Add("climate: ground iceBreaks must be below iceHolds, both within (0, 1]");
        if (ground.IceMoveCost < 1 || ground.ThinIceMoveCost < ground.IceMoveCost)
            errors.Add("climate: ground iceMoveCost must be at least 1 and thinIceMoveCost not below it");
        var fronts = c.Fronts;
        if (fronts.TransitionDays is <= 0 or > 0.5 || fronts.FormDays is <= 0 or > 0.5) errors.Add("climate: fronts transitionDays and formDays must be within (0, 0.5]");
        if (fronts.ChangeWindow.Count != 2 || fronts.ChangeWindow[0] < 0 || fronts.ChangeWindow[1] + fronts.TransitionDays > 1 || fronts.ChangeWindow[0] > fronts.ChangeWindow[1])
            errors.Add("climate: fronts changeWindow must be [from, to] within the day, leaving room for the change");
        if (fronts.CreativeTransitionSeconds <= 0) errors.Add("climate: fronts creativeTransitionSeconds must be positive");
        if (fronts.WindReturn is < 0 or > 1 || fronts.WindDrift is < 0 or > 180) errors.Add("climate: fronts windReturn must be within 0..1 and windDrift within 0..180");
        if (s.Creative.WeatherSteps.Any(x => !(x > 0 && x <= 1))) errors.Add("creative: weatherSteps must be within 0..1, above 0");
        if (s.Creative.WindSteps.Any(x => !(x >= 0 && x <= 1))) errors.Add("creative: windSteps must be within 0..1");
        if (!(s.Creative.WindTurn > 0 && s.Creative.WindTurn <= 180)) errors.Add("creative: windTurn must be within 0..180, above 0");
        if (s.Creative.SnowSteps.Any(x => x < 0 || x > 1)) errors.Add("creative: snowSteps must be within 0..1");
        if (s.Creative.DamageStep is <= 0 or > 1) errors.Add("creative: damageStep must be within (0, 1]");
        foreach (var season in c.Seasons)
            if (c.Weather.Sum(w => w.Chance.GetValueOrDefault(season.Id)) <= 0)
                errors.Add($"climate: season '{season.Id}' has no weather");

        // ----- Crops -----
        CheckUniqueIds(s.Crops.Select(x => x.Id), "crop", errors);
        foreach (var crop in s.Crops)
        {
            if (!resourceIds.Contains(crop.Resource)) errors.Add($"crop '{crop.Id}': unknown resource '{crop.Resource}'");
            if (crop.GrowDays <= 0 || crop.YieldPer100M2 <= 0 || crop.SowWork <= 0 || crop.HarvestWork <= 0)
                errors.Add($"crop '{crop.Id}': growDays, yieldPer100M2, sowWork and harvestWork must be positive");
            if (crop.SeedPer100M2 < 0 || crop.Exhausts is < 0 or > 1) errors.Add($"crop '{crop.Id}': seedPer100M2 must not be negative and exhausts must be within 0..1");
            if (crop.SowSeasons.Count == 0) errors.Add($"crop '{crop.Id}': needs at least one sowing season");
            foreach (var season in crop.SowSeasons)
                if (!seasonIds.Contains(season)) errors.Add($"crop '{crop.Id}': unknown season '{season}'");
        }

        if (s.Soil is { Floor: < 0 or > 1 } or { OtherCropFactor: < 0 } or { RecoverPerDay: < 0 } or { RestFactor: < 0 } or { WildSowing: < 0 or > 1 })
            errors.Add("crops: soil settings out of range");
        foreach (var r in s.Resources)
            if (r.SpoilPerDay is < 0 or > 1) errors.Add($"resource '{r.Id}': spoilPerDay must be within 0..1");
        foreach (var season in c.Seasons)
            if (season.Spoil < 0) errors.Add($"climate: season '{season.Id}' spoil must not be negative");
        foreach (var b in s.Buildings)
        {
            if (b.SpoilFactor < 0) errors.Add($"building '{b.Id}': spoilFactor must not be negative");
            if (b.FoodOnly && b.StorageCapacity <= 0) errors.Add($"building '{b.Id}': foodOnly needs storageCapacity");
        }

        // ----- Technologies -----
        CheckUniqueIds(s.Techs.Select(x => x.Id), "tech", errors);
        var techIds = s.Techs.Select(x => x.Id).ToHashSet();
        foreach (var t in s.Techs)
        {
            if (t.Cost <= 0) errors.Add($"tech '{t.Id}': cost must be positive");
            foreach (var r in t.Requires)
                if (!techIds.Contains(r)) errors.Add($"tech '{t.Id}': requires unknown tech '{r}'");
        }
        // Prerequisites must not loop (every tech must be reachable from ones with no requirements).
        var reachable = new HashSet<string>();
        bool grew;
        do
        {
            grew = false;
            foreach (var t in s.Techs)
                if (!reachable.Contains(t.Id) && t.Requires.All(reachable.Contains)) { reachable.Add(t.Id); grew = true; }
        } while (grew);
        foreach (var t in s.Techs.Where(t => !reachable.Contains(t.Id) && t.Requires.All(techIds.Contains)))
            errors.Add($"tech '{t.Id}': prerequisites form a loop");

        // ----- Buildings: stage 4 fields -----
        foreach (var b in s.Buildings)
        {
            if (b.RequiresTech is { } rt && !techIds.Contains(rt)) errors.Add($"building '{b.Id}': requiresTech '{rt}' is unknown");
            if (b.Field && (b.Workers > 0 || !b.Walkable)) errors.Add($"building '{b.Id}': a field is walkable and has no workers");
            if (b.Field && s.Crops.Count == 0) errors.Add($"building '{b.Id}': fields need at least one crop");
            if (b.Farming is { } f && (f.Radius <= 0 || b.Workers <= 0)) errors.Add($"building '{b.Id}': a farm needs a positive radius and workers");
            if (b.Research is { } r && (r.PointsPerCycle <= 0 || r.WorkTime <= 0 || b.Workers <= 0))
                errors.Add($"building '{b.Id}': research needs positive points, workTime and workers");
            foreach (var (level, i) in b.Levels.Select((l, i) => (l, i + 2)))
            {
                if (level.RequiresTech is { } lt && !techIds.Contains(lt)) errors.Add($"building '{b.Id}' level {i}: requiresTech '{lt}' is unknown");
                foreach (var (res, n) in level.Cost)
                    if (!resourceIds.Contains(res) || n <= 0) errors.Add($"building '{b.Id}' level {i}: bad cost '{res}'");
                if (level.BuildWork < 0 || level.WorkSpeed <= 0 || level.Workers < 0 || level.Beds < 0 || level.StorageCapacity < 0)
                    errors.Add($"building '{b.Id}' level {i}: values must not be negative and workSpeed must be positive");
            }
        }
        foreach (var t in s.Terrains)
            if (t.Fertility is < 0 or > 1) errors.Add($"terrain '{t.Id}': fertility must be within 0..1");

        // ----- Trade -----
        var tr = s.Trade;
        if (!resourceIds.Contains(tr.Currency)) errors.Add($"trade: currency '{tr.Currency}' is unknown");
        if (tr.IntervalDays <= 0 || tr.StaySeconds <= 0 || tr.WalkSpeed <= 0) errors.Add("trade: intervalDays, staySeconds and walkSpeed must be positive");
        if (tr.BuyCapacity < 0 || tr.Markup < 1 || tr.PriceStep is < 0 or >= 1 || tr.PriceRecoveryPerDay is < 0 or > 1)
            errors.Add("trade: need buyCapacity >= 0, markup >= 1, 0 <= priceStep < 1, 0 <= priceRecoveryPerDay <= 1");
        if (tr.MinPriceFactor <= 0 || tr.MaxPriceFactor < 1 || tr.MinPriceFactor > 1) errors.Add("trade: need 0 < minPriceFactor <= 1 <= maxPriceFactor");
        foreach (var season in tr.Seasons)
            if (!seasonIds.Contains(season)) errors.Add($"trade: unknown season '{season}'");
        foreach (var g in tr.Goods)
        {
            if (!s.Resources.Any(r => r.Id == g.Resource && r.Price > 0)) errors.Add($"trade: goods '{g.Resource}' must be a known resource with a price");
            if (g.Amount <= 0) errors.Add($"trade: goods amount of '{g.Resource}' must be positive");
        }
        foreach (var r in s.Resources)
            if (r.Price < 0) errors.Add($"resource '{r.Id}': price must not be negative");
    }

    private static void ValidateDiplomacy(DefSet s, List<string> errors, Regex colour, HashSet<string> resourceIds)
    {
        var d = s.Diplomacy;
        if (!d.Enabled) return;
        bool Attitude(double x) => x is >= -100 and <= 100;
        if (d.AttitudeDriftPerDay is < 0 or > 1 || d.RelationDriftPerDay is < 0 or > 1 || d.StrengthRecoveryPerDay is < 0 or > 1
            || d.FactionWarLossPerDay is < 0 or > 1 || d.TradeAgreementDiscount is < 0 or >= 1 || d.RequestPayShare < 0
            || d.RequestChancePerDay is < 0 or > 1 || d.OfferChancePerDay is < 0 or > 1 || d.FactionWarChancePerDay is < 0 or > 1
            || d.PeaceOfferBelowStrength is < 0 or > 1)
            errors.Add("diplomacy: shares and chances must be within 0..1 (tradeAgreementDiscount below 1)");
        if (d.ForeignMigrantChance is < 0 or > 1) errors.Add("diplomacy: foreignMigrantChance must be within 0..1");
        if (d.EnvoyArrivalRadius <= 0 || d.EngageRadius <= 0 || d.ArmyEveryDays < 1 || d.ArmyShare is <= 0 or > 1 || d.MaxArmy < 1
            || d.CampAttackPerWarrior < 0 || d.WarExhaustedBelow is < 0 or >= 1 || d.ReinforcementShare is < 0 or > 1 || d.MaxReinforcement < 0
            || d.ReinforcementCooldownDays < 0 || d.PartyMaxDays < 1 || d.ArmyInterceptRadius < 0)
            errors.Add("diplomacy: party settings out of range (radii, armyEveryDays, maxArmy, partyMaxDays positive; shares within 0..1)");
        var m = d.World;
        if (m.Margin < 0 || m.Width <= 2 * m.Margin || m.Height <= 2 * m.Margin || m.LeaguesPerDay <= 0 || m.CapitalNear <= 0 || m.CapitalFar < m.CapitalNear
            || m.CapitalFar > 1 || m.TownSpacing <= 0 || m.TownRadius < m.TownSpacing || m.PlayerSpacing < 0 || m.CapitalShare is <= 0 or > 1 || m.PassDistance < 0)
            errors.Add("diplomacy: world map settings out of range");
        var e = d.Embassy;
        if (e.MaxPeople < 1 || e.StayHome < 0 || e.MaxCargo < 1 || e.StayDays < 0 || e.SpareDays < 0 || e.GatherDays <= 0 || e.GatherRadius < 1 || e.StormDelay < 0
            || e.TactLow <= 0 || e.TactHigh < e.TactLow || e.TactAttitude < 0 || e.RansomPerPerson < 0
            || new[] { e.RobberyPerDay, e.ArmedRobbery, e.StormPerDay, e.MeetingPerDay, e.RobbedShare, e.Wound, e.Haggle, e.HomecomingNeeds }.Any(x => x is < 0 or > 1))
            errors.Add("diplomacy: embassy settings out of range");
        if (!resourceIds.Contains(e.Weapon)) errors.Add($"diplomacy: unknown embassy weapon '{e.Weapon}'");
        if (s.Threats.Enemies.All(x => x.Id != e.RobberCause)) errors.Add($"diplomacy: unknown embassy robberCause '{e.RobberCause}'");
        if (d.PactShare is < 0 or > 1 || d.PactHelpShare is < 0 or > 1 || d.BoldRatio <= 0 || d.CautiousRatio < d.BoldRatio || d.FearRatio < 0 || d.StrengthPerSettler < 0)
            errors.Add("diplomacy: pact shares must be within 0..1 and 0 < boldRatio <= cautiousRatio");
        if (d.UpkeepPerStrength < 0 || d.CoinsPerStrength < 0 || d.SpendPerDay is < 0 or > 1 || d.PoorFactor <= 0 || d.PoorFactor > 1 || d.RichFactor < 1
            || d.PlunderPerWarrior is < 0 or > 1 || d.TownLossPerWarrior is < 0 or > 1 || d.MaxGrowthFactor < 1)
            errors.Add("diplomacy: treasury settings out of range (0 < poorFactor <= 1 <= richFactor)");
        if (d.GiftValuePerPoint <= 0 || d.MaxGiftAttitude <= 0 || d.StrengthPerWarrior <= 0 || d.MaxWarBand <= 0 || d.StrengthPerKill < 0
            || d.PeaceTributePerStrength < 0 || d.GrowthPerDay < 0 || d.WealthPerPersonPerDay < 0 || d.RelationNoisePerDay < 0)
            errors.Add("diplomacy: giftValuePerPoint, maxGiftAttitude, strengthPerWarrior and maxWarBand must be positive, the rest not negative");
        if (d.RequestDays <= 0 || d.OfferDays <= 0 || d.TradeAgreementIntervalDays <= 0 || d.WarRaidEveryDays <= 0 || d.WarFirstRaidDays < 0 || d.AidCooldownDays < 0
            || d.DeedsKept < 1 || d.NewsDays < 0 || d.PeaceOfferAfterDays <= 0 || d.FactionWarMinDays <= 0 || d.FactionWarMaxDays < d.FactionWarMinDays || d.RequestAmountPer10 <= 0)
            errors.Add("diplomacy: day counts out of range");
        foreach (var x in new[] { d.MigrantAttitudeFrom, d.TradeAgreementFrom, d.AllianceFrom, d.WarBelow, d.WarAttitude, d.PeaceAttitude, d.AidMinAttitude })
            if (!Attitude(x)) errors.Add($"diplomacy: attitude threshold {x} is outside -100..100");
        if (d.TradeAgreementFrom > d.AllianceFrom) errors.Add("diplomacy: tradeAgreementFrom must not exceed allianceFrom");
        if (s.Threats.Enemies.All(e => e.Id != d.WarEnemy)) errors.Add($"diplomacy: unknown warEnemy '{d.WarEnemy}'");
        if (d.BandLeader.From < 1 || d.BandLeader.Hp < 1 || d.BandLeader.Attack < 1 || d.BandLeader.Armour < 0 || d.Campaign.Archers < 0 || d.Campaign.ArmourCounts is < 0 or > 1 || d.Campaign.ShootersSafe is <= 0 or > 1 || d.Campaign.OnTheWalls is <= 0 or > 1 || d.Campaign.ShieldCovers < 0) errors.Add("diplomacy: bandLeader or campaign.archers out of range");
        foreach (var (res, n) in d.AidGoods)
            if (!resourceIds.Contains(res) || n <= 0) errors.Add($"diplomacy: aid goods '{res}' must be a known resource with a positive amount");

        var deals = d.Deals;
        if (s.Threats.Enemies.All(e => e.Id != deals.Collectors)) errors.Add($"diplomacy: unknown deals.collectors '{deals.Collectors}'");
        if (deals.FairPrice <= 0 || deals.FairWanted <= 0 || deals.OrderPrice <= 0 || deals.HerbalistCure <= 0 || deals.HerbalistHarm < 0) errors.Add("diplomacy: factors in deals must be positive");
        if (deals.FairCargo < 1 || deals.LoanMax < 1 || deals.LoanDays < 1 || deals.OrderMax < 1 || deals.CollectorsCount < 1 || deals.CollectorsEveryDays < 1
            || deals.ProtectionEveryDays < 1 || deals.ForestDays < 1 || deals.GuestStayDays < 1) errors.Add("diplomacy: counts and days in deals must be at least 1");
        if (deals.HayMax > 0 && (deals.HayInterest < 0 || deals.HayBefore < 0 || deals.HayLateAttitude > 0 || s.Climate.Seasons.All(x => x.Id != deals.HayReturn))) errors.Add("diplomacy: hay on loan needs interest and hayBefore >= 0, hayLateAttitude <= 0 and a known season to return it in");
        if (deals.LoanInterest < 0 || deals.OverdueInterest < 0 || deals.LearnPrice < 0 || deals.ProtectionPay < 1) errors.Add("diplomacy: prices in deals must not be negative");
        if (deals.HealerEveryDays < 1 || deals.RefugeesEveryDays < 1 || deals.RefugeesMin < 1 || deals.RefugeesMax < deals.RefugeesMin || deals.HordeWarnDays < 1 || deals.HordeAnswerDays < 1
            || deals.HordeBand < 1 || deals.HordeBase < 1 || deals.TheftEveryDays < 1 || deals.Thieves < 1 || deals.ThiefFrom <= 0 || deals.TruceDays < 1) errors.Add("diplomacy: counts and days in deals must be at least 1");
        if (new[] { deals.RefugeeNeeds, deals.RefugeeHealth, deals.TheftShare, deals.CoupleMood, deals.GuestTeaches, deals.CraftShare, deals.BrigandsBeaten }.Any(x => x is < 0 or > 1)
            || deals.RefugeeHealth <= 0) errors.Add("diplomacy: shares in deals must be within 0..1");
        if (deals.InvitePrice < 1 || deals.MarriagePrice < 1 || deals.TrucePrice < 1) errors.Add("diplomacy: prices in deals must be positive");
        if (d.Factions.Any(f => f.Horde))
        {
            if (s.Threats.Enemies.All(e => e.Id != deals.HordeEnemy)) errors.Add($"diplomacy: unknown deals.hordeEnemy '{deals.HordeEnemy}'");
            if (!resourceIds.Contains(deals.HordeResource)) errors.Add($"diplomacy: unknown deals.hordeResource '{deals.HordeResource}'");
            if (s.Climate.Seasons.All(x => x.Id != deals.HordeSeason)) errors.Add($"diplomacy: unknown deals.hordeSeason '{deals.HordeSeason}'");
        }
        if (d.Factions.Any(f => f.Brigands) && s.Threats.Enemies.All(e => e.Id != deals.Thief || e.Behavior != EnemyBehavior.Thief))
            errors.Add($"diplomacy: deals.thief '{deals.Thief}' must be an enemy of behavior thief");
        foreach (var r in deals.HordeAccepts)
            if (r != s.Trade.Currency && s.Resources.FirstOrDefault(x => x.Id == r) is not { Price: > 0 }) errors.Add($"diplomacy: deals.hordeAccepts '{r}' must be a resource with a price");
        if (deals.HordeSubstitute <= 0) errors.Add("diplomacy: deals.hordeSubstitute must be positive");
        var war = d.Campaign;
        if (war.MaxSiegeDays < 0 || war.StormDays <= 0 || war.TownWalls <= 0 || war.CapitalWalls <= 0 || war.Carry < 0 || war.TownMilitia < 0 || war.TownWatch < 0 || war.WatchDays < 0 || war.RevengeDays < 1 || war.RevengeMax < 0 || war.FeastDays < 0 || war.TributeDays < 1 || war.TributePerPerson < 0 || war.ReportsKept < 1
            || new[] { war.SiegeWeakens, war.Luck, war.WonLoss, war.LostLoss, war.Wound, war.DefendersLost, war.DefendersHurt, war.PlunderShare, war.PlunderGoods, war.TownLoss, war.AllyShare, war.RevengeShare, war.FeastMood, war.Heartless }.Any(x => x is < 0 or > 1)
            || war.StormBlows < 0 || war.FarewellFar < 0 || war.FarewellTime <= 0 || war.MusterDays < 0 || war.MeetDays < 0
            || war.SiegeWeakens >= 1 || war.Luck >= 1 || !Attitude(war.AllyBelow)) errors.Add("diplomacy: campaign settings out of range");
        var fame = d.Fame;
        if (fame.Days < 1 || fame.TreatyShare < 0 || fame.PriceShare < 0 || fame.FearShare < 0 || fame.ArrivalFrom <= 0 || fame.ArrivalBonus < 0 || fame.SurrenderFrom <= 0 || fame.SurrenderRatio < 1 || fame.BrigandShare < 0
            || new[] { fame.TreatyBroken, fame.LoanOverdue, fame.Plundered, fame.CapitalRazed }.Any(x => x is > 0 or < -100)
            || fame.BardEveryDays < 1 || fame.BardChancePerDay is < 0 or > 1 || fame.BardMeal <= 0 || fame.BardDays < 0 || fame.AtonePrice < 1 || fame.AtoneShare is < 0 or > 1 || fame.NicknameFrom <= 0
            || new[] { fame.LoanRepaid, fame.RefugeesTaken, fame.TownSpared, fame.CapitalSpared, fame.SparedAttitude }.Any(x => x is < 0 or > 100)) errors.Add("diplomacy: fame settings out of range");
        CheckUniqueIds(d.Factions.Select(f => f.Id), "faction", errors);
        var factionIds = d.Factions.Select(f => f.Id).ToHashSet();
        foreach (var f in d.Factions.Where(f => f.Former is not null && (f.Former.Id != f.Id || f.Former.Former is not null || f.Former.Settlement != f.Settlement || !f.Former.Towns.SequenceEqual(f.Towns))))
            errors.Add($"faction '{f.Id}': what it was before has the same id and towns, and nothing before that");
        foreach (var f in d.Factions.Concat(d.Factions.Select(f => f.Former).OfType<FactionDef>()))
        {
            var owner = $"faction '{f.Id}'";
            if (f.Name.Length == 0 || f.Settlement.Length == 0) errors.Add($"{owner}: name and settlement are required");
            if (s.Races.All(r => r.Id != f.Race)) errors.Add($"{owner}: unknown race '{f.Race}'");
            if (f.Troops is { } troops)
            {
                if (troops.Kinds.Count == 0 || troops.Kinds.Any(k => k.Share <= 0) || troops.Kinds.Select(k => k.Unit).Distinct().Count() < troops.Kinds.Count) errors.Add($"{owner}: troops need different kinds with positive shares");
                foreach (var kind in troops.Kinds.Select(k => k.Unit).Concat(troops.Leader is { } l ? [l.Unit] : []))
                    if (s.Threats.Enemies.All(x => x.Id != kind || x.Behavior != EnemyBehavior.Raider)) errors.Add($"{owner}: troops name '{kind}', which is no raider of threats.json");
                if (troops.Leader is { Name.Length: 0 }) errors.Add($"{owner}: the leader of its bands needs a name");
            }
            if (!colour.IsMatch(f.Color)) errors.Add($"{owner}: colour must be #RRGGBB");
            if (!Attitude(f.BaseAttitude)) errors.Add($"{owner}: baseAttitude outside -100..100");
            if (f.Aggression is < 0 or > 1 || f.MilitaryShare is <= 0 or > 1) errors.Add($"{owner}: aggression must be 0..1, militaryShare 0..1 and positive");
            if (f.Population <= 0 || f.Wealth < 0) errors.Add($"{owner}: population must be positive, wealth not negative");
            if (f.Towns.Any(t => t.Length == 0) || f.Towns.Append(f.Settlement).Distinct().Count() != f.Towns.Count + 1) errors.Add($"{owner}: towns need different names");
            foreach (var w in f.Wants)
                if (!s.Resources.Any(r => r.Id == w && r.Price > 0)) errors.Add($"{owner}: wanted '{w}' must be a known resource with a price");
            foreach (var (res, n) in f.Goods)
                if (!s.Resources.Any(r => r.Id == res && r.Price > 0) || n <= 0) errors.Add($"{owner}: goods '{res}' must be a priced resource with a positive amount");
            foreach (var deal in f.Deals.Where(x => !DealKinds.All.Contains(x))) errors.Add($"{owner}: unknown deal '{deal}'");
            if (f.Deals.Contains(DealKinds.Order) && f.Crafts.Count == 0) errors.Add($"{owner}: takes orders but crafts nothing");
            foreach (var craft in f.Crafts)
                if (!s.Resources.Any(r => r.Id == craft && r.Price > 0)) errors.Add($"{owner}: crafted '{craft}' must be a known resource with a price");
            if (f.Specialist is { } guest)
            {
                if (guest.Name.Length == 0 || guest.Does.Length == 0) errors.Add($"{owner}: the specialist needs a name and what it does");
                foreach (var (res, n) in guest.Gift)
                    if (!resourceIds.Contains(res) || n <= 0) errors.Add($"{owner}: the specialist's gift '{res}' must be a known resource with a positive amount");
                if (guest.SoldierAttack <= 0) errors.Add($"{owner}: the specialist's soldierAttack must be positive");
                foreach (var (at, speed) in guest.Work)
                    if (speed <= 0 || at != "construction" && !s.Buildings.Any(b => b.Id == at || b.Category == at)) errors.Add($"{owner}: the specialist's work '{at}' must be a building, a category or construction, with a positive speed");
            }
            foreach (var (other, x) in f.Relations)
            {
                if (!factionIds.Contains(other) || other == f.Id) errors.Add($"{owner}: relation to unknown faction '{other}'");
                if (!Attitude(x)) errors.Add($"{owner}: relation to '{other}' outside -100..100");
            }
        }
    }

    private static void ValidateStage5(DefSet s, List<string> errors, Regex colour, HashSet<string> resourceIds)
    {
        var techIds = s.Techs.Select(t => t.Id).ToHashSet();
        var seasonIds = s.Climate.Seasons.Select(x => x.Id).ToHashSet();
        var weatherIds = s.Climate.Weather.Select(x => x.Id).ToHashSet();

        void CheckStats(string owner, ICombatStats u)
        {
            if (u.Hp <= 0) errors.Add($"{owner}: hp must be positive");
            if (u.Attack <= 0) errors.Add($"{owner}: attack must be positive");
            if (u.Defense < 0) errors.Add($"{owner}: defense must not be negative");
            if (u.Range <= 0) errors.Add($"{owner}: range must be positive");
            if (u.Cooldown <= 0) errors.Add($"{owner}: cooldown must be positive");
            if (u.Speed <= 0) errors.Add($"{owner}: speed must be positive");
        }

        // ----- Military -----
        var m = s.Military;
        CheckUniqueIds(m.Units.Select(u => u.Id), "unit", errors);
        foreach (var u in m.Units)
        {
            CheckStats($"unit '{u.Id}'", u);
            foreach (var (res, n) in u.Equipment)
            {
                if (!resourceIds.Contains(res)) errors.Add($"unit '{u.Id}': unknown equipment '{res}'");
                if (n <= 0) errors.Add($"unit '{u.Id}': equipment amounts must be positive");
            }
            if (u.RequiresTech is { } t && !techIds.Contains(t)) errors.Add($"unit '{u.Id}': unknown technology '{t}'");
            foreach (var (kind, times) in u.Against)
                if (times <= 0 || s.Threats.Kinds.All(k => k.Id != kind)) errors.Add($"unit '{u.Id}': against '{kind}': no such kind of enemy, or not above 0");
            if (u.Shield is { } shield && (shield.Arrows is <= 0 or > 1 || shield.Radius < 0)) errors.Add($"unit '{u.Id}': shield values out of range");
            if (u.Shield?.Wall is { } wall && (wall.From < 2 || wall.Arrows is <= 0 or > 1 || wall.Speed is <= 0 or > 1)) errors.Add($"unit '{u.Id}': shield wall values out of range");
        }
        if (m.Arrows is { Sticks: not 0 } arrows && (arrows.Sticks is < 0 or > 1 || arrows.Reach <= 0 || arrows.Most < 1 || arrows.Days <= 0 || arrows.ReachHome < 0 || arrows.PullTime <= 0
            || arrows.PerOne < 1 || !resourceIds.Contains(arrows.Gives))) errors.Add("military: arrows values out of range or an unknown resource");
        if (m.SquadSize <= 0) errors.Add("military: squadSize must be positive");
        if (m.LevyUnit.Length > 0 && !m.Units.Any(u => u.Id == m.LevyUnit)) errors.Add($"military: unknown levyUnit '{m.LevyUnit}'");
        if (m.AggroRadius <= 0 || m.GuardRadius <= 0) errors.Add("military: aggroRadius and guardRadius must be positive");
        if (m.MinShare is < 0 or >= 1) errors.Add("military: minShare must be a share");
        if (m.MinDamage <= 0) errors.Add("military: minDamage must be positive");
        if (m.CivilianHp <= 0) errors.Add("military: civilianHp must be positive");
        if (m.CivilianAttack < 0) errors.Add("military: civilianAttack must not be negative");

        foreach (var b in s.Buildings)
        {
            if (b.Hp <= 0) errors.Add($"building '{b.Id}': hp must be positive");
            if (b.Wall && b.Gate) errors.Add($"building '{b.Id}': cannot be both wall and gate");
            if ((b.Wall || b.Gate) && b.Walkable) errors.Add($"building '{b.Id}': walls and gates cannot be walkable");
            if (b.Defense is { } d && (d.Range <= 0 || d.Damage <= 0 || d.Cooldown <= 0 || d.Garrison <= 0))
                errors.Add($"building '{b.Id}': defense range, damage, cooldown and garrison must be positive");
            if (b.Alarm is { } bell && (bell.Notice <= 0 || bell.Hearing <= 0)) errors.Add($"building '{b.Id}': alarm notice and hearing must be positive");
            if (b.Barracks is { } br)
            {
                if (br.Units.Count == 0) errors.Add($"building '{b.Id}': barracks must train some unit");
                foreach (var u in br.Units)
                    if (m.Units.All(x => x.Id != u)) errors.Add($"building '{b.Id}': unknown unit '{u}'");
            }
            if (b.Healing is { } h && (h.TreatTime <= 0 || h.WorkTime <= 0 || b.Workers <= 0))
                errors.Add($"building '{b.Id}': healing needs positive treatTime, workTime and workers");
            if (b.Healing is { } herbal && (s.Resources.All(x => x.Id != herbal.Herb) || herbal.Shelf <= 0 || herbal.Radius <= 0 || herbal.GatherTime <= 0 || herbal.PerTrip <= 0 || herbal.PerPerson < 0
                || herbal.CareDays <= 0 || herbal.BareCure < 1 || herbal.Cure < herbal.BareCure || herbal.Harm is < 0 or > 1 || herbal.BareHarm is < 0 or > 1 || herbal.StandIn is < 0 or > 1
                || herbal.BeastTime <= 0 || herbal.BeastDays <= 0 || herbal.BeastCure < 1 || herbal.BeastHarm is < 0 or > 1))
                errors.Add($"building '{b.Id}': healing values out of range, or unknown herb");
            if (b.Trap is { } trap && (trap.Reach <= 0 || trap.Chance is <= 0 or > 1)) errors.Add($"building '{b.Id}': a trap needs a reach and a chance");
            if (b.Bath is { } bath && (bath.Wood <= 0 || bath.HotDays <= 0 || bath.KeptDays < 0 || bath.Places <= 0 || bath.Time <= 0 || bath.WellReach <= 0 || bath.LastsDays <= 0
                || s.Resources.All(x => x.Id != bath.Fuel) || bath.Needs.Any(n => n.Value < 0 || s.Needs.Needs.All(x => x.Id != n.Key))))
                errors.Add($"building '{b.Id}': bath values out of range, or unknown fuel or need");
        }

        // ----- Creative mode -----
        var cr = s.Creative;
        if (cr.KeepStock <= 0 || cr.StorageCapacity <= 0 || cr.MaxSettlersPerCommand <= 0 || cr.MaxResourcePerCommand <= 0)
            errors.Add("creative: keepStock, storageCapacity, maxSettlersPerCommand and maxResourcePerCommand must be positive");
        foreach (var r in cr.NotInfinite)
            if (!s.Resources.Any(x => x.Id == r)) errors.Add($"creative: notInfinite resource '{r}' does not exist");

        // ----- Threats -----
        var t5 = s.Threats;
        CheckUniqueIds(t5.Enemies.Select(e => e.Id), "enemy", errors);
        CheckUniqueIds(t5.Kinds.Select(k => k.Id), "kind of enemy", errors);
        if (t5.Kinds.Count > 0)
            foreach (var e in t5.Enemies.Where(e => t5.Kinds.All(k => k.Id != e.Kind))) errors.Add($"enemy '{e.Id}': unknown kind '{e.Kind}'");
        foreach (var e in t5.Enemies)
        {
            CheckStats($"enemy '{e.Id}'", e);
            if (!colour.IsMatch(e.Color)) errors.Add($"enemy '{e.Id}': colour must be #RRGGBB");
            if (e.AggroRadius <= 0) errors.Add($"enemy '{e.Id}': aggroRadius must be positive");
            if (e.Worth <= 0 || e.Torch < 0) errors.Add($"enemy '{e.Id}': worth must be positive, torch not negative");
            if (e.Loot < 0 || e.FleeBelow is < 0 or >= 1 || e.BuildingDamage < 0)
                errors.Add($"enemy '{e.Id}': loot, fleeBelow (0..1) or buildingDamage out of range");
        }
        CheckUniqueIds(t5.Diseases.Select(d => d.Id), "disease", errors);
        foreach (var d in t5.Diseases)
            if (d.DurationDays <= 0 || d.HealthLossPerDay < 0 || d.SpreadChancePerDay is < 0 or > 1 || d.SpreadRadius < 0
                || d.WorkSpeed is <= 0 or > 1 || d.ImmuneDays < 0 || d.From.Any(f => f.Value < 0 || f.Key is SicknessCause.Neighbour or SicknessCause.Sent))
                errors.Add($"disease '{d.Id}': values out of range");
        var sickness = t5.Sickness;
        foreach (var need in new[] { sickness.WarmthNeed, sickness.ClothesNeed })
            if (t5.Diseases.Count > 0 && s.Needs.Needs.Count > 0 && s.Needs.Needs.All(n => n.Id != need)) errors.Add($"threats: sickness: unknown need '{need}'");
        if (sickness.FromDay < 0 || sickness.ColdBelow is < 0 or > 1 || sickness.ClothesShelter is < 0 or > 1 || sickness.WaterDays < 0 || sickness.WaterReach < 0
            || sickness.WaterPen is < 0 or > 1 || sickness.WaterGraves < 0 || sickness.BodyDays < 0 || sickness.BodyRadius < 0 || sickness.StrangerRadius < 0
            || sickness.SickCaravans is < 0 or > 1 || sickness.SickNewcomers is < 0 or > 1 || sickness.WeakBelow is < 0 or > 1
            || sickness.Hungry < 0 || sickness.Tired < 0 || sickness.Wounded < 0 || sickness.Tender < 0 || sickness.Washed is <= 0 or > 1)
            errors.Add("threats: sickness values out of range");
        var soup = sickness.Soup;
        if (soup.Cure < 1 || soup.Days < 0 || soup.Time <= 0 || soup.Warm is < 0 or > 1 || soup.EatsBelow is < 0 or > 1 || soup.Resources.Any(r => s.Resources.All(x => x.Id != r || !x.Needs.ContainsKey(s.Needs.FoodNeed)))
            || t5.Diseases.Count > 0 && soup.Diseases.Any(d => t5.Diseases.All(x => x.Id != d)))
            errors.Add("threats: soup values out of range, or it names something unknown or not eaten");
        var quarantine = sickness.Quarantine;
        if (quarantine.RisesBelow < 0 || quarantine.NeighbourBelow < quarantine.RisesBelow || quarantine.KinBelow < quarantine.NeighbourBelow || quarantine.KinBelow > 1 || quarantine.Reach < 0 || quarantine.ServeTime <= 0
            || quarantine.OutbreakShare is <= 0 or > 1 || quarantine.OutbreakLeast < 1 || quarantine.Deadly < 1
            || s.Needs.Needs.Count > 0 && quarantine.Needs.Any(n => s.Needs.Needs.All(x => x.Id != n || x.Kind is not (NeedKind.Consume or NeedKind.Visit))))
            errors.Add("threats: quarantine values out of range, or a need nobody can bring");
        foreach (var b in s.Buildings)
            if (b.SickBeds < 0 || b.SickBeds > 0 && (b.Walkable || b.Beds > 0)) errors.Add($"building '{b.Id}': beds for the sick must not be negative and need a house nobody lives in");
        var silt = sickness.Silt;
        if (silt.Rate < 0 || silt.PerDay < 0 || silt.Most is < 0 or > 1 || silt.Clean is <= 0 or > 1 || silt.Urgent < silt.Clean || silt.CleanTime <= 0 || silt.Harm is < 0 or > 1 || silt.Foul is <= 0 or > 1)
            errors.Add("threats: values of mud in the wells out of range");
        foreach (var r in s.Races)
            foreach (var (disease, factor) in r.Sickness)
                if (factor < 0 || t5.Diseases.Count > 0 && t5.Diseases.All(d => d.Id != disease)) errors.Add($"race '{r.Id}': sickness '{disease}' is unknown or its factor is negative");
        var wounds = t5.Wounds;
        if (wounds.From is < 0 or >= 1 || wounds.HealDays <= 0 || wounds.TreatedHealDays <= 0 || wounds.FesterDays <= 0 || wounds.FesterPerDay is < 0 or > 1
            || wounds.FesterLossPerDay < 0 || wounds.RecoverFactor is < 0 or > 1 || wounds.WalkSpeed is <= 0 or > 1 || wounds.LameSpeed is <= 0 or > 1
            || wounds.Attack is < 0 or > 1 || wounds.DeepBelow is < 0 or > 1 || wounds.LameChance is < 0 or > 1 || wounds.LameChanceTreated is < 0 or > 1)
            errors.Add("threats: wound values out of range");
        if (wounds.CarryBelow is < 0 or > 1 || wounds.CarrySpeed is <= 0 or > 1 || wounds.CarryRadius < 0 || wounds.CarryBeyond < 0)
            errors.Add("threats: values of carrying the wounded out of range");
        var company = t5.Company;
        if (company.Radius < 0 || company.Safe is < 0 or 1 || company.Shy < 0 || company.Wait < 0) errors.Add("threats: company values out of range");
        var memorial = t5.Memorial;
        if (memorial.Season != "" && (s.Climate.Seasons.FirstOrDefault(x => x.Id == memorial.Season) is not { } seasonOfMemory || memorial.Day < 1 || memorial.Day > seasonOfMemory.Days))
            errors.Add($"threats: no day {memorial.Day} of season '{memorial.Season}' for the memorial");
        if (memorial.Time < 0 || memorial.Mood is < 0 or > 1 || memorial.Days < 0) errors.Add("threats: memorial values out of range");
        var burial = t5.Burial;
        if (burial.LieDays <= 0 || burial.WorkersAfterDays < 0 || burial.DigTime < 0 || burial.UnburiedMood is < 0 or > 1 || burial.UnburiedMoodMost is < 0 or > 1
            || burial.GriefMood is < 0 or > 1 || burial.GriefDays < 0 || burial.HouseGriefDays < 0 || burial.BuriedGriefDays < 0)
            errors.Add("threats: burial values out of range");
        foreach (var b in s.Buildings)
            if (b.Graves < 0 || b.Graves > 0 && !b.Walkable) errors.Add($"building '{b.Id}': graves must not be negative and need a walkable plot");
        var f = t5.Fire;
        if (f.Ready is { Buckets: not 0 } ready && (ready.Buckets < 0 || ready.People < 1 || ready.Within <= 0 || ready.FillTime <= 0 || ready.Worth < 1 || ready.Days <= 0)) errors.Add("threats: fire: ready water out of range");
        if (f.StartIntensity is <= 0 or > 1 || f.GrowthPerSecond < 0 || f.DamagePerSecond <= 0 || f.SpreadChancePerSecond is < 0 or > 1
            || f.SpreadRadius < 0 || f.AlarmRadius <= 0 || f.Firefighters <= 0 || f.WaterRadius <= 0 || f.FetchTime < 0 || f.ExtinguishPerTrip <= 0)
            errors.Add("threats: fire values out of range");
        if (f.WindChance < 0 || f.WindReach is < 0 or > 1 || f.WindBias is < 0 or > 1)
            errors.Add("threats: fire windChance must not be negative, windReach and windBias must be within 0..1");
        if (s.Military.MeleeRange <= 0) errors.Add("military: meleeRange must be positive");
        var morale = s.Military.Morale;
        if (morale.BreaksBelow is < 0 or >= 1 || morale.BreaksBelow > 0 && (morale.RalliesAt <= morale.BreaksBelow || 1 - morale.Hungry - morale.Tired - morale.Wounded < morale.RalliesAt)
            || new[] { morale.Hurt, morale.Fallen, morale.Fled, morale.Outnumbered, morale.Cheer, morale.CalmPerDay, morale.Hungry, morale.Tired, morale.Wounded, morale.Seasoned, morale.WallReach }.Any(x => x < 0)
            || new[] { morale.Near, morale.WeakBelow, morale.RunSpeed, morale.OddsMost }.Any(x => x <= 0) || new[] { morale.Commander, morale.Walls, morale.Bell }.Any(x => x is <= 0 or > 1)
            || morale.SeasonedMost is < 0 or >= 1 || morale.LeaderLost < 1 || s.Military.Units.Any(u => u.Fear < 0) || t5.Enemies.Any(e => e.Fear < 0))
            errors.Add("military: morale values out of range, or those who run could never come back");
        var gear = s.Military.Gear;
        foreach (var (item, g) in gear.Items)
        {
            var made = s.Military.Ordered.FirstOrDefault(p => p.Gear == item)?.Building ?? s.Military.Crafts.FirstOrDefault(p => p.Gear == item)?.Building;
            var ordered = made is not null;
            if (ordered ? resourceIds.Contains(item) || string.IsNullOrWhiteSpace(g.Name) || g.Like is null || !resourceIds.Contains(g.Like) : g.Name is not null || g.Like is not null)
                errors.Add($"military: gear '{item}' needs a name and a resource it looks like if it is made to order, and only then");
            if (g.Armour < 0 || g.Power < 1 || g.Against.Any(a => a.Value < 1 || t5.Kinds.All(k => k.Id != a.Key))) errors.Add($"military: gear '{item}' must not weaken its wearer");
            if (!ordered && !resourceIds.Contains(item) || g.Mend.Keys.Any(r => !resourceIds.Contains(r))) errors.Add($"military: gear '{item}' names an unknown resource");
            if (g.Attack is <= 0 or > 1 || g.Defense is <= 0 or > 1 || g.Strike < 0 || g.Struck < 0 || g.Pieces <= 0 || g.MendTime <= 0 || g.Mend.Count == 0 || g.Mend.Values.Any(n => n <= 0))
                errors.Add($"military: gear '{item}' has a value out of range");
            // Mended where it is made, of what that workshop keeps.
            if (!s.Recipes.Any(r => (ordered ? r.Building == made : r.Outputs.ContainsKey(item)) && g.Mend.Keys.All(r.Inputs.ContainsKey))) errors.Add($"military: no workshop that makes '{item}' has the material to mend it");
        }
        if (gear.GoodFrom is <= 0 or > 1 || gear.MendBelow is <= 0 or > 1 || gear.AsNewFrom is <= 0 or > 1 || gear.MendBelow > gear.AsNewFrom || gear.FitFrom is < 0 or > 1 || gear.Fallen is < 0 or > 1 || gear.ScrapBelow < 0
            || gear.TrophyFrom < 0 || gear.TrophyTo < gear.TrophyFrom || gear.TrophyTo > 1 || gear.ChiefDrops < 1 || gear.FieldDays <= 0 || gear.WorkersAfterDays < 0 || gear.Reach < 0 || gear.PerTrip <= 0)
            errors.Add("military: gear values out of range");
        foreach (var e in t5.Enemies)
            if (e.Drops.Any(d => !gear.Items.ContainsKey(d.Key) || d.Value is < 0 or > 1)) errors.Add($"enemy '{e.Id}': drops must name gear and a chance");
        var (leader, charm) = (s.Military.Leader, s.Military.Charm);
        foreach (var p in s.Military.Ordered)
            if (!gear.Items.ContainsKey(p.Gear) || s.Buildings.All(b => b.Id != p.Building) || p.WorkTime <= 0 || p.Cost.Count == 0 || p.Cost.Any(kv => !resourceIds.Contains(kv.Key) || kv.Value <= 0))
                errors.Add("military: leader needs gear from gear.items, a workshop, a cost and a time");
            else if (s.Recipes.Where(r => r.Building == p.Building).ToList() is { Count: > 0 } made && p.Cost.Values.Sum() > InputRoom(made, s.Population.CarryCapacity))
                errors.Add($"military: '{p.Gear}' takes more than the workshop has room for: it would never be made");
        if (s.Military.Ordered.Select(p => p.Gear).Distinct().Count() < s.Military.Ordered.Count() || leader.Speech.Time < 0 || leader.Speech.Heart is < 0 or > 1) errors.Add("military: leader has the same gear twice or a speech out of range");
        CheckUniqueIds(s.Military.Crafts.Select(x => x.Id), "craft", errors);
        foreach (var x in s.Military.Crafts)
        {
            if (string.IsNullOrWhiteSpace(x.Name) || t5.Enemies.All(e => e.Id != x.From || e.Head.Length == 0)) errors.Add($"military: craft '{x.Id}' needs a name and a monster that leaves a trophy");
            if (s.Buildings.All(b => b.Id != x.Building) || x.WorkTime <= 0 || x.Cost.Count == 0 || x.Cost.Any(kv => !resourceIds.Contains(kv.Key) || kv.Value <= 0)) errors.Add($"military: craft '{x.Id}' needs a workshop, a cost and a time");
            else if (s.Recipes.Where(r => r.Building == x.Building).ToList() is { Count: > 0 } bench && x.Cost.Values.Sum() > InputRoom(bench, s.Population.CarryCapacity)) errors.Add($"military: craft '{x.Id}' takes more than the workshop has room for");
            if ((x.Goods.Count > 0 ? 1 : 0) + (x.Gear.Length > 0 ? 1 : 0) + (x.Relic is not null ? 1 : 0) != 1 || x.Goods.Any(kv => !resourceIds.Contains(kv.Key) || kv.Value <= 0)
                || x.Gear.Length > 0 && !gear.Items.ContainsKey(x.Gear) || x.Relic is { } relic && (relic.Watch < 1 || relic.Rises is < 0 or > 1)) errors.Add($"military: craft '{x.Id}' must give goods, a piece of gear or a relic, one of them");
        }
        var lord = s.Military.Warlord;
        if (lord.Enabled && (lord.Squads < 1 || lord.OtherBattles < 0 || lord.Battles < lord.OtherBattles || lord.Bids < 2 || lord.Bids > Math.Min(lord.Tempers.Count, WarlordSettings.MostBids) || lord.FeastDays < 0 || lord.MourningDays < 0 || lord.Near <= 0
            || lord.Hp < 1 || lord.Power < 1 || lord.Lost < 0 || lord.Enemy.From < 0 || lord.Enemy.Hp < 1 || lord.Enemy.Attack < 1 || lord.Enemy.Armour < 0))
            errors.Add("military: warlord values out of range, or fewer tempers than bids");
        CheckUniqueIds(lord.Tempers.Select(t => t.Id), "temper", errors);
        foreach (var t in lord.Tempers)
            if (t.Name.Length == 0 || t.Strike < 1 || t.Harm is <= 0 or > 1 || t.Holds is <= 0 or > 1) errors.Add($"military: temper '{t.Id}' needs a name and must not weaken those beside a warlord");
        if (charm.Holds is <= 0 or > 1 || charm.Heart is < 0 or > 1 || charm.Grief is < 0 or > 1 || charm.Reach < 0) errors.Add("military: charm values out of range");
        var (banner, duel) = (s.Military.Banner, s.Military.Duel);
        if (banner.Cost.Any(kv => !resourceIds.Contains(kv.Key) || kv.Value <= 0) || banner.Holds is <= 0 or > 1 || banner.Strike < 1 || banner.Lost < 0) errors.Add("military: banner values out of range");
        if (duel.Enabled && (duel.Chance > 1 || duel.BandFrom < 1 || duel.Within <= 0 || duel.AnswerSeconds <= 0 || duel.FightSeconds <= 0 || duel.YieldsBelow is <= 0 or >= 1 || duel.HealthFrom <= duel.YieldsBelow
            || duel.ChiefAttack < 1 || duel.Luck is < 0 or >= 1 || duel.Won < 0 || duel.Withdraws is < 0 or > 1 || duel.Lost < 0 || duel.Refused < 0 || duel.Cheer < 0 || s.Skills.Deeds.All(d => d.Id != duel.Deed)))
            errors.Add("military: duel values out of range or an unknown deed");
        var (captives, trophies) = (s.Military.Captives, s.Military.Trophies);
        if (captives.Enabled && (new[] { captives.Yields, captives.ChiefYields, captives.Hurt, captives.FeedBelow, captives.Hungry, captives.Escape, captives.Asks }.Any(x => x is < 0 or > 1)
            || new[] { captives.Near, captives.Surrounded, captives.WaitDays, captives.FeedTime, captives.RunSpeed, captives.CattlePrice, captives.LabourPerDay }.Any(x => x <= 0)
            || new[] { captives.WorkersAfterDays, captives.StarvePerDay, captives.HealPerDay, captives.Warder, captives.Watchman, captives.LabourEscape, captives.HungryEscape, captives.ChiefEscape, captives.Catch, captives.AsksAfterDays }.Any(x => x < 0)
            || captives.Hungry >= captives.FeedBelow || captives.Ransom < 0 || captives.ChiefRansom < captives.Ransom || captives.ChiefWorth < 1 || !resourceIds.Contains(captives.LabourResource)))
            errors.Add("military: captives values out of range or an unknown resource of labour");
        var (pay, spoils, weary, veterans, named) = (s.Military.Pay, s.Military.Spoils, s.Military.Weariness, s.Military.Veterans, s.Military.Named);
        if (pay.Unpaid < 0 || pay.UnpaidMost is < 0 or > 1 || pay.LeavesAfter < 1 || s.Military.Units.Any(u => u.Pay < 0)) errors.Add("military: pay values out of range");
        if (spoils.Share is < 0 or > 1 || spoils.Holds is <= 0 or > 1 || spoils.Days < 0 || spoils.Mood is < 0 or > 1) errors.Add("military: spoils values out of range");
        if (new[] { weary.Fallen, weary.Captured, weary.AwayPerDay, weary.FadePerDay, weary.Victory, weary.Peace, weary.From }.Any(x => x < 0) || weary.Stone < 1 || weary.From >= 1 || weary.Mood is < 0 or > 1 || weary.Spirit is < 0 or > 1)
            errors.Add("military: weariness values out of range");
        if (veterans.Battles < 0 || veterans.Strike < 1 || veterans.Drill < 0) errors.Add("military: veterans values out of range");
        if (named.Strike < 1 || named.Wear is < 0 or > 1 || named.Heir is <= 0 or > 1 || named.Deeds.Any(d => s.Skills.Deeds.All(x => x.Id != d)) || named.Names.Any(n => n.Value.Count == 0 || !s.Military.Gear.Items.ContainsKey(n.Key)))
            errors.Add("military: named weapons need known deeds, items that wear out, and names");
        if (trophies.HeadMood is < 0 or > 1 || trophies.HeadsMost < 0) errors.Add("military: trophies: heads out of range");
        if (trophies.BandFrom < 0 || trophies.Most < 0 || trophies.Holds < 0 || trophies.Holds * trophies.Most >= 1) errors.Add("military: trophies values out of range");
        foreach (var b in s.Buildings)
            if (b.Cells < 0 || b.Cells > 0 && (b.Walkable || b.Workers <= 0)) errors.Add($"building '{b.Id}': cells must not be negative and need a warder's place");
        foreach (var id in morale.Deeds)
            if (s.Skills.Deeds.All(d => d.Id != id)) errors.Add($"military: morale names an unknown deed '{id}'");
        if (t5.DailyChance is < 0 or > 1) errors.Add("threats: dailyChance must be in 0..1");
        if (t5.MinDaysBetween < 0 || t5.AlarmRadius <= 0 || t5.MaxStaySeconds <= 0 || t5.StealTime < 0 || t5.LogSize <= 0)
            errors.Add("threats: minDaysBetween, alarmRadius, maxStaySeconds, stealTime or logSize out of range");

        var watch = t5.Watch;
        if (watch.Enabled && (new[] { watch.Awake, watch.Asleep, watch.Beat, watch.Stop, watch.Chase, watch.Scares, watch.From, watch.Prowl, watch.Fire }.Any(x => x <= 0)
                || watch.Awake <= watch.Asleep || watch.Torch <= watch.Awake || watch.Post <= watch.Awake || watch.Bell <= watch.Awake || watch.FireRoars is <= 0 or > 1 || watch.TorchCompany < 0))
            errors.Add("threats: a watch number is out of range (asleep < awake < torch, post, bell)");
        CheckUniqueIds(t5.Events.Select(e => e.Id), "event", errors);
        foreach (var e in t5.Enemies)
            if (e.Behavior == EnemyBehavior.Lurker != (e.Lair is not null) || e.Lair is { } lair && (s.Terrains.All(t => t.Id != lair.Terrain || !t.Walkable) || lair.Within <= lair.Apart || lair.Apart < 0 || lair.Drag is <= 0 or > 1 || lair.Helpers < 1 || lair.Reach <= 0 || lair.Calls < 0))
                errors.Add($"enemy '{e.Id}': a lurker, and only a lurker, needs a lair on walkable ground with values in range");
        foreach (var e in t5.Enemies)
        {
            if (e.Thrown is { } fall && (t5.Enemies.All(x => x.Id != fall.Rider || x.Thrown is not null) || t5.Enemies.All(x => x.Id != fall.Beast || x.Thrown is not null) || fall.Chance < 0 || fall.BeastChance < 0 || fall.Chance + fall.BeastChance > 1 || fall.Health is <= 0 or > 1))
                errors.Add($"enemy '{e.Id}': thrown needs a known rider and beast on foot, chances that make up at most 1 and health 0<..1");
            if (e.Tracks is { } tracks && (tracks.Days < 1 || tracks.Apart <= 0 || !tracks.Message.Contains("{0}"))) errors.Add($"enemy '{e.Id}': tracks are found a day or more before, some way off, and their message tells how many ({{0}})");
        }
        var risen = t5.Risen;
        if (risen.Enemy.Length > 0 && (t5.Enemies.All(e => e.Id != risen.Enemy || e.Behavior != EnemyBehavior.Haunter) || risen.WarnDays < 0 || risen.AfterDays < risen.WarnDays || risen.AfterDays >= t5.Burial.LieDays
            || risen.Chance is < 0 or > 1 || risen.Drink is < 0 or > 1 || risen.Tires is < 0 or > 1 || risen.DrinkTime <= 0 || risen.Houses < 1 || risen.EveryDays < 1 || risen.Spares <= risen.Drink || risen.Spares > 1)) errors.Add("threats: risen: no such haunter, or a value out of range");
        foreach (var e in t5.Events)
        {
            var owner = $"event '{e.Id}'";
            if (e.Along is { } along && (t5.Enemies.All(x => x.Id != along) || e.AlongFrom < 1)) errors.Add($"{owner}: unknown enemy '{along}' along, or alongFrom below 1");
            if (e.Weight <= 0) errors.Add($"{owner}: weight must be positive");
            if (e.Omen is { } omen && (omen.Days < 1 || string.IsNullOrWhiteSpace(omen.Message))) errors.Add($"{owner}: an omen needs words and comes at least a day before");
            if (e.Kind == ThreatKind.Risen && t5.Risen.Enemy.Length == 0) errors.Add($"{owner}: nobody rises (threats.json, \"risen\")");
            if (e.NightChance is < 0 or > 1) errors.Add($"{owner}: nightChance must be within 0..1");
            if (e.MinDay < 0 || e.CooldownDays < 0 || e.MinPopulation < 0 || e.CountPerSettlers < 0) errors.Add($"{owner}: negative value");
            foreach (var x in e.Seasons) if (!seasonIds.Contains(x)) errors.Add($"{owner}: unknown season '{x}'");
            foreach (var x in e.Weather) if (!weatherIds.Contains(x)) errors.Add($"{owner}: unknown weather '{x}'");
            switch (e.Kind)
            {
                case ThreatKind.Raid when e.Enemy is null || t5.Enemies.All(x => x.Id != e.Enemy):
                    errors.Add($"{owner}: unknown enemy '{e.Enemy}'");
                    break;
                case ThreatKind.Disease when e.Disease is null || t5.Diseases.All(x => x.Id != e.Disease):
                    errors.Add($"{owner}: unknown disease '{e.Disease}'");
                    break;
                case ThreatKind.Hail when e.Amount is <= 0 or > 1:
                    errors.Add($"{owner}: amount must be in (0, 1]");
                    break;
            }
            if (e.Kind is ThreatKind.Raid or ThreatKind.Disease or ThreatKind.Migrants && e.Count <= 0)
                errors.Add($"{owner}: count must be positive");
        }
        foreach (var t in s.Terrains)
            if (t.Cover <= 0) errors.Add($"terrain '{t.Id}': cover must be positive");
    }

    private static void CheckNeedFactors(string owner, Dictionary<string, double> factors, HashSet<string> needIds, List<string> errors)
    {
        foreach (var (need, factor) in factors)
        {
            if (!needIds.Contains(need)) errors.Add($"{owner}: unknown need '{need}'");
            if (factor < 0) errors.Add($"{owner}: factor for '{need}' must not be negative");
        }
    }

    private static void ValidateCondition(DefSet s, List<string> errors)
    {
        var c = s.Condition;
        if (c.WornAt is <= 0 or > 1) errors.Add($"{ConditionFile}: wornAt must be within (0, 1]");
        if (c.DamagedBelow is <= 0 or > 1) errors.Add($"{ConditionFile}: damagedBelow must be within (0, 1]");
        if (c.DamagedWorkPenalty is < 0 or >= 1) errors.Add($"{ConditionFile}: damagedWorkPenalty must be within [0, 1)");
        if (c.WearDays <= 0) errors.Add($"{ConditionFile}: wearDays must be positive");
        if (c.DecayPerDay < 0) errors.Add($"{ConditionFile}: decayPerDay must not be negative");
        if (c.WearSpread is < 0 or >= 1) errors.Add($"{ConditionFile}: wearSpread must be within [0, 1)");
        if (c.RepairAtWear is <= 0 or > 1) errors.Add($"{ConditionFile}: repairAtWear must be within (0, 1]");
        if (c.RepairBelowHp is <= 0 or > 1) errors.Add($"{ConditionFile}: repairBelowHp must be within (0, 1]");
        if (c.RepairCostShare is < 0 or > 1) errors.Add($"{ConditionFile}: repairCostShare must be within [0, 1]");
        if (c.RepairWorkShare is <= 0 or > 1) errors.Add($"{ConditionFile}: repairWorkShare must be within (0, 1]");
        if (c.RuinMoveCost < 1) errors.Add($"{ConditionFile}: ruinMoveCost must be at least 1");
        if (c.ClearWorkShare is <= 0 or > 1) errors.Add($"{ConditionFile}: clearWorkShare must be within (0, 1]");
        if (c.ClearSalvageShare is < 0 or > 1) errors.Add($"{ConditionFile}: clearSalvageShare must be within [0, 1]");
        if (c.RestoreCostShare is < 0 or > 1) errors.Add($"{ConditionFile}: restoreCostShare must be within [0, 1]");
        if (c.RestoreWorkShare is <= 0 or > 1) errors.Add($"{ConditionFile}: restoreWorkShare must be within (0, 1]");
        CheckStages("wearStages", c.WearStages);
        CheckStages("sootStages", c.SootStages);
        void CheckStages(string name, List<double> stages)
        {
            if (stages.Count == 0 || stages.Any(x => x is <= 0 or > 1) || stages.Zip(stages.Skip(1)).Any(p => p.Second <= p.First))
                errors.Add($"{ConditionFile}: {name} must be one or more rising values within (0, 1]");
        }
        foreach (var b in s.Buildings)
        {
            if (b.WearDays is < 0) errors.Add($"building '{b.Id}': wearDays must not be negative");
            if (b.StormFactor < 0) errors.Add($"building '{b.Id}': stormFactor must not be negative");
        }
        if (c.StormWearFactor < 0 || c.StormSpread is < 0 or > 1)
            errors.Add($"{ConditionFile}: stormWearFactor must not be negative and stormSpread must be within 0..1");
        foreach (var season in s.Climate.Seasons)
            if (season.Wear < 0) errors.Add($"season '{season.Id}': wear must not be negative");
    }

    private static void ValidateCombos(DefSet s, List<string> errors)
    {
        var c = s.Combos;
        if (c.MaxWorkSpeed is < 0 or > 1 || c.MaxCarry < 0 || c.MaxMood is < 0 or > 1)
            errors.Add("combos: maxWorkSpeed and maxMood must be within 0..1, maxCarry not negative");
        CheckUniqueIds(c.Combos.Select(x => x.Id), "combo", errors);
        // Duplicate building ids are reported elsewhere; the first one wins here.
        var buildings = s.Buildings.DistinctBy(b => b.Id).ToDictionary(b => b.Id);
        foreach (var x in c.Combos)
        {
            var where = $"combo '{x.Id}'";
            if (string.IsNullOrWhiteSpace(x.Name)) errors.Add($"{where}: name is required");
            if (!buildings.ContainsKey(x.A) || !buildings.ContainsKey(x.B)) errors.Add($"{where}: unknown building '{(buildings.ContainsKey(x.A) ? x.B : x.A)}'");
            if (x.Within < 0 || x.Within > 50) errors.Add($"{where}: within must be 0..50 m");
            if (x.MaxPerA < 1 || x.MaxPerB < 1) errors.Add($"{where}: maxPerA and maxPerB must be at least 1");
            if (x.Bonuses.Count == 0) errors.Add($"{where}: needs at least one bonus");
            foreach (var bonus in x.Bonuses)
            {
                var ok = bonus.Kind switch
                {
                    ComboBonusKind.WorkSpeed => bonus.Amount is > 0 and <= 1,
                    ComboBonusKind.Carry => bonus.Amount >= 1 && bonus.Amount == Math.Floor(bonus.Amount),
                    ComboBonusKind.Mood => bonus.Amount is > 0 and <= 1,
                    _ => false,
                };
                if (!ok) errors.Add($"{where}: bonus {bonus.Kind} amount {bonus.Amount} out of range (work speed and mood 0..1, carry whole units)");
                // A bonus must reach a building that can use it.
                foreach (var target in Targets(x, bonus.Target))
                {
                    if (!buildings.TryGetValue(target, out var b)) continue;
                    var usable = bonus.Kind switch
                    {
                        ComboBonusKind.Mood => b.Beds > 0,
                        _ => b.Workers > 0,
                    };
                    if (!usable) errors.Add($"{where}: {bonus.Kind} bonus goes to '{target}', which has no {(bonus.Kind == ComboBonusKind.Mood ? "residents" : "workers")}");
                }
            }
        }

        static IEnumerable<string> Targets(ComboDef x, ComboTarget t) => t switch
        {
            ComboTarget.A => [x.A],
            ComboTarget.B => [x.B],
            _ => [x.A, x.B],
        };
    }

    private static void CheckUniqueIds(IEnumerable<string> ids, string kind, List<string> errors)
    {
        var seen = new HashSet<string>();
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id)) errors.Add($"{kind}: empty id");
            else if (!seen.Add(id)) errors.Add($"{kind}: duplicate id '{id}'");
        }
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColourRegex();

    private sealed record TerrainFileModel
    {
        public List<TerrainDef> Terrains { get; init; } = [];
    }

    private sealed record ResourcesFileModel
    {
        public List<ResourceCategoryDef> Categories { get; init; } = [];
        public List<ResourceDef> Resources { get; init; } = [];
        public StoringSettings Storing { get; init; } = new();
    }

    private sealed record BuildingsFileModel
    {
        public List<BuildingCategoryDef> Categories { get; init; } = [];
        public List<BuildingDef> Buildings { get; init; } = [];
        public List<RoadDef> Roads { get; init; } = [];
        public TrailSettings Trails { get; init; } = new();
    }

    private sealed record RecipesFileModel
    {
        public List<RecipeDef> Recipes { get; init; } = [];
    }

    private sealed record CropsFileModel
    {
        public List<CropDef> Crops { get; init; } = [];
        public SoilSettings Soil { get; init; } = new();
    }

    private sealed record TechsFileModel
    {
        public List<TechDef> Techs { get; init; } = [];
    }

    private sealed record RacesFileModel
    {
        public List<RaceDef> Races { get; init; } = [];
    }
}
