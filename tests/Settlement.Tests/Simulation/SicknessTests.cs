using System.Text.Json.Nodes;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Every sickness has a cause the player can remove (stage С6, Б1).</summary>
public class SicknessTests
{
    private static readonly double Day = TestData.Defs.Calendar.SecondsPerDay;
    private static readonly Vec2 WellPos = new(20, 30);

    private static GameWorld World(int settlers = 1, DefDatabase? defs = null)
    {
        var w = TestData.FlatWorld(defs ?? TestData.Defs, 60);
        w.ThreatsEnabled = true;
        w.Day = 10;
        ClimateTests.SetClimate(w, "summer");
        for (var i = 0; i < settlers; i++) w.AddSettler("human", new Vec2(60 + i * 2, 60));
        return w;
    }

    private static double Strength(GameWorld w, SicknessCause cause) => SicknessRules.Strength(w, w.Settlers.First(), cause, w.Day);

    private static double Chance(GameWorld w, string disease) =>
        Enum.GetValues<SicknessCause>().Sum(c => SicknessRules.ChancePerDay(w, w.Settlers.First(), w.Defs.Disease(disease), c, w.Day));

    private static Settler Housed(GameWorld w)
    {
        var s = w.Settlers.First();
        s.Home = w.AddBuilding("house", new Vec2(90, 90), 0, complete: true).Id;
        w.GetState(s.Home.Value)!.Residents.Add(s.Id);
        Array.Fill(s.Needs, 1);
        return s;
    }

    private static BuildingId PenWithACow(GameWorld w, Vec2 at)
    {
        var pen = w.AddBuilding("pen", at, 0, complete: true).Id;
        var l = w.Livestock;
        l.Animals[l.NextId] = new Animal(l.NextId++, "cow", Sex.Female, -90, at) { Pen = pen, Satiety = 0.9 };
        return pen;
    }

    [Fact]
    public void AWarmHousedFedPersonOfACleanVillageCannotFallSickInFairWeather()
    {
        var w = World();
        Housed(w);
        foreach (var d in w.Defs.Threats.Diseases) Assert.Equal(0, Chance(w, d.Id));
    }

    [Fact]
    public void ColdRainAndNoHomeEachBringAChill()
    {
        var w = World();
        var s = Housed(w);
        s.Needs[w.Defs.NeedIndex("warmth")] = 0;
        Assert.Equal(1, Strength(w, SicknessCause.Cold));
        s.Needs[w.Defs.NeedIndex("warmth")] = 1;

        ClimateTests.SetClimate(w, "autumn", "rain");
        var clothed = Strength(w, SicknessCause.Wet);
        s.Needs[w.Defs.NeedIndex("clothing")] = 0;
        Assert.True(Strength(w, SicknessCause.Wet) > clothed * 2, "good clothes keep the rain off");
        s.Plan.Add(new TaskStep(StepKind.Wait) { Building = s.Home });
        s.StepStarted = true;
        Assert.Equal(0, Strength(w, SicknessCause.Wet)); // under a roof

        ClimateTests.SetClimate(w, "summer");
        s.Home = null;
        Assert.True(Chance(w, "chill") > 0);
    }

    [Fact]
    public void HerdsAndGravesNearAWellSpoilItAndOnlyThoseWhoDrinkThereSuffer()
    {
        var w = World();
        var s = Housed(w);
        var well = w.AddBuilding("well", WellPos, 0, complete: true).Id;
        Assert.Equal(0, WaterRules.Dirt(w, well));

        var pen = PenWithACow(w, WellPos + new Vec2(18, 0));
        var clean = WaterRules.Dirt(w, well);
        Assert.True(clean > 0);
        Assert.Equal(pen, WaterRules.Taints(w, well)[0].By.Id);
        w.GetState(pen)!.Dung = 1000;
        Assert.True(WaterRules.Dirt(w, well) > clean);

        Assert.Equal(0, Chance(w, "flux"));
        (s.DrankAt, s.DrankWhen) = (well, w.Day - 0.5);
        Assert.True(Chance(w, "flux") > 0);
        s.DrankWhen = w.Day - 5; // long ago
        Assert.Equal(0, Chance(w, "flux"));

        w.Livestock.Animals.Clear(); // an empty pen does no harm
        Assert.Equal(0, WaterRules.Dirt(w, well));
        var yard = w.AddBuilding("cemetery", WellPos + new Vec2(0, 14), 0, complete: true).Id;
        Assert.Equal(0, WaterRules.Dirt(w, well));
        for (var i = 0; i < 5; i++) w.GetState(yard)!.Graves.Add(new Grave(500 + i, "Давній", 1, "fever"));
        Assert.True(WaterRules.Dirt(w, well) > 0);
    }

    [Fact]
    public void AFarPenLeavesTheWellClean()
    {
        var w = World();
        var well = w.AddBuilding("well", WellPos, 0, complete: true).Id;
        PenWithACow(w, WellPos + new Vec2(45, 0));
        Assert.Empty(WaterRules.Taints(w, well));
    }

