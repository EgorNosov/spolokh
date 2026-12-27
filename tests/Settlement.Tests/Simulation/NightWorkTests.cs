using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Night shifts: who works when, the light they burn and the fires they cause (realism stage С4).</summary>
public class NightWorkTests
{
    private static readonly Vec2 ShopPos = new(54, 62);

    /// <summary>People with all they need, and a tailor's with one place.</summary>
    private static (EconomyFixture F, BuildingId Shop) Village(bool shift, int people = 2, int firewood = 60, double fire = 0, string shop = "tailor")
    {
        var defs = TestData.With(s => s with
        {
            Threats = s.Threats with { Diseases = [], Events = [] },
            Population = s.Population with { NightWork = s.Population.NightWork with { FirePerDay = fire } },
        });
        var f = new EconomyFixture(0, wood: 0, forest: false, defs: defs);
        f.World.AddBuilding("storehouse", new Vec2(40, 48), 0, complete: true);
        f.World.AddToStorages("bread", 60, EconomyFixture.StorePos);
        f.World.AddToStorages("flax", 160, EconomyFixture.StorePos);
        if (firewood > 0) f.World.AddToStorages("firewood", firewood, EconomyFixture.StorePos);
        f.World.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        f.World.AddBuilding("house", new Vec2(40, 74), 0, complete: true);
        f.World.AddBuilding("house", new Vec2(26, 74), 0, complete: true);
        var id = f.World.AddBuilding(shop, ShopPos, 0, complete: true).Id;
        f.World.GetState(id)!.StockLimit = null;
        for (var i = 0; i < people; i++) f.World.AddSettler("human", new Vec2(40 + i, 67), null, [30, 30]);
        if (shift) f.Sim.Enqueue(new SetNightShiftCommand(id, true));
        return (f, id);
    }

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);

    [Fact]
    public void OneWorksByDayAndTheOtherByNight()
    {
        var (f, id) = Village(true);
        var state = f.World.GetState(id)!;
        RunTo(f, 0.4);
        Assert.Equal(2, state.Workers.Count); // a tailor's has one place
        var night = f.World.Settlers.Single(s => s.NightShift);
        var day = f.World.Settlers.Single(s => !s.NightShift);
        RunTo(f, 0.3); // the next day: both have found their hours
        Assert.True(SleepRules.IsAsleep(night), $"{night.Activity}");
        Assert.False(SleepRules.IsAsleep(day));
        Assert.Contains(night.Name, NightWorkText.Of(f.World, id));
        Assert.DoesNotContain(day.Name, NightWorkText.Of(f.World, id));
        Assert.Contains("Нічна зміна", NightWorkText.Of(f.World, night));
        Assert.Contains("2/2", NightWorkText.Workers(f.World, id));
        RunTo(f, 0.6);
        Assert.False(NightWorkRules.IsWorking(f.World, night));
        var worked = 0;
        f.RunUntil(() => { if (NightWorkRules.IsWorking(f.World, night)) { if (worked++ == 0) Assert.True(NightWorkRules.HasLight(f.World, id, f.Sim.Clock.CurrentTick)); } return Hour(f) is > 0.1 and < 0.12; }, Day(f));
        Assert.True(worked * 0.1 > Day(f) * 0.06, $"{worked}");
        Assert.True(SleepRules.IsAsleep(day), $"{day.Activity}");
        Assert.True(night.Rest > 0.35, $"{night.Rest}");
        Assert.DoesNotContain(night, SleepRules.Sleepless(f.World));
    }

    [Fact]
    public void ANightShiftMakesMoreAndBurnsWood()
    {
        (int Made, int Burnt) Run(bool shift)
        {
            var (f, _) = Village(shift, people: 2);
            f.World.AddToStorages("flax", 100, new Vec2(40, 48));
            f.Run(Day(f) * 4);
            return (f.Stock("clothes"), 60 - f.Stock("firewood"));
        }
        var (with, without) = (Run(true), Run(false));
        Assert.InRange(with.Made, without.Made * 1.25, without.Made * 1.9);
        Assert.True(with.Burnt >= without.Burnt + 6, $"{with} {without}");
    }

    [Fact]
    public void WithoutWoodToSpareNobodyWorksByNight()
    {
        var (f, id) = Village(true, firewood: 0);
        f.World.AddToStorages("firewood", 4, EconomyFixture.StorePos); // two a person are kept for the homes
        RunTo(f, 0.4);
        var night = f.World.Settlers.Single(s => s.NightShift);
        var worked = false;
        var said = false;
        f.RunUntil(() => { worked |= NightWorkRules.IsWorking(f.World, night); said |= f.World.GetState(id)!.Status == WorkStatus.NoLight; return Hour(f) is > 0.1 and < 0.12; }, Day(f));
        Assert.False(worked);
        Assert.True(said);
        Assert.Contains("зайвих дров немає", NightWorkText.Of(f.World, id));
    }

    [Fact]
    public void TheLightMaySetTheWorkshopOnFireAndItIsSeenAtOnce()
    {
        var (f, id) = Village(true, fire: 1);
        var state = f.World.GetState(id)!;
        f.RunUntil(() =>
        {
            if (f.Stock("flax") < 20) f.World.AddToStorages("flax", 40, EconomyFixture.StorePos); // it never runs out of work
            return state.Burning;
        }, Day(f) * 20);
        Assert.False(state.FireUnseen);
        Assert.Contains(f.World.EventLog, e => e.EventId == "nightWorkFire" && e.Bad);
        Assert.False(NightWorkRules.HasLight(f.World, id, f.Sim.Clock.CurrentTick));
        var s = f.World.Settlers.First();
        s.Rest = 1;
        var fresh = NightWorkRules.FireChance(f.World, s, 1);
        s.Rest = 0;
        Assert.Equal(4 * fresh, NightWorkRules.FireChance(f.World, s, 1), 6);
    }

    [Fact]
    public void TurnedOffItsPeopleGoBackToTheDay()
    {
        var (f, id) = Village(true);
        RunTo(f, 0.5);
        Assert.Contains(f.World.Settlers, s => s.NightShift);
        f.Sim.Enqueue(new SetNightShiftCommand(id, false));
        f.Run(2);
        Assert.Single(f.World.GetState(id)!.Workers);
        Assert.DoesNotContain(f.World.Settlers, s => s.NightShift);
        Assert.Equal("", NightWorkText.Of(f.World, id));
        f.Sim.Enqueue(new SetNightShiftCommand(f.Store, true)); // not a workshop
        f.Run(1);
        Assert.False(f.World.GetState(f.Store)!.NightShift);
    }

    [Fact]
    public void TheDaysPlacesFillFirst()
    {
        var (f, id) = Village(true, people: 1);
        f.Run(Day(f) * 0.5);
        Assert.Single(f.World.GetState(id)!.Workers);
        Assert.DoesNotContain(f.World.Settlers, s => s.NightShift);
    }

    [Fact]
    public void ANightShiftIsSavedAndGoesOnTheSame()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, 5);
        var shop = sim.World.AddBuilding("woodshed", sim.World.Buildings.First().Position + new Vec2(16, 0), 0, complete: true).Id;
        sim.Enqueue(new SetNightShiftCommand(shop, true));
        sim.Enqueue(new SetBuildingPriorityCommand(shop, BuildingState.MaxPriority));
        sim.World.GetState(shop)!.Input!.Add("wood", 10);
        sim.World.GetState(shop)!.StockLimit = null;
        for (var i = 0; i < 3300; i++) sim.StepOnce();
        Assert.Contains(sim.World.Settlers, s => s.NightShift);
        Assert.True(sim.World.GetState(shop)!.LightUntil > 0);
        var copy = SaveFile.Load(TestData.Defs, SaveFile.Write(sim));
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); copy.StepOnce(); }
        string State(Settlement.Simulation.Engine.GameSimulation s) => string.Join(";", s.World.Settlers.Select(p => (p.Id, p.NightShift, p.Position, p.Rest))) + s.World.GetState(shop)!.LightUntil;
        Assert.Equal(State(sim), State(copy));
    }

    /// <summary>The wiki and the building's panel tell one price for a night: it must hold for the longest one too.</summary>
    [Fact]
    public void OneArmfulOfWoodLastsTheLongestNight()
    {
        var (f, _) = Village(false);
        var calendar = f.World.Defs.Calendar;
        for (var day = 0; day < calendar.DaysPerYear; day++)
        {
            f.World.Day = day;
            Assert.Equal((day, NightWorkRules.Settings(f.World).Wood), (day, NightWorkRules.WoodPerNight(f.World, (day + 0.9) * calendar.SecondsPerDay)));
        }
    }

    [Fact]
    public void OnlyWorkshopsMayHaveOne()
    {
        var bad = Assert.Throws<DefValidationException>(() => TestData.With(s => s with { Buildings = [.. s.Buildings.Select(b => b.Id == "well" ? b with { NightShift = true } : b)] }));
        Assert.Contains(bad.Errors, e => e.Contains("nightShift"));
        Assert.Contains(TestData.Defs.Buildings, b => b.NightShift);
    }
}
