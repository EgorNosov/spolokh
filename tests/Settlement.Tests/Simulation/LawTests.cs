using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Law;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Theft out of hunger and the larder for the poor (stage С8, Л1).</summary>
public class LawTests
{
    /// <summary>The desperate always go, from the first day on.</summary>
    private static DefDatabase Defs(Func<LawSettings, LawSettings>? change = null) => new(TestData.Lossless.Set with
    {
        Law = (change ?? (x => x))(TestData.Defs.Law with { FromDay = 1, Theft = TestData.Defs.Law.Theft with { Chance = 1, MostChance = 1, Noticed = 1 } }),
    });

    private static readonly Vec2 Far = new(40, 92), Near = new(26, 82);

    /// <summary>Little bread; a mother with a child in one house, others in the second.</summary>
    private static (EconomyFixture F, Settler Mother, Settler Child, Settler Other) Village(DefDatabase? defs = null, int bread = 8, bool belfry = false)
    {
        var f = new EconomyFixture(0, forest: false, defs: defs ?? Defs());
        var w = f.World;
        w.AddToStorages("bread", bread, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 60, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        var (house, second) = (w.AddBuilding("house", Far, 0, complete: true), w.AddBuilding("house", Near, 0, complete: true));
        if (belfry) w.AddBuilding("belfry", new Vec2(60, 76), 0, complete: true);
        Settler Add(int age, Sex sex) => w.AddSettler("human", new Vec2(40, 70), sex, [age, age]);
        var (mother, child, other, man) = (Add(30, Sex.Female), Add(6, Sex.Male), Add(40, Sex.Female), Add(35, Sex.Male));
        child.Mother = mother.Id.Value;
        foreach (var (s, home) in new[] { (mother, house), (child, house), (other, second), (man, second) })
        {
            s.Home = home.Id;
            w.GetState(home.Id)!.Residents.Add(s.Id);
        }
        return (f, mother, child, other);
    }

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);
    private static bool Logged(EconomyFixture f, string text) => f.World.EventLog.Any(e => e.Text.Contains(text));
    private static void Feed(EconomyFixture f) { foreach (var s in f.World.Settlers) Array.Fill(s.Needs, 1); }

    /// <summary>Late in the evening everybody is fed, and the child remembers the hunger.</summary>
    private static void Evening(EconomyFixture f, Settler child, double want = 2)
    {
        RunTo(f, 0.95);
        Feed(f);
        f.World.Law.Want.Clear();
        f.World.Law.Want[child.Id.Value] = want;
    }

    [Fact]
    public void HungerIsRememberedAndPasses()
    {
        var (f, mother, _, _) = Village(bread: 0);
        var w = f.World;
        var food = w.Defs.NeedIndex("food");
        foreach (var s in w.Settlers) s.Needs[food] = 0;
        f.Run(Day(f) * 0.5);
        Assert.InRange(LawRules.WantOf(w, mother), 0.45, 0.55);
        Assert.True(LawRules.Drive(w, mother) > LawRules.WantOf(w, mother) * 1.9); // and the child's
        Assert.Contains("Натерпілася голоду", LawText.Of(w, mother));
        foreach (var s in w.Settlers) s.Needs[food] = 1;
        f.Run(Day(f) * 0.5);
        Assert.InRange(LawRules.WantOf(w, mother), 0.35, 0.45);
    }

    [Fact]
    public void AMotherStealsForHerHungryChild()
    {
        var (f, mother, child, _) = Village();
        var w = f.World;
        Evening(f, child);
        var before = w.StockTotal("bread");
        f.RunUntil(() => w.Law.Thief == mother.Id.Value && mother.HasCargo, Day(f) * 0.3);
        Assert.Equal(SettlerActivity.Sneaking, mother.Activity);
        f.RunUntil(() => w.Law.Hoards.Count > 0, Day(f) * 0.2);
        var theft = Assert.Single(w.Law.Cases);
        Assert.Equal((mother.Id.Value, true, true, null, before - theft.Amount), (theft.Thief, theft.ForChildren, theft.Hidden, theft.Witness, w.StockTotal("bread")));
        Assert.False(mother.HasCargo);
        Assert.Empty(mother.Reservations);
        Assert.Null(w.Law.Thief);
        Assert.Equal("", LawText.House(w, mother.Home!.Value)); // nobody knows, so the player does not either
        RunTo(f, 0.4);
        Assert.True(Logged(f, "зникла їжа"));
        Assert.DoesNotContain("Крадіжка", LawText.Of(w, mother));
    }