    [Fact]
    public void WhoDrinksRemembersTheWell()
    {
        var f = new EconomyFixture(settlers: 1, wood: 0, stone: 0, forest: false);
        var well = f.World.AddBuilding("well", new Vec2(60, 60), 0, complete: true).Id;
        var s = f.World.Settlers.Single();
        s.Needs[f.World.Defs.NeedIndex("water")] = 0.1;
        f.RunUntil(() => s.DrankAt == well, Day);
        Assert.InRange(s.DrankWhen, 0, 1);
    }

    [Fact]
    public void AnUnburiedBodyBringsFeverToThoseNearIt()
    {
        var w = World();
        var s = Housed(w);
        w.Die(w.AddSettler("human", s.Position + new Vec2(3, 0)), "wolf", w.Day - 0.1);
        Assert.Equal(0, Strength(w, SicknessCause.Bodies)); // not yet
        Assert.Equal(1, SicknessRules.Strength(w, s, SicknessCause.Bodies, w.Day + 1));
        s.Position += new Vec2(40, 0);
        Assert.Equal(0, SicknessRules.Strength(w, s, SicknessCause.Bodies, w.Day + 1));
    }

    [Fact]
    public void OnlySomeCaravansBringASicknessAndOnlyToThoseNear()
    {
        var w = World();
        var s = Housed(w);
        Caravan Come(int id) => new(id, s.Position, new Vec2(0, 0), new BuildingId(1));
        var sick = Enumerable.Range(1, 400).Where(i => SicknessRules.IsSick(w, Come(i))).ToList();
        Assert.InRange(sick.Count, 400 * w.Defs.Threats.Sickness.SickCaravans * 0.5, 400 * w.Defs.Threats.Sickness.SickCaravans * 1.7);
        w.Caravans.Add(Come(sick[0]));
        Assert.Equal(1, Strength(w, SicknessCause.Strangers));
        w.Caravans[0].Position += new Vec2(30, 0);
        Assert.Equal(0, Strength(w, SicknessCause.Strangers));
    }

    [Fact]
    public void HungerSleeplessnessAndTheRaceDecideHowEasilyOneFallsSick()
    {
        var w = World();
        var s = Housed(w);
        var usual = SicknessRules.Frailty(w, s, "chill");
        s.Needs[w.Defs.NeedIndex("food")] = 0;
        var hungry = SicknessRules.Frailty(w, s, "chill");
        s.Rest = 0;
        Assert.True(usual < hungry && hungry < SicknessRules.Frailty(w, s, "chill"));
        Assert.Equal(["голод", "недосипання"], SicknessRules.Weaknesses(w, s));
        var dwarf = w.AddSettler("dwarf", s.Position);
        Array.Fill(dwarf.Needs, 1);
        dwarf.Born = s.Born;
        Assert.True(SicknessRules.Frailty(w, dwarf, "chill") < usual);
    }

    [Theory]
    [InlineData("fever")]
    [InlineData("flux")]
    [InlineData("chill")]
    public void AStrongGrownUpOutlivesASicknessAndAWeakOneNeedsCare(string id)
    {
        var w = World();
        var s = Housed(w);
        s.Born = w.Day - w.Defs.Population.Life.DaysPerYear * 30;
        (s.Health, s.Rest, s.Disease, s.DiseaseLeft) = (1, 1, id, w.Defs.Disease(id).DurationDays);
        var strong = HealingRules.Course(w, s).Harm;
        Assert.False(HealingRules.IsDying(w, s));
        (s.Rest, s.Needs[w.Defs.NeedIndex("food")]) = (0, 0);
        Assert.Equal(strong * SicknessRules.Burden(w, s), HealingRules.Course(w, s).Harm, 9);
        Assert.True(HealingRules.Course(w, s).Harm > strong * 2);
        if (id == "chill") return; // nobody dies of a cold alone
        Assert.True(HealingRules.IsDying(w, s));
        Assert.Contains("Без травниці може не встояти", Settlement.Presentation.Interface.CareText.Of(w, s));
        Assert.Contains("голод, недосипання", Settlement.Presentation.Interface.CareText.Of(w, s));
    }

    /// <summary>A child that nobody treats dies of a fever; with a healer's herbs it lives.</summary>
    [Fact]
    public void AChildWithAFeverLivesOnlyWithCare()
    {
        var w = World();
        var s = Housed(w);
        s.Born = w.Day - w.Defs.Population.Life.DaysPerYear * 5;
        (s.Health, s.Rest, s.Disease, s.DiseaseLeft) = (1, 1, "fever", w.Defs.Disease("fever").DurationDays);
        Assert.True(HealingRules.IsDying(w, s));
        Assert.Contains(Settlement.Presentation.Interface.Advisor.All(w), a => a.Id == "dying" && a.Text.Contains(s.Name) && a.Building == "healer");
        HealingRules.Give(s, 1, herbs: true, quality: 1);
        Assert.False(HealingRules.IsDying(w, s));
    }

