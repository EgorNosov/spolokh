using System.Text.Json.Nodes;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Climate;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Clean water (stage С6, Б2): mud, clearing, the bathhouse, the names of wells, the hint while placing.</summary>
public class WaterTests
{
    private static readonly Vec2 WellPos = new(52, 72), BathPos = new(56, 60);

    private static EconomyFixture Village(bool bath = false, int firewood = 200, params int[] ages)
    {
        var f = new EconomyFixture(0, forest: false, defs: TestData.Lossless);
        f.World.AddToStorages("bread", 100, EconomyFixture.StorePos);
        if (firewood > 0) f.World.AddToStorages("firewood", firewood, EconomyFixture.StorePos);
        f.World.AddBuilding("well", WellPos, 0, complete: true);
        f.World.AddBuilding("house", new Vec2(40, 80), 0, complete: true);
        if (bath) f.World.AddBuilding("bathhouse", BathPos, 0, complete: true);
        foreach (var age in ages) f.World.AddSettler("human", new Vec2(40, 68), null, [age, age]);
        f.Run(1); // the first day chooses its weather
        Hold(f, "clear");
        return f;
    }

    private static void Hold(EconomyFixture f, string weather)
    {
        f.World.Climate.Next = null;
        f.World.Climate.Hold(new WeatherSpell(f.World.Defs.Weather.ToList().FindIndex(x => x.Id == weather), 1, 0, 0.1));
        f.World.Climate.Blend = 1;
    }

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static SiltSettings Silt(EconomyFixture f) => f.World.Defs.Threats.Sickness.Silt;
    private static BuildingState Well(EconomyFixture f) => f.World.GetState(WellId(f))!;
    private static BuildingId WellId(EconomyFixture f) => f.World.Buildings.First(b => b.DefId == "well").Id;
    private static bool Told(EconomyFixture f, string id) => f.World.EventLog.Any(e => e.EventId == id);

    [Fact]
    public void OnlyAStormBringsMuchMudAndItSpoilsTheWater()
    {
        var f = Village();
        Assert.Equal(Silt(f).PerDay, WaterRules.MudPerDay(f.World), 6);
        f.Run(Day(f) * 0.3);
        Assert.InRange(Well(f).Silt, 1e-6, 0.01);
        Assert.Equal("Вода: чиста", WaterText.Of(f.World, WellId(f)));

        Hold(f, "thunder");
        Assert.True(WaterRules.MudPerDay(f.World) > 0.5);
        f.Run(Day(f) * 0.6);
        Assert.InRange(Well(f).Silt, Silt(f).Foul, Silt(f).Most);
        Assert.True(WaterRules.IsFoul(f.World, WellId(f)));
        Assert.True(Told(f, "water_foul"));
        Assert.Contains("Мулу", WaterText.Of(f.World, WellId(f)));
        Assert.Single(f.World.EventLog, e => e.EventId == "water_foul");
    }

    [Fact]
    public void MudNeverPassesItsLimitAndTheWeatherOfAnOldGameStillCounts()
    {
        var f = Village();
        Hold(f, "thunder");
        f.World.CleanWaterFrom = 0; // days of grace are for pens and graves only
        Well(f).Silt = Silt(f).Most - 0.001;
        f.Run(20);
        Assert.Equal(Silt(f).Most, Well(f).Silt, 6);
        Assert.Equal(Silt(f).Most, WaterRules.Dirt(f.World, WellId(f)), 6);
    }

    [Fact]
    public void ALittleMudIsHarmlessAndMuchOfItIsLessDangerousThanAPen()
    {
        var f = Village();
        Well(f).Silt = Silt(f).Clean / 2;
        Assert.Equal(0, WaterRules.Danger(f.World, WellId(f)));
        Well(f).Silt = 0.4;
        Assert.Equal(0.4 * Silt(f).Harm, WaterRules.Danger(f.World, WellId(f)), 6);
        Assert.Equal(0.4, WaterRules.Dirt(f.World, WellId(f)), 6);
    }

    [Fact]
    public void SomebodyWithoutATradeClearsTheWell()
    {
        var f = Village(ages: [30, 30, 30]);
        Well(f).Silt = 0.3;
        f.Run(12);
        Assert.True(Well(f).Foul);
        Assert.Single(f.World.Settlers, s => s.Plan.Any(p => p.Kind == StepKind.CleanWell)); // one is enough
        f.RunUntil(() => Well(f).Silt < 0.01, 120);
        Assert.False(Well(f).Foul);
        Assert.True(Told(f, "water_clean"));
    }

    [Fact]
    public void NobodyClearsItWhileTheStormGoesOn()
    {
        var f = Village(ages: [30, 30]);
        Hold(f, "thunder");
        Well(f).Silt = 0.4;
        f.Run(60);
        Assert.True(Well(f).Silt >= 0.4);
    }