    [Fact]
    public void NobodyStealsWithoutNeed()
    {
        void None(EconomyFixture f) { RunTo(f, 0.4); Assert.Empty(f.World.Law.Cases); Assert.Null(f.World.Law.Thief); }
        var (fed, _, _, _) = Village();
        RunTo(fed, 0.95);
        Feed(fed);
        None(fed);
        var (rich, _, hungry, _) = Village(bread: 200);
        Evening(rich, hungry);
        None(rich);
        var (early, _, child, _) = Village(Defs(x => x with { FromDay = 7 }));
        Evening(early, child);
        None(early);
        var (learning, _, little, _) = Village();
        learning.World.TutorialStep = 0;
        Evening(learning, little);
        None(learning);
    }

    [Fact]
    public void WhoeverIsAwakeSeesTheThiefAndTellsInTheMorning()
    {
        var (f, mother, child, other) = Village();
        var w = f.World;
        Evening(f, child);
        f.RunUntil(() => mother.HasCargo, Day(f) * 0.3);
        w.AbortPlan(other);
        other.Position = other.PreviousPosition = mother.Position + new Vec2(2, 0);
        other.Plan.Add(new TaskStep(StepKind.Wait) { Duration = 60, Activity = SettlerActivity.Idle });
        f.Run(2);
        Assert.Equal(other.Id.Value, w.Law.Cases[0].Witness);
        Assert.Empty(LawRules.KnownOf(w, mother)); // told in the morning
        RunTo(f, 0.4);
        Assert.True(Logged(f, "Злодія впізнали"));
        Assert.Contains("для голодних дітей", LawText.Of(w, mother));
        Assert.Contains("Схована", LawText.House(w, mother.Home!.Value));
    }

    [Fact]
    public void TheWatchStopsTheThiefAndTheFoodGoesBack()
    {
        var (f, mother, child, _) = Village(belfry: true);
        var w = f.World;
        var bell = w.Buildings.First(b => b.DefId == "belfry").Id;
        w.GetState(bell)!.WorkerLimit = 1;
        f.Run(5);
        foreach (var s in w.Settlers.Where(s => s != mother)) { s.Workplace = null; }
        foreach (var b in w.Buildings) w.GetState(b.Id)!.Workers.Clear();
        mother.Workplace = null;
        var guard = w.Settlers.Last();
        guard.Workplace = bell;
        w.GetState(bell)!.Workers.Add(guard.Id);
        Evening(f, child);
        f.RunUntil(() => mother.HasCargo, Day(f) * 0.3);
        var all = w.StockTotal("bread") + mother.CargoAmount;
        f.RunUntil(() =>
        {
            if (w.Law.Cases is [{ Witness: null }] && WatchRules.IsOnWatch(w, guard)) guard.Position = guard.PreviousPosition = mother.Position + new Vec2(1, 0);
            return w.Law.Cases is [{ Stopped: true }];
        }, Day(f) * 0.1);
        f.RunUntil(() => !mother.HasCargo, Day(f) * 0.1);
        Assert.Equal(all, w.StockTotal("bread"));
        Assert.Empty(w.Law.Hoards);
        RunTo(f, 0.4);
        Assert.True(Logged(f, "не доніс краденого"));
    }

    [Fact]
    public void NeighboursNoticeWhoEatsInAHungryVillage()
    {
        var (f, mother, child, other) = Village();
        var w = f.World;
        Evening(f, child);
        f.RunUntil(() => w.Law.Hoards.Count > 0, Day(f) * 0.4);
        RunTo(f, 0.4);
        Assert.Null(w.Law.Cases[0].Witness);
        w.Law.Want.Clear();
        w.TakeFromStorages("bread", 1000, EconomyFixture.StorePos);
        foreach (var s in w.Settlers) s.Needs[w.Defs.NeedIndex("food")] = 1;
        RunTo(f, 0.99);
        RunTo(f, 0.4);
        Assert.NotNull(w.Law.Cases[0].Witness);
        Assert.True(Logged(f, "в інших порожньо"));
        Assert.NotEmpty(LawRules.KnownOf(w, mother));
    }

