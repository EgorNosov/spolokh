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

/// <summary>The court of the community (stage С8, Л2).</summary>
public class CourtTests
{
    private static DefDatabase Defs(Func<CourtDef, CourtDef>? change = null) => new(TestData.Lossless.Set with
    {
        Law = TestData.Defs.Law with { FromDay = 1, Theft = TestData.Defs.Law.Theft with { Chance = 0, Noticed = 0, PlentyDays = 1000 }, Court = (change ?? (x => x))(TestData.Defs.Law.Court) },
    });

    /// <summary>A couple with a child in one house, three neighbours in the other; plenty of everything.</summary>
    private static (EconomyFixture F, Settler Father, Settler Mother, Settler Child, Settler Other) Village(DefDatabase? defs = null, bool stockade = false)
    {
        var f = new EconomyFixture(0, forest: false, defs: defs ?? Defs());
        var w = f.World;
        w.AddToStorages("bread", 150, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 100, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(52, 72), 0, complete: true);
        var (house, second) = (w.AddBuilding("house", new Vec2(40, 92), 0, complete: true), w.AddBuilding("house", new Vec2(26, 82), 0, complete: true));
        if (stockade) w.AddBuilding("stockade", new Vec2(62, 84), 0, complete: true);
        Settler Add(int age, Sex sex, Building home)
        {
            var s = w.AddSettler("human", new Vec2(40, 70), sex, [age, age]);
            s.Home = home.Id;
            w.GetState(home.Id)!.Residents.Add(s.Id);
            return s;
        }
        var (father, mother, child) = (Add(32, Sex.Male, house), Add(30, Sex.Female, house), Add(6, Sex.Male, house));
        var other = Add(40, Sex.Female, second);
        Add(35, Sex.Male, second);
        Add(28, Sex.Male, second);
        (child.Mother, child.Father, father.Spouse, mother.Spouse) = (mother.Id.Value, father.Id.Value, mother.Id.Value, father.Id.Value);
        return (f, father, mother, child, other);
    }

    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(f.World.DayPosition(f.Sim.GameSeconds) - hour) < 0.002, Day(f) * 1.1);
    private static bool Logged(EconomyFixture f, string text) => f.World.EventLog.Any(e => e.Text.Contains(text));

    /// <summary>A theft of this morning that everybody has heard of.</summary>
    private static TheftCase Theft(EconomyFixture f, Settler thief, Settler? witness, bool forChildren = false)
    {
        var w = f.World;
        var x = new TheftCase
        {
            Id = w.Law.NextCase++, Day = w.Day, Thief = thief.Id.Value, ThiefName = thief.Name, Resource = "bread", Amount = 4, Want = 2, ForChildren = forChildren,
            House = thief.Home!.Value.Value, Witness = witness?.Id.Value, WitnessName = witness?.Name, Hidden = true, Told = true,
        };
        w.Law.Cases.Add(x);
        w.Law.Hoards[x.House] = new(StringComparer.Ordinal) { ["bread"] = 4 };
        return x;
    }

    private static void Judge(EconomyFixture f, Verdict v)
    {
        f.RunUntil(() => f.World.Law.Court is not null, Day(f));
        f.Sim.Enqueue(new JudgeCommand(v));
        f.RunUntil(() => f.World.Law.Court is null, Day(f) * 1.5);
    }

    [Fact]
    public void TheCommunityGathersAroundTheAccusedAndWaitsForTheWord()
    {
        var (f, father, _, _, other) = Village();
        var w = f.World;
        RunTo(f, 0.5);
        Theft(f, father, other);
        f.RunUntil(() => w.Law.Court is { Sits: true }, Day(f) * 0.4);
        Assert.Equal(father.Id.Value, w.Law.Court!.Accused);
        f.RunUntil(() => CourtRules.Stands(father) && w.Settlers.Count(CourtRules.Stands) >= 4, Day(f) * 0.12);
        Assert.Equal(SettlerActivity.StandingTrial, father.Activity);
        Assert.Contains(w.Settlers, s => s.Activity == SettlerActivity.AtCourt && s.Position.DistanceTo(w.Law.Court.Place) < 7);
        Assert.Contains("Свідок: " + other.Name, CourtText.Of(w, w.Law.Court));
        Assert.Contains(Advisor.All(w), a => a.Id == "court");
        f.Sim.Enqueue(new JudgeCommand(Verdict.Work));
        f.RunUntil(() => w.Law.Court is null, 5);
        Assert.True(CourtRules.WorksOff(w, father));
        Assert.Empty(w.Law.Hoards); // and the food is back
        Assert.True(Logged(f, "відпрацювати"));
    }

    [Fact]
    public void WithoutAWordItIsForgivenAfterSomeEvenings()
    {
        var (f, father, _, _, other) = Village();
        RunTo(f, 0.5);
        var x = Theft(f, father, other);
        f.RunUntil(() => x.Verdict is not null, Day(f) * 4);
        Assert.Equal(Verdict.Forgive, x.Verdict);
        Assert.Null(f.World.Law.Court);
        Assert.True(Logged(f, "не дочекалася"));
        f.Run(Day(f));
        Assert.Null(f.World.Law.Court); // it is over
    }

    [Fact]
    public void WhoeverWorksItOffHasNoEvenings()
    {
        var (f, father, _, _, other) = Village();
        var w = f.World;
        RunTo(f, 0.5);
        Theft(f, father, other);
        Judge(f, Verdict.Work);
        for (var i = 0; i < 2; i++)
        {
            f.Run(Day(f) * 0.5);
            RunTo(f, 0.84);
            Assert.DoesNotContain(father.Activity, new[] { SettlerActivity.HavingSupper, SettlerActivity.ByTheFire, SettlerActivity.AtTheTavern });
        }
        Assert.Contains("Відпрацьовує", CourtText.Person(w, father, w.Day));
        f.RunUntil(() => !CourtRules.WorksOff(w, father), Day(f) * 4);
        Assert.True(Logged(f, "відпрацьовано"));
    }

    [Fact]
    public void ThePrisonerSitsIsFedAndComesOut()
    {
        var (f, father, _, _, other) = Village(stockade: true);
        var w = f.World;
        var prison = w.Buildings.First(b => b.DefId == "stockade").Id;
        RunTo(f, 0.5);
        Theft(f, father, other);
        var room = CaptiveRules.Room(w, prison);
        Judge(f, Verdict.Jail);
        Assert.Equal(room - 1, CaptiveRules.Room(w, prison));
        Assert.False(FamilyRules.CanWork(w, father));
        RunTo(f, 0.5);
        f.RunUntil(() => CourtRules.SitsIn(w, father) == prison, Day(f) * 0.3);
        Assert.Contains(father.Name, CourtText.Ward(w, prison));
        father.Needs[w.Defs.NeedIndex("food")] = 0.3;
        f.RunUntil(() => father.Needs[w.Defs.NeedIndex("food")] > 0.5, Day(f));
        Assert.True(w.Settlers.Sum(s => s.SickServed) > 0);
        f.RunUntil(() => CourtRules.JailOf(w, father) is null, Day(f) * 4);
        Assert.Contains(father.Id, w.Settlers.Select(s => s.Id));
        Assert.True(FamilyRules.CanWork(w, father));
        Assert.True(Logged(f, "відбула свій термін"));
    }

    [Fact]
    public void NoStockadeNoPrisonAndMothersAreNotLockedUp()
    {
        var (f, _, mother, _, other) = Village();
        var w = f.World;
        RunTo(f, 0.5);
        Theft(f, mother, other);
        f.RunUntil(() => w.Law.Court is not null, 10);
        f.Sim.Enqueue(new JudgeCommand(Verdict.Jail));
        f.Run(1);
        Assert.Null(w.Law.Court!.Said);
        w.AddBuilding("stockade", new Vec2(62, 84), 0, complete: true);
        Assert.True(CourtRules.May(w, w.Law.Court, Verdict.Jail));
        mother.DueAt = w.Day + 5;
        Assert.False(CourtRules.May(w, w.Law.Court, Verdict.Jail));
        Assert.Contains("вагітну", CourtText.About(w, w.Law.Court, Verdict.Jail));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(0, 1)]
    public void TheExileLeavesForEverAndTheFamilyMayFollow(double follows, int gone)
    {
        var (f, father, mother, child, other) = Village(Defs(x => x with { SpouseFollows = follows }));
        var w = f.World;
        RunTo(f, 0.5);
        Theft(f, father, other);
        var told = new List<int>();
        using var heard = f.Sim.Events.Subscribe<Settlement.Simulation.Diplomacy.SettlerDeparted>(e => told.Add(e.Id.Value));
        Judge(f, Verdict.Exile);
        Assert.Equal(SettlerActivity.Banished, f.RunUntil(() => father.Activity == SettlerActivity.Banished, 20) >= 0 ? father.Activity : default);
        f.RunUntil(() => w.Law.Leaving.Count == 0, Day(f) * 1.1);
        Assert.Equal(6 - gone, w.SettlerCount);
        Assert.Equal(gone, w.Law.Exiles.Count);
        Assert.Equal(w.Law.Exiles.Select(x => x.Id).Order(), told.Order()); // the picture hears of everybody
        Assert.Null(w.GetSettler(father.Id));
        Assert.Equal(Ancestor.Exiled, w.Ancestors[father.Id.Value].Cause);
        if (follows > 0) return;
        Assert.True(mother.Grief > 0);
        Assert.Contains("вигнаний", KinText.Of(w, child));
        Assert.False(DealRules.Married(w, mother));
    }

    [Fact]
    public void WithoutAWitnessTheWrongOneMayBePunishedAndTheTruthComesOut()
    {
        var (f, father, _, _, other) = Village(Defs(x => x with { SuspectRight = 0, TruthAfter = [2, 2] }));
        var w = f.World;
        RunTo(f, 0.5);
        w.Law.Want[other.Id.Value] = 1;
        var x = Theft(f, father, null);
        f.RunUntil(() => w.Law.Court is not null, Day(f) * 3);
        Assert.True(w.Law.Court!.Doubt);
        Assert.Equal(other.Id.Value, w.Law.Court.Accused);
        Assert.Contains("Доказів мало", CourtText.Of(w, w.Law.Court));
        Assert.False(CourtRules.May(w, w.Law.Court, Verdict.Forgive));
        Judge(f, Verdict.Work);
        Assert.True(CourtRules.WorksOff(w, other));
        Assert.NotEmpty(w.Law.Hoards); // the food was not found
        f.RunUntil(() => x.Wronged is not null, Day(f) * 3);
        Assert.False(CourtRules.WorksOff(w, other));
        Assert.Contains("безвинно", CourtText.Person(w, other, w.Day));
        f.RunUntil(() => w.Law.Court is not null, Day(f));
        Assert.Equal((father.Id.Value, false), (w.Law.Court!.Accused, w.Law.Court.Doubt));
    }

    [Fact]
    public void TheSuspectedOneIsLetGoAndJudgedOnlyWhenSeen()
    {
        var (f, father, _, _, other) = Village(Defs(x => x with { SuspectRight = 1 }));
        var w = f.World;
        RunTo(f, 0.5);
        var x = Theft(f, father, null);
        f.RunUntil(() => w.Law.Court is not null, Day(f) * 3);
        Judge(f, Verdict.LetGo);
        f.Run(Day(f) * 2);
        Assert.Null(w.Law.Court);
        (x.Witness, x.WitnessName) = (other.Id.Value, other.Name);
        f.RunUntil(() => w.Law.Court is { Doubt: false }, Day(f));
    }

    [Fact]
    public void TheVillagePleadsForTheChildrenAndTheEldersAdvise()
    {
        var (f, father, _, _, other) = Village(stockade: true);
        var w = f.World;
        RunTo(f, 0.5);
        var x = Theft(f, father, other, forChildren: true);
        var t = new Trial { Case = x.Id, Accused = father.Id.Value, Name = father.Name };
        Assert.True(CourtRules.Pleads(w, t));
        Assert.Contains("пробачте", CourtText.Of(w, t));
        Assert.Null(CourtRules.Advice(w, t));
        w.HasCouncil = true;
        Assert.Equal(Verdict.Forgive, CourtRules.Advice(w, t));
        Theft(f, father, other).Verdict = Verdict.Forgive;
        Assert.False(CourtRules.Pleads(w, t));
        Assert.Equal(Verdict.Jail, CourtRules.Advice(w, t));
        Theft(f, father, other).Verdict = Verdict.Jail;
        Assert.Equal(Verdict.Exile, CourtRules.Advice(w, t));
        Assert.Contains("радить: вигнати", CourtText.Of(w, t));
    }

    [Fact]
    public void TheCourtGoesOnAfterLoading()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(Defs(x => x with { SpouseFollows = 1 }), 5);
        var w = sim.World;
        void Until(Func<bool> done, int ticks) { for (var i = 0; i < ticks && !done(); i++) sim.StepOnce(); Assert.True(done()); }
        w.AddBuilding("house", PersistenceTests.FreeSpot(sim, "house", w.Map.StartPosition), 0, complete: true);
        Until(() => w.Settlers.Count(s => s.Home is not null && FamilyRules.CanWork(w, s)) >= 2, 3000);
        var (a, b) = (w.Settlers.First(s => s.Home is not null && FamilyRules.CanWork(w, s)), w.Settlers.Last(FamilyRulesCanWork));
        bool FamilyRulesCanWork(Settler s) => s.Home is not null && FamilyRules.CanWork(w, s);
        w.Law.Cases.Add(new TheftCase { Id = 1, Day = w.Day, Thief = a.Id.Value, ThiefName = a.Name, Resource = "bread", Amount = 2, House = a.Home!.Value.Value, Witness = b.Id.Value, WitnessName = b.Name, Told = true });
        w.Law.Penance[b.Id.Value] = 3;
        Until(() => w.Law.Court is { Sits: true }, 4000);
        sim.Enqueue(new JudgeCommand(Verdict.Exile));
        sim.StepOnce();
        var loaded = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        for (var i = 0; i < 1500; i++) { sim.StepOnce(); loaded.StepOnce(); }
        Assert.NotEmpty(w.Law.Exiles);
        Assert.Equal(w.Law.Exiles, loaded.World.Law.Exiles);
        Assert.Equal(SaveFile.Write(sim), SaveFile.Write(loaded));
        var old = SnowAndIceTests.Downgrade(SaveFile.Write(sim), 60, x => x["Law"]!.AsObject().Remove("Exiles"));
        Assert.Empty(SaveFile.Load(w.Defs, old).World.Law.Exiles);
    }
}