    [Theory]
    [InlineData(0.2, false)]
    [InlineData(0.4, true)]
    public void PeopleLeaveTheirWorkOnlyForAVeryMuddyWell(double silt, bool leaves)
    {
        var f = Village(ages: [30]);
        var s = f.World.Settlers.First();
        var camp = f.World.AddBuilding("woodcutter", new Vec2(80, 60), 0, complete: true).Id;
        f.World.GetState(camp)!.WorkerLimit = 1;
        s.Workplace = camp;
        f.World.GetState(camp)!.Workers.Add(s.Id);
        Well(f).Silt = silt;
        f.Run(80);
        Assert.Equal(leaves, Well(f).Silt < 0.1);
    }

    [Fact]
    public void ClearingDoesNotHelpAgainstAPen()
    {
        var f = Village(ages: [30]);
        var pen = f.World.AddBuilding("pen", WellPos + new Vec2(18, 0), 0, complete: true).Id;
        f.World.GetState(pen)!.WorkerLimit = 0; // it is not taken on as a herder
        var l = f.World.Livestock;
        l.Animals[l.NextId] = new Animal(l.NextId++, "cow", Sex.Female, -90, WellPos + new Vec2(18, 0)) { Pen = pen, Satiety = 0.9 };
        Well(f).Silt = 0.3;
        f.RunUntil(() => Well(f).Silt < 0.01, 200);
        Assert.True(WaterRules.IsFoul(f.World, WellId(f)));
        Assert.True(Well(f).Foul);
        Assert.False(Told(f, "water_clean"));
    }

    // ----- The bathhouse -----

    private static void RunToEvening(EconomyFixture f) => f.RunUntil(() => Math.Abs(f.World.DayPosition(f.Sim.GameSeconds) - 0.95) < 0.002, Day(f) * 1.1);

    [Fact]
    public void InTheEveningOneHeatsTheBathAndEverybodyWashes()
    {
        var f = Village(bath: true, ages: [30, 30, 30]);
        var wood = f.World.StockTotal("firewood");
        var heaters = new HashSet<SettlerId>();
        f.RunUntil(() =>
        {
            foreach (var s in f.World.Settlers.Where(s => s.CurrentStep?.Kind == StepKind.HeatBath)) heaters.Add(s.Id);
            return f.World.DayPosition(f.Sim.GameSeconds) > 0.95;
        }, Day(f) * 1.1);
        Assert.Single(heaters);
        Assert.All(f.World.Settlers, s => Assert.True(s.CleanUntil > f.World.Day + 4));
        Assert.True(f.World.StockTotal("firewood") < wood);
        Assert.Contains("Чистота", WaterText.Of(f.World, f.World.Settlers.First(), f.World.Day));

        // Clean for days: the next evening nobody heats it again.
        f.RunUntil(() => { Assert.DoesNotContain(f.World.Settlers, s => s.CurrentStep?.Kind is StepKind.HeatBath or StepKind.Wash); return false; }, Day(f) * 0.95, fail: false);
    }

    [Fact]
    public void TheCleanFallSickLessOften()
    {
        var f = Village(ages: [30]);
        var s = f.World.Settlers.First();
        var before = SicknessRules.Frailty(f.World, s, "chill");
        s.CleanUntil = f.World.Day + 1;
        Assert.Equal(before * f.World.Defs.Threats.Sickness.Washed, SicknessRules.Frailty(f.World, s, "chill"), 6);
        f.World.Day += 1;
        Assert.Equal(before, SicknessRules.Frailty(f.World, s, "chill"), 6);
    }

    [Theory]
    [InlineData(5, 0.0)]   // the wood is for the homes
    [InlineData(200, 0.9)] // foul water
    public void NobodyWashesWithoutSpareWoodOrGoodWater(int firewood, double silt)
    {
        var f = Village(bath: true, firewood: firewood, ages: [30, 30, 30]);
        if (silt > 0) f.World.AddBuilding("pen", WellPos + new Vec2(18, 0), 0, complete: true);
        foreach (var s in f.World.Settlers) s.Disease = null;
        if (silt > 0)
        {
            var pen = f.World.Buildings.First(b => b.DefId == "pen").Id;
            var l = f.World.Livestock;
            l.Animals[l.NextId] = new Animal(l.NextId++, "cow", Sex.Female, -90, WellPos + new Vec2(18, 0)) { Pen = pen, Satiety = 0.9 };
        }
        RunToEvening(f);
        Assert.All(f.World.Settlers, s => Assert.Equal(0, s.CleanUntil));
        Assert.StartsWith("Не ", WaterText.Bath(f.World, f.World.Buildings.First(b => b.DefId == "bathhouse"), f.Sim.Clock.CurrentTick));
    }