    /// <summary>The village lives beside its pen: people fall sick of the water, and the game says so.</summary>
    [Fact]
    public void PeopleWhoDrinkFoulWaterFallSickAndTheCauseIsTold()
    {
        var defs = TestData.With(d => d with { Threats = d.Threats with { Events = [], Diseases = d.Threats.Diseases.Select(x => x.Id == "flux" ? x with { From = new() { [SicknessCause.Water] = 5 } } : x with { From = [] }).ToList() } });
        var f = new EconomyFixture(settlers: 4, wood: 0, stone: 0, forest: false, defs: defs);
        var w = f.World;
        w.ThreatsEnabled = true;
        var well = w.AddBuilding("well", new Vec2(60, 60), 0, complete: true).Id;
        PenWithACow(w, new Vec2(80, 60));
        var fell = new List<SettlerFellSick>();
        f.Sim.Events.Subscribe<SettlerFellSick>(fell.Add);
        f.RunUntil(() => { Feed(w); return fell.Any(e => e.Cause == SicknessCause.Water); }, Day * 12);
        Assert.True(w.Day >= w.Defs.Threats.Sickness.FromDay);
        var e = fell.First(x => x.Cause == SicknessCause.Water);
        Assert.Equal("flux", e.Disease);
        Assert.Contains(w.EventLog, l => l.Text.Contains("брудна вода"));
        if (w.GetSettler(e.Id) is { Disease: not null } s) Assert.Equal(well.Value, s.SickBy);
    }

    [Fact]
    public void APeacefulGameHasNoSickness()
    {
        var w = World();
        w.Settlers.First().Home = null;
        w.ThreatsEnabled = false;
        Assert.False(SicknessRules.IsOn(w));
    }

    [Fact]
    public void ImmunityIsToTheSameDiseaseOnly()
    {
        var w = World();
        var s = Housed(w);
        SicknessRules.FallSick(w, s, w.Defs.Disease("chill"), SicknessCause.Wet);
        Assert.Contains("негода", SicknessRules.Origin(w, s));
        Assert.True(w.Cure(s));
        Assert.Null(SicknessRules.Origin(w, s));
        Assert.False(SicknessRules.MayCatch(w, s, "chill"));
        Assert.True(SicknessRules.MayCatch(w, s, "fever"));
        w.Day += 100;
        Assert.True(SicknessRules.MayCatch(w, s, "chill"));
    }

    [Fact]
    public void TheCauseTheWellAndTheImmunityAreSaved()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, 777);
        var s = sim.World.Settlers.First();
        SicknessRules.FallSick(sim.World, s, sim.World.Defs.Disease("flux"), SicknessCause.Water, 7);
        (s.DrankAt, s.DrankWhen) = (new BuildingId(7), 3.5);
        s.Immune["chill"] = 20;
        var loaded = SaveFile.Load(TestData.Defs, SaveFile.Write(sim)).World.Settlers.First();
        Assert.Equal((s.Disease, s.SickFrom, s.SickBy, s.DrankAt, s.DrankWhen), (loaded.Disease, loaded.SickFrom, loaded.SickBy, loaded.DrankAt, loaded.DrankWhen));
        Assert.Equal(20, loaded.Immune["chill"]);
    }

    [Fact]
    public void AnOldGameKeepsItsImmunityToFever()
    {
        var root = new JsonObject { ["World"] = new JsonObject { ["Settlers"] = new JsonArray(new JsonObject { ["ImmuneUntilDay"] = 9.0 }, new JsonObject { ["ImmuneUntilDay"] = 0.0 }) } };
        SaveFile.Migrate(40, root);
        var people = root["World"]!["Settlers"]!.AsArray();
        Assert.Equal(9, people[0]!["Immune"]!["fever"]!.GetValue<double>());
        Assert.Null(people[1]!["Immune"]);
    }

    [Fact]
    public void TheWellsOfAnOldGameStayCleanForSomeDaysAndTheGameWarns()
    {
        var root = new JsonObject { ["World"] = new JsonObject { ["Day"] = 30L } };
        SaveFile.Migrate(40, root);
        Assert.Equal(30, root["World"]!["CleanWaterFrom"]!.GetValue<long>());

        var w = World();
        var well = w.AddBuilding("well", WellPos, 0, complete: true).Id;
        PenWithACow(w, WellPos + new Vec2(18, 0));
        w.CleanWaterFrom = w.Day;
        Assert.Equal(0, WaterRules.Dirt(w, well));
        Assert.Equal("water-grace", Settlement.Presentation.Interface.Advisor.Of(w)?.Id);
        w.Day += w.Defs.Threats.Sickness.WaterGrace;
        Assert.True(WaterRules.Dirt(w, well) > 0);
        Assert.NotEqual("water-grace", Settlement.Presentation.Interface.Advisor.Of(w)?.Id);

        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, 777);
        sim.World.CleanWaterFrom = 4;
        Assert.Equal(4, SaveFile.Load(TestData.Defs, SaveFile.Write(sim)).World.CleanWaterFrom);
    }

    private static void Feed(GameWorld w)
    {
        foreach (var s in w.Settlers)
            for (var i = 0; i < s.Needs.Length; i++)
                if (w.Defs.Needs[i].Id != "water") s.Needs[i] = 1;
    }
}