    [Fact]
    public void TheHiddenFoodFeedsOnlyThoseAtHome()
    {
        var (f, mother, _, other) = Village(bread: 0);
        var w = f.World;
        RunTo(f, 0.5);
        LawRules.Hide(w, mother.Home!.Value, "bread", 3);
        foreach (var s in w.Settlers) s.Needs[w.Defs.NeedIndex("food")] = 0.1;
        f.RunUntil(() => w.Law.Hoards.Count == 0, Day(f));
        Assert.True(mother.Needs[w.Defs.NeedIndex("food")] > 0.2);
        Assert.True(other.Needs[w.Defs.NeedIndex("food")] < 0.1);
    }

    [Fact]
    public void TheLarderIsForThoseWhoCannotWait()
    {
        var (f, mother, child, _) = Village(bread: 10);
        var w = f.World;
        f.Sim.Enqueue(new SetLarderCommand(1000));
        f.Sim.StepOnce();
        Assert.Equal(w.Defs.Law.Larder.Most, w.Law.Larder);
        var food = w.Defs.NeedIndex("food");
        RunTo(f, 0.45);
        foreach (var s in w.Settlers) { w.AbortPlan(s); Array.Fill(s.Needs, 1); s.Needs[food] = 0.3; }
        Assert.True(LawRules.LeavesToThePoor(w, mother));
        Assert.False(LawRules.LeavesToThePoor(w, child));
        f.Run(Day(f) * 0.1);
        Assert.True(child.Needs[food] > 0.5);
        Assert.True(mother.Needs[food] < 0.3);
        mother.Needs[food] = 0.04;
        w.AbortPlan(mother);
        f.Run(Day(f) * 0.1);
        Assert.True(mother.Needs[food] > 0.2);
        Assert.Contains("Комора", LawText.LarderHint(w));
    }

    [Fact]
    public void TheAdviserWarnsBeforeTheyStealAndPointsToTheLarder()
    {
        var (f, _, child, _) = Village();
        var w = f.World;
        RunTo(f, 0.99);
        RunTo(f, 0.5);
        w.Law.Cases.Clear();
        w.Law.Want.Clear();
        Assert.DoesNotContain(Advisor.All(w), a => a.Id is "want" or "theft");
        w.Law.Want[child.Id.Value] = 0.8;
        Assert.Contains(Advisor.All(w), a => a.Id == "want");
        w.Law.Cases.Add(new TheftCase { Id = 1, Day = w.Day, Resource = "bread", Amount = 2, Told = true });
        Assert.Contains(Advisor.All(w), a => a.Id == "theft");
        w.Law.Larder = 20;
        Assert.DoesNotContain(Advisor.All(w), a => a.Id is "want" or "theft");
    }

    [Fact]
    public void ATheftGoesOnAfterLoading()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(Defs(x => x with { Theft = x.Theft with { ScarceDays = 1000, PlentyDays = 1000 } }), 5);
        var w = sim.World;
        void Until(Func<bool> done, int ticks) { for (var i = 0; i < ticks && !done(); i++) sim.StepOnce(); Assert.True(done()); }
        w.AddBuilding("house", PersistenceTests.FreeSpot(sim, "house", w.Map.StartPosition), 0, complete: true);
        Until(() => w.Settlers.Any(s => s.Home is not null), 3000);
        Until(() => w.DayPosition(sim.GameSeconds) > 0.95, 4000);
        foreach (var s in w.Settlers) { Array.Fill(s.Needs, 1); w.Law.Want[s.Id.Value] = 2; }
        Until(() => w.Law.Open is not null, 1500);
        w.Law.Larder = 30;
        var loaded = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); loaded.StepOnce(); }
        Assert.NotEmpty(w.Law.Cases);
        Assert.Equal(w.Law.Cases, loaded.World.Law.Cases);
        Assert.Equal(30, loaded.World.Law.Larder);
        Assert.Equal(SaveFile.Write(sim), SaveFile.Write(loaded));
        var old = SnowAndIceTests.Downgrade(SaveFile.Write(sim), 59, x => x.Remove("Law"));
        Assert.Empty(SaveFile.Load(w.Defs, old).World.Law.Cases);
    }
}