    /// <summary>What was enough for a summer evening is not enough in winter: the homes burn more.</summary>
    [Fact]
    public void InWinterMoreWoodIsKeptForTheHomes()
    {
        var f = Village(bath: true, firewood: 0, ages: [30, 30, 30, 30, 30, 30, 30, 30]);
        var bath = f.World.Defs.Building("bathhouse").Bath!;
        int Needed(string season)
        {
            ClimateTests.SetClimate(f.World, season, "clear");
            f.World.AddToStorages("firewood", 1, EconomyFixture.StorePos);
            while (!WaterRules.CanSpareFuel(f.World, bath)) f.World.AddToStorages("firewood", 1, EconomyFixture.StorePos);
            return f.World.StockTotal("firewood");
        }
        var summer = Needed("summer");
        Assert.True(Needed("winter") > summer);
    }

    // ----- Placing and names -----

    [Fact]
    public void WhilePlacingItIsSaidWhatWouldSpoilTheWater()
    {
        var f = Village();
        var w = f.World;
        string At(string def, Vec2 at, BuildingId? moved = null) => WaterText.Placement(w, w.Defs.Building(def), w.BuildingFootprint(w.Defs.Building(def), at, 0), moved);
        Assert.Contains("Зіпсує воду: колодязь", At("cemetery", WellPos + new Vec2(14, 0)));
        Assert.Contains("Зіпсує воду", At("pen", WellPos + new Vec2(18, 0)));
        Assert.Equal("Колодязям не зашкодить", At("cemetery", WellPos + new Vec2(40, 0)));
        Assert.Equal("Вода буде чиста", At("well", WellPos + new Vec2(30, 0)));
        // An unfinished graveyard counts as well: its graves are to come.
        var graves = w.AddBuilding("cemetery", WellPos + new Vec2(40, 0), 0, complete: false).Id;
        Assert.Contains("Воду зіпсує цвинтар", At("well", WellPos + new Vec2(30, 0)));
        Assert.Equal("Колодязям не зашкодить", At("cemetery", WellPos + new Vec2(42, 0), graves));
        Assert.Contains("Вода для лазні є", At("bathhouse", BathPos));
        Assert.Contains("Немає колодязя", At("bathhouse", WellPos + new Vec2(50, 0)));
        Assert.Equal("", At("house", BathPos));
        Assert.Equal(0, WaterText.Ring(w, w.Defs.Building("house")));
    }

    [Fact]
    public void AWellIsNamedAfterWhoeverDugIt()
    {
        var f = Village(ages: [30]);
        Assert.Null(WaterText.Title(f.World, WellId(f)));
        var site = f.World.AddBuilding("well", new Vec2(30, 60), 0, complete: false).Id;
        f.RunUntil(() => f.World.IsComplete(site), Day(f) * 2);
        var name = f.World.Settlers.First().Name;
        Assert.Equal(name, f.World.GetState(site)!.DugBy);
        Assert.Equal("Криниця " + NameForms.Genitive(name), WaterText.Title(f.World, site));
        Assert.Contains(f.World.EventLog, e => e.Text == $"Викопано: криниця {NameForms.Genitive(name)}");
    }

    [Theory]
    [InlineData("Остап", "Остапа")]
    [InlineData("Андрій", "Андрія")]
    [InlineData("Данило", "Данила")]
    [InlineData("Микола", "Миколи")]
    [InlineData("Ясень", "Ясеня")]
    [InlineData("Кремінь", "Кременя")]
    [InlineData("Чебрець", "Чебреця")]
    [InlineData("Марта", "Марти")]
    [InlineData("Соломія", "Соломії")]
    [InlineData("Леся", "Лесі")]
    [InlineData("Ружа", "Ружі")]
    [InlineData("Папороть", "Папороті")]
    [InlineData("Ґудрун", "Ґудрун")]
    public void NamesAreDeclined(string name, string genitive) => Assert.Equal(genitive, NameForms.Genitive(name));

    [Fact]
    public void MudNamesAndWashingAreSavedAndOldGamesBeginWithout()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, 777);
        var well = sim.World.AddBuilding("well", sim.World.Settlers.First().Position + new Vec2(12, 0), 0, complete: true).Id;
        var state = sim.World.GetState(well)!;
        (state.Silt, state.Foul, state.DugBy) = (0.25, true, "Остап");
        sim.World.Settlers.First().CleanUntil = 7.5;
        var loaded = SaveFile.Load(TestData.Defs, SaveFile.Write(sim)).World;
        Assert.Equal((0.25, true, "Остап"), (loaded.GetState(well)!.Silt, loaded.GetState(well)!.Foul, loaded.GetState(well)!.DugBy));
        Assert.Equal(7.5, loaded.Settlers.First().CleanUntil);
        SaveFile.Migrate(41, new JsonObject());
    }
}
