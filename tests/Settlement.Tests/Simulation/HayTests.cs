using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Hay, the barn, horses in winter, children by the herd and the cow that is mourned (stage С5, Х2).</summary>
public class HayTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly LivestockSettings L = D.Livestock;
    private static readonly Vec2 PenPos = new(70, 60);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Pen, BuildingId Barn) Farm(string season, int cows = 2, int settlers = 1, int hay = 0, int level = 1)
    {
        var f = new EconomyFixture(settlers: settlers, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 200, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 100, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 70), 0, complete: true);
        if (settlers > 0) w.AddBuilding("house", new Vec2(48, 50), 0, complete: true);
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        w.GetState(pen)!.Level = level;
        var barn = w.AddBuilding("haybarn", new Vec2(70, 80), 0, complete: true).Id;
        w.GetState(barn)!.Storage!.Add("hay", hay);
        for (var i = 0; i < cows; i++) Add(f, pen);
        Season(f, season);
        return (f, pen, barn);
    }

    /// <summary>The climate and the calendar both: the outlook goes by days.</summary>
    private static void Season(EconomyFixture f, string id)
    {
        f.World.Creative.Season = D.Seasons.ToList().FindIndex(s => s.Id == id);
        ClimateTests.SetClimate(f.World, id);
    }

    private static Animal Add(EconomyFixture f, BuildingId pen, double age = 60, string? name = null)
    {
        var l = f.World.Livestock;
        var a = new Animal(l.NextId++, "cow", Sex.Female, f.Sim.GameSeconds / Day - age, PenPos + new Vec2(l.NextId % 3, 2)) { Pen = pen, Name = name };
        l.Animals[a.Id] = a;
        return a;
    }

    private static IEnumerable<Animal> Herd(EconomyFixture f) => f.World.Livestock.Animals.Values;
    /// <summary>Runs with the weather held.</summary>
    private static void Hold(EconomyFixture f, double seconds, string season, string weather = "clear", double snow = 0.9, Action? each = null)
    {
        for (var i = 0; i < seconds * f.Sim.Clock.TicksPerSecond; i++)
        {
            if (i % 20 == 0) { ClimateTests.SetClimate(f.World, season, weather); f.World.Climate.Snow = snow; f.World.Climate.Wet = 0; }
            each?.Invoke();
            f.Sim.StepOnce();
        }
    }

    [Fact]
    public void AHungryHerdIsGivenHayInSummerToo()
    {
        // A herd that came home hungry from far meadows starved next to a full barn.
        var (f, pen, _) = Farm("summer", hay: 100);
        foreach (var a in Herd(f)) a.Satiety = 0.1;
        Hold(f, Day * 0.4, "summer", snow: 0);
        Assert.True(f.World.StockTotal("hay") < 100);
        Assert.All(Herd(f), a => Assert.True(a.Satiety > 0.5, $"{a.Satiety}"));

        (f, pen, _) = Farm("summer", hay: 100);
        foreach (var a in Herd(f)) a.Satiety = 0.9;
        Hold(f, Day * 0.4, "summer", snow: 0);
        Assert.Equal(100, f.World.StockTotal("hay") + f.World.GetState(pen)!.Input!.Amount("hay"));
        Assert.Equal(0, f.World.GetState(pen)!.Input!.Amount("hay"));
    }

    [Fact]
    public void MowersFillTheBarnInSummerAndTheGrassGetsShorter()
    {
        var (f, pen, barn) = Farm("summer", cows: 3);
        f.World.GetState(pen)!.Paused = true;
        f.Run(1);
        var grass = f.World.Livestock.Grass.Sum();
        Hold(f, Day * 2.5, "summer", snow: 0);
        var hay = f.World.StockTotal("hay");
        Assert.InRange(hay, 20, 200);
        Assert.Equal(hay, f.World.GetState(barn)!.Storage!.Amount("hay"));
        Assert.True(f.World.Livestock.Grass.Sum() < grass);
        Assert.True(f.World.Livestock.Grass.Zip(f.World.Livestock.Room).All(x => x.First >= x.Second * L.Hay.Leave - 1e-6));
    }

    [Theory]
    [InlineData("winter", 0.0, WorkStatus.OutOfSeason)]
    [InlineData("spring", 0.0, WorkStatus.OutOfSeason)]
    [InlineData("summer", 0.9, WorkStatus.TooWet)]
    public void NobodyMowsOutOfSeasonOrInTheWet(string season, double wet, WorkStatus status)
    {
        var (f, pen, barn) = Farm(season);
        f.World.GetState(pen)!.Paused = true;
        for (var i = 0; i < 600; i++) { f.World.Climate.Wet = wet; f.Sim.StepOnce(); }
        Assert.Equal(0, f.World.StockTotal("hay"));
        Assert.Equal(status, f.World.GetState(barn)!.Status);
        if (status == WorkStatus.OutOfSeason) Assert.Empty(f.World.GetState(barn)!.Workers);
    }

    [Fact]
    public void MowersStopWhenTheWinterIsProvidedFor()
    {
        var (f, _, barn) = Farm("summer", cows: 1, hay: 290);
        Assert.InRange(HayRules.Wanted(f.World), 30, 200);
        f.Run(5);
        Assert.Equal(WorkStatus.StockLimitReached, f.World.GetState(barn)!.Status);
    }

    [Fact]
    public void HayGoesToHayBarnsOnlyAndNothingElseDoes()
    {
        var (f, _, barn) = Farm("summer", hay: 10);
        var w = f.World;
        var pile = w.GetState(barn)!.Storage!;
        Assert.False(w.Takes(pile, "wood"));
        Assert.Equal(0, w.RoomFor(pile, "bread"));
        Assert.True(w.RoomFor(pile, "hay") > 0);
        Assert.DoesNotContain(w.StoragesFor("hay", PenPos), x => x.Building.Id != barn);
        Assert.DoesNotContain(w.StoragesFor("bread", PenPos), x => x.Building.Id == barn);
        var before = w.StorageCapacityTotal;
        w.AddBuilding("haybarn", new Vec2(70, 100), 0, complete: true);
        Assert.Equal(before, w.StorageCapacityTotal);
        Assert.Equal(7, new EconomyFixture(settlers: 0, forest: false).World.AddToStorages("hay", 7, PenPos)); // no barn: no room
    }

    [Fact]
    public void InWinterTheHerderFeedsTheHerdFromTheBarn()
    {
        var (f, pen, _) = Farm("winter", cows: 4, hay: 250, level: 2);
        Hold(f, Day * 4, "winter");
        Assert.Equal(4, Herd(f).Count());
        Assert.All(Herd(f), a => Assert.True(a.Satiety > 0.2 && a.Health > 0.9, $"{a.Satiety:0.00} {a.Health:0.00}"));
        var eaten = 250 - f.World.StockTotal("hay") - f.World.GetState(pen)!.Input!.Amount("hay");
        // About what the outlook reckons with.
        Assert.InRange(eaten, HayRules.PerDay(f.World, pen, 0) * 4 * 0.6, HayRules.PerDay(f.World, pen, 0) * 4 * 1.2);
    }

    [Fact]
    public void WithoutHayTheHerdStarvesInWinterAndTheChronicleTellsWhy()
    {
        var (f, pen, _) = Farm("winter", cows: 2);
        Hold(f, Day * 3, "winter");
        Assert.Equal(WorkStatus.NoHay, f.World.GetState(pen)!.Status);
        Assert.Contains(f.World.EventLog, e => e.EventId == Chronicle.HungryHerd && e.Text.Contains("сіна"));
        Hold(f, Day * 6, "winter");
        Assert.Empty(Herd(f));
        Assert.Contains(f.World.EventLog, e => e.EventId == "animal_lost:hunger");
    }

    [Fact]
    public void ABarnSavesHayAndKeepsOutTheFrost()
    {
        (double Health, double PerDay) Frost(int level)
        {
            var (f, pen, _) = Farm("winter", cows: 2, hay: 200, level: level);
            foreach (var a in Herd(f)) a.Satiety = 1;
            Hold(f, Day, "winter", "frost");
            return (Herd(f).Average(a => a.Health), HayRules.PerDay(f.World, pen, 0));
        }
        var (open, roofed) = (Frost(1), Frost(2));
        Assert.InRange(open.Health, 0.85, 0.95);
        Assert.Equal(1, roofed.Health, 3);
        Assert.Equal(L.Cold.Eats, open.PerDay / roofed.PerDay, 2);
    }

    [Fact]
    public void InTheBarnByNightBeforeItByDay()
    {
        var (f, pen, _) = Farm("winter", cows: 3, hay: 200, level: 2);
        Assert.True(f.World.PlacesOf(pen) > D.Building("pen").Herding!.Places);
        f.RunUntil(() => f.World.Night, Day * 1.5);
        Hold(f, 30, "winter");
        Assert.All(Herd(f), a => Assert.True(HerdRules.IsUnderRoof(f.World, a), a.Position.ToString()));
        f.RunUntil(() => !f.World.Night, Day);
        Hold(f, 60, "winter");
        Assert.All(Herd(f), a => Assert.False(HerdRules.IsUnderRoof(f.World, a), a.Position.ToString()));
    }

    [Fact]
    public void HorsesEatHayThenGrainThenDie()
    {
        var (f, _, barn) = Farm("winter", cows: 0, settlers: 0, hay: 40);
        var w = f.World;
        w.AddToStorages("horses", 4, EconomyFixture.StorePos);
        w.AddToStorages("grain", 5, EconomyFixture.StorePos);
        Assert.Equal(4, HayRules.Horses(w));
        Hold(f, Day * 2, "winter");
        Assert.InRange(w.StockTotal("hay"), 40 - 4 * L.Horses.Hay * 2 - 2, 40 - 4 * L.Horses.Hay * 2 + 2);
        Assert.Equal(5, w.StockTotal("grain"));
        w.GetState(barn)!.Storage!.TakeUnreserved("hay", 100);
        Hold(f, Day, "winter");
        Assert.InRange(w.StockTotal("grain"), 0, 4);
        Assert.Equal(4, w.StockTotal("horses"));
        w.TakeFromStorages("grain", 100, EconomyFixture.StorePos);
        Hold(f, Day * (L.Horses.StarveDays + 0.5), "winter");
        Assert.Equal(3, w.StockTotal("horses"));
        Assert.Contains(w.EventLog, e => e.EventId == "horse_lost");
    }

    [Fact]
    public void InSummerHorsesEatNothingOfTheStores()
    {
        var (f, _, _) = Farm("summer", cows: 0, settlers: 0, hay: 40);
        f.World.AddToStorages("horses", 4, EconomyFixture.StorePos);
        f.Run(Day);
        Assert.Equal(40, f.World.StockTotal("hay"));
    }

    [Fact]
    public void TheOutlookReckonsTheWholeWinterAndTheLateAutumnWarns()
    {
        var (f, pen, _) = Farm("spring", cows: 3, hay: 5);
        f.World.Creative.Season = null;
        var o = HayRules.Of(f.World);
        Assert.Equal(36, o.DaysToWinter);
        Assert.Equal(5, o.Have);
        Assert.InRange(o.Need, 12 * 3 * 0.2 * 20 * 1.2, 12 * 3 * 0.2 * 20 * 1.4);
        Assert.Equal(o.Need - 5, o.Missing);
        f.World.GetState(pen)!.Level = 2;
        Assert.True(HayRules.Of(f.World).Need < o.Need);
        foreach (var a in Herd(f).ToList()) f.World.Livestock.Animals.Remove(a.Id);
        Assert.Equal(0, HayRules.Of(f.World).Need);
    }

    [Fact]
    public void AChildMindsTheHerdWhileTheHerderIsAway()
    {
        var (f, pen, _) = Farm("spring", cows: 2, settlers: 3);
        var w = f.World;
        var life = D.Population.Life.DaysPerYear;
        var child = w.Settlers.Last();
        child.Born = w.Day - 10 * life;
        child.Mother = w.Settlers.First().Id.Value; // an orphan would stay at home and grieve
        Assert.True(FamilyRules.IsChild(w, child));
        f.RunUntil(() => child.CurrentStep is { Kind: StepKind.MindHerd } && child.StepStarted, Day * 3);
        Assert.Equal(SettlerActivity.Herding, child.Activity);
        // The herder is gone: the herd stays out as long as the child is there.
        w.GetState(pen)!.Paused = true;
        w.Livestock.Pastures[pen.Value] = w.Livestock.Pastures[pen.Value] with { Until = f.Sim.GameSeconds + 1 };
        f.Run(8);
        Assert.NotNull(HerdRules.Out(w, pen, f.Sim.GameSeconds));
        f.RunUntil(() => child.CurrentStep is not { Kind: StepKind.MindHerd }, 100);
        f.Run(12);
        Assert.Null(HerdRules.Out(w, pen, f.Sim.GameSeconds));
    }

    [Fact]
    public void TheHousesNurseIsMourned()
    {
        var (f, pen, _) = Farm("spring", cows: 0, settlers: 2);
        var plain = Add(f, pen, 300, "Лиска");
        f.Run(5);
        f.World.Livestock.Day--; // a new morning
        f.Run(1);
        Assert.Empty(Herd(f));
        Assert.All(f.World.Settlers, s => Assert.Equal(0, s.Grief));
        Add(f, pen, 60);
        f.Run(5);
        Assert.NotEmpty(f.World.GetState(pen)!.Workers);
        var nurse = Add(f, pen, 300, "Калина");
        nurse.Young = 2;
        f.World.Livestock.Day--;
        f.Run(1);
        var herder = f.World.GetSettler(f.World.GetState(pen)!.Workers[0])!;
        Assert.InRange(herder.Grief, 0.9, 1);
        Assert.Contains(f.World.EventLog, e => e.Text.Contains("годувальниці") && e.Text.Contains("Калина"));
    }

    [Fact]
    public void ASaveKeepsTheTroughAndWhatIsNibbled()
    {
        var (f, pen, _) = Farm("winter", cows: 2, hay: 100);
        f.World.AddToStorages("horses", 2, EconomyFixture.StorePos);
        Hold(f, Day * 0.7, "winter");
        var data = SaveFile.ReadModel(SaveFile.Write(f.Sim)).World;
        Assert.Equal(f.World.Livestock.HorsesAte, data.Livestock.HorsesAte);
        Assert.Equal(f.World.Livestock.Nibbled, data.Livestock.Nibbled);
        Assert.NotNull(data.Buildings.Single(b => b.Id == pen.Value).Input);
    }

    [Theory]
    [InlineData("perGrass")]
    [InlineData("stores")]
    [InlineData("trough")]
    [InlineData("bulky")]
    public void BrokenHayDataIsRefused(string what)
    {
        var s = D.Set;
        BuildingDef With(string id, Func<BuildingDef, BuildingDef> f) => f(D.Building(id));
        List<BuildingDef> Replace(BuildingDef b) => [.. s.Buildings.Select(x => x.Id == b.Id ? b : x)];
        var broken = what switch
        {
            "perGrass" => s with { Livestock = L with { Hay = L.Hay with { PerGrass = 0 } } },
            "stores" => s with { Buildings = Replace(With("haybarn", b => b with { Stores = ["straw"] })) },
            "trough" => s with { Buildings = Replace(With("pen", b => b with { Herding = b.Herding! with { Trough = 0 } })) },
            _ => s with { Buildings = Replace(With("haybarn", b => b with { Stores = [] })) },
        };
        Assert.Throws<DefValidationException>(() => new DefDatabase(broken));
    }
}
