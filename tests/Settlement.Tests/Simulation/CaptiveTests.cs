using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Enemies who yield, the stockade, ransom, exchange, stolen cattle and banners taken (stage С7, К3).</summary>
public class CaptiveTests
{
    private const string Foe = "chornogor";
    private static readonly Vec2 Field = new(100, 40);

    /// <summary>Whoever may yield does, and nobody breaks out unless asked for.</summary>
    private static DefDatabase Defs(Func<CaptiveSettings, CaptiveSettings>? change = null) => TestData.With(s => s with
    {
        Military = s.Military with { Captives = (change ?? (c => c))(s.Military.Captives with { Yields = 1, ChiefYields = 1, Escape = 0, Asks = 0 }) },
        Threats = s.Threats with { Events = [] },
    });

    private static (EconomyFixture F, List<Settler> Soldiers, BuildingId Barracks) Village(int soldiers = 3, int others = 4, DefDatabase? defs = null)
    {
        var f = new EconomyFixture(settlers: soldiers + others, wood: 60, stone: 0, forest: false, defs: defs ?? Defs());
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        var barracks = w.AddBuilding("barracks", new Vec2(60, 84), 0, complete: true).Id;
        foreach (var s in w.Settlers.Take(soldiers).ToList()) w.Enlist(s, "infantry", w.SquadFor(barracks));
        return (f, w.Settlers.Where(s => s.IsSoldier).ToList(), barracks);
    }

    private static BuildingId Stockade(EconomyFixture f) => f.World.AddBuilding("stockade", new Vec2(80, 60), 0, complete: true).Id;
    private static double Day(GameWorld w) => w.Defs.Calendar.SecondsPerDay;

    /// <summary>An enemy running past the soldiers, already hurt.</summary>
    private static Enemy Runner(EconomyFixture f, List<Settler> soldiers, string kind = "bandit", string? faction = null, double hp = 0.4, int band = 1)
    {
        var raid = CombatTests.Spawn(f, kind, band, Field);
        raid.Faction = faction;
        var i = 0;
        foreach (var s in soldiers) s.Position = s.PreviousPosition = Field + new Vec2(3, i++);
        var e = f.World.GetEnemy(raid.Members[0])!;
        (e.Leaving, e.Hp) = (true, f.World.EnemyMaxHp(e) * hp);
        return e;
    }

    /// <summary>A man under lock, without the fight.</summary>
    private static Captive Hold(EconomyFixture f, BuildingId prison, string? faction = Foe, bool chief = false)
    {
        var w = f.World;
        var x = new Captive
        {
            Id = w.NextEnemyId++, Name = "Полонений" + w.Captives.Count, Kind = "warrior", Race = "human", Faction = faction, Chief = chief, State = CaptiveState.Held, Prison = prison,
            HeldSince = f.Sim.GameSeconds / Day(w), Since = f.Sim.GameSeconds / Day(w), Night = w.Day, Position = Field, PreviousPosition = Field, Exit = new Vec2(1, 40),
        };
        w.Captives.Add(x);
        return x;
    }

    private static List<T> Collect<T>(EconomyFixture f) where T : Settlement.Core.Events.IDomainEvent
    {
        var list = new List<T>();
        f.Sim.Events.Subscribe<T>(list.Add);
        return list;
    }

    // ----- Yielding -----

    [Fact]
    public void AHurtRunawayYieldsToSoldiersBesideHim()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var e = Runner(f, soldiers);
        (e.LootResource, e.LootAmount) = ("wood", 5);
        var wood = w.StockTotal("wood");
        f.Run(0.4);
        var x = Assert.Single(w.Captives);
        Assert.Equal((e.Id, CaptiveState.Yielded, true), (x.Id, x.State, x.Health < 0.5));
        Assert.Null(w.GetEnemy(e.Id));
        Assert.Equal(wood + 5, w.StockTotal("wood")); // the loot is home
        f.Run(2);
        Assert.Contains(w.EventLog, l => l.Text.Contains("здалося 1"));
    }

    [Fact]
    public void AHaleOneYieldsOnlyWhenSurrounded()
    {
        var (alone, one, _) = Village(1);
        Runner(alone, one, hp: 1);
        Assert.False(CaptiveRules.Yields(alone.World, alone.World.Enemies.Single()));
        var (many, all, _) = Village(3);
        Runner(many, all, hp: 1);
        Assert.True(CaptiveRules.Yields(many.World, many.World.Enemies.Single()));
    }

    [Fact]
    public void NobodyYieldsWhoFightsOrIsFarFromSoldiersOrIsABeast()
    {
        var (f, soldiers, _) = Village();
        var e = Runner(f, soldiers);
        e.Leaving = false;
        Assert.False(CaptiveRules.Yields(f.World, e));
        e.Leaving = true;
        Assert.True(CaptiveRules.Yields(f.World, e));
        foreach (var s in soldiers) s.Position = new Vec2(20, 80);
        Assert.False(CaptiveRules.Yields(f.World, e));
        var (g, other, _) = Village();
        Assert.False(CaptiveRules.Yields(g.World, Runner(g, other, "wolf")));
    }

    [Fact]
    public void AFactionIsWeakerByEachTakenManAndHasHimBackWhenHeIsLetGo()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var foe = w.Diplomacy.Get(Foe)!;
        var before = foe.Strength;
        Runner(f, soldiers, "warrior", Foe);
        f.Run(0.4);
        var x = Assert.Single(w.Captives);
        Assert.Equal(before - w.Defs.Diplomacy.StrengthPerKill, foe.Strength, 6);
        f.Sim.Enqueue(new CaptiveCommand(x.Id, CaptiveChoice.Free));
        f.RunUntil(() => w.Captives.Count == 0, Day(w));
        Assert.Empty(w.Captives);
        Assert.True(foe.Strength >= before - 0.5);
    }

    // ----- The stockade -----

    [Fact]
    public void ASoldierLeadsHimToTheStockadeAndAWarderIsFound()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var prison = Stockade(f);
        f.Run(1);
        Assert.Empty(w.GetState(prison)!.Workers); // nobody to guard
        Assert.Equal(WorkStatus.NoCaptives, w.GetState(prison)!.Status);
        Runner(f, soldiers);
        f.RunUntil(() => w.Captives.Any(x => x.State == CaptiveState.Led), Day(w));
        f.RunUntil(() => w.Captives.Any(x => x.State == CaptiveState.Held), Day(w));
        var x = Assert.Single(w.Captives);
        Assert.Equal((CaptiveState.Held, (BuildingId?)prison, (int?)null), (x.State, x.Prison, x.Taker));
        f.Run(Day(w) * 0.2);
        Assert.Single(w.GetState(prison)!.Workers);
    }

    [Fact]
    public void OneWhoGotAwayDoesNotKeepOthersFromBeingLedIn()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        Stockade(f);
        Runner(f, soldiers);
        var away = w.GetEnemy(CombatTests.Spawn(f, "bandit", 1, Field + new Vec2(-60, 0)).Members[0])!;
        away.Leaving = true;
        f.Run(0.4);
        var x = Assert.Single(w.Captives);
        f.RunUntil(() => { away.Position = away.PreviousPosition = Field + new Vec2(-60, 0); return x.State == CaptiveState.Held; }, Day(w) * 0.5, fail: false);
        Assert.NotNull(w.GetEnemy(away.Id));
        Assert.Equal(CaptiveState.Held, x.State);
    }

    [Fact]
    public void WhileTheFightGoesOnHeWaitsAndNobodyFetchesHim()
    {
        var (f, soldiers, _) = Village(others: 0);
        var w = f.World;
        Runner(f, soldiers);
        f.Run(0.4);
        var x = Assert.Single(w.Captives);
        var foe = w.GetEnemy(CombatTests.Spawn(f, "bandit", 1, Field + new Vec2(60, 0)).Members[0])!;
        for (var i = 0; i < 80; i++)
        {
            (foe.Position, foe.PreviousPosition, foe.Leaving, foe.Hp, foe.Spirit) = (Field + new Vec2(60, 0), Field + new Vec2(60, 0), false, 1000, 1);
            f.Run(Day(w) / 100);
        }
        Assert.Equal(CaptiveState.Yielded, x.State);
    }

    [Fact]
    public void WithoutAStockadeHeWaitsAWhileAndGoes()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var gone = Collect<CaptiveGone>(f);
        Runner(f, soldiers);
        f.Run(1);
        Assert.Single(w.Captives);
        f.RunUntil(() => w.Captives.Count == 0, Day(w) * 2);
        Assert.Equal(CaptiveEnd.Untaken, Assert.Single(gone).How);
        Assert.Empty(w.Diplomacy.Tales); // no credit for it
    }

    [Fact]
    public void TheStockadeTakesNoMoreThanItsCells()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var prison = Stockade(f);
        for (var i = 0; i < CaptiveRules.Cells(w, prison); i++) Hold(f, prison);
        Assert.Equal(0, CaptiveRules.Room(w, prison));
        Runner(f, soldiers);
        f.Run(Day(w) * 0.3);
        Assert.Equal(CaptiveState.Yielded, w.Captives[^1].State);
    }

    [Fact]
    public void ALeaderCalledAwayLeavesHimWaiting()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        Stockade(f);
        Runner(f, soldiers);
        f.RunUntil(() => w.Captives.Any(x => x.State == CaptiveState.Led), Day(w));
        var x = w.Captives.Single();
        w.AbortPlan(w.GetSettler(new SettlerId(x.Taker!.Value))!);
        Assert.Equal((CaptiveState.Yielded, (int?)null, (BuildingId?)null), (x.State, x.Taker, x.Prison));
        f.RunUntil(() => x.State == CaptiveState.Held, Day(w));
        Assert.Equal(CaptiveState.Held, x.State);
    }

    [Fact]
    public void HeIsFedAndHisWoundsHeal()
    {
        var (f, _, _) = Village();
        var w = f.World;
        var x = Hold(f, Stockade(f));
        (x.Health, x.Food) = (0.4, 0.5);
        var bread = w.StockTotal("bread");
        f.Run(Day(w) * 2);
        Assert.True(x.Food > CaptiveRules.Settings(w).Hungry, $"{x.Food}");
        Assert.True(x.Health > 0.6, $"{x.Health}");
        Assert.True(w.StockTotal("bread") < bread);
        Assert.False(x.Starved);
    }

    [Fact]
    public void WithNothingToEatHeStarvesAndTheNeighboursHearOfIt()
    {
        var (f, _, _) = Village();
        var w = f.World;
        var x = Hold(f, Stockade(f));
        (x.Health, x.Food) = (0.05, 0);
        w.TakeFromStorages("bread", 1000, EconomyFixture.StorePos);
        var gone = Collect<CaptiveGone>(f);
        f.RunUntil(() => gone.Count > 0, Day(w));
        Assert.Equal(CaptiveEnd.Starved, Assert.Single(gone).How);
        Assert.Empty(w.Captives);
        Assert.Equal(TaleKind.CaptiveStarved, Assert.Single(w.Diplomacy.Tales).Kind);
        Assert.Contains(w.Diplomacy.Get(Foe)!.Deeds, d => d.Kind == DeedKind.CaptiveStarved);
    }

    // ----- Escape -----

    [Fact]
    public void HeBreaksOutByNightAndIsAwayUnlessASoldierIsNear()
    {
        var (f, soldiers, _) = Village(defs: Defs(c => c with { Escape = 1, Warder = 1, Watchman = 1 }));
        var w = f.World;
        foreach (var s in soldiers) s.Position = s.PreviousPosition = new Vec2(20, 90);
        var x = Hold(f, Stockade(f));
        var (outs, gone) = (Collect<CaptiveBrokeOut>(f), Collect<CaptiveGone>(f));
        f.RunUntil(() => outs.Count > 0, Day(w) * 2);
        Assert.Equal(CaptiveState.Fleeing, x.State);
        soldiers[0].Position = x.Position; // one happens to be there, awake
        soldiers[0].Rest = 1;
        w.AbortPlan(soldiers[0]);
        w.Settlers.ToList().ForEach(s => s.Rest = 1);
        f.Run(0.1);
        Assert.Equal(CaptiveState.Yielded, x.State);
        Assert.Empty(gone);
    }

    [Fact]
    public void AWarderAWatchmanAndMercyMakeEscapesRarer()
    {
        var (f, _, _) = Village(defs: Defs(c => c with { Escape = 0.1 }));
        var w = f.World;
        var x = Hold(f, Stockade(f));
        var alone = CaptiveRules.EscapeChance(w, x);
        f.Run(Day(w) * 0.1);
        Assert.True(CaptiveRules.HasWarder(w, x.Prison!.Value));
        var watched = CaptiveRules.EscapeChance(w, x);
        x.Labour = true;
        var worked = CaptiveRules.EscapeChance(w, x);
        x.Food = 0;
        Assert.True(watched < alone && watched < worked && worked < CaptiveRules.EscapeChance(w, x));
    }

    // ----- What becomes of him -----

    [Fact]
    public void LettingHimGoIsPraisedAndHardLabourIsNot()
    {
        var (f, _, _) = Village();
        var w = f.World;
        var prison = Stockade(f);
        var (a, b) = (Hold(f, prison), Hold(f, prison));
        f.Sim.Enqueue(new CaptiveCommand(a.Id, CaptiveChoice.Free));
        f.Sim.Enqueue(new CaptiveCommand(b.Id, CaptiveChoice.Labour));
        f.Sim.Enqueue(new CaptiveCommand(b.Id, CaptiveChoice.Rest));
        f.Sim.Enqueue(new CaptiveCommand(b.Id, CaptiveChoice.Labour)); // told of once
        f.Run(0.1);
        Assert.Equal([TaleKind.CaptiveFreed, TaleKind.CaptiveWorked], w.Diplomacy.Tales.Select(t => t.Kind));
        Assert.True(w.Diplomacy.Tales[0].Value > 0 && w.Diplomacy.Tales[1].Value < 0);
        Assert.Equal((CaptiveState.Leaving, true), (a.State, b.Labour));
        var stone = w.StockTotal("stone");
        f.Run(Day(w) * 1.5);
        Assert.InRange(w.StockTotal("stone") - stone, 2, 7);
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(0, false)]
    public void HisPeoplePayARansomIfTheyCan(double wealth, bool pays)
    {
        var (f, _, _) = Village();
        var w = f.World;
        var foe = w.Diplomacy.Get(Foe)!;
        var x = Hold(f, Stockade(f), chief: true);
        var gone = Collect<CaptiveGone>(f);
        f.Sim.Enqueue(new CaptiveCommand(x.Id, CaptiveChoice.Ransom));
        f.Run(0.1);
        var coins = w.StockTotal("coins");
        Assert.True(x.AnswerDay > w.Day);
        Assert.False(CaptiveRules.MayRansom(w, x));
        foe.Wealth = wealth;
        f.RunUntil(() => x.AnswerDay is null, Day(w) * 20);
        if (!pays) foe.Wealth = 0;
        Assert.Equal(pays, gone.Any(g => g.How == CaptiveEnd.Ransomed));
        Assert.Equal(pays, w.StockTotal("coins") == coins + w.Defs.Military.Captives.ChiefRansom);
        Assert.Equal(!pays, x.Refused);
    }

    [Fact]
    public void WellTreatedHeAsksToStayAndBecomesASettler()
    {
        var (f, _, _) = Village(defs: Defs(c => c with { Asks = 1, AsksAfterDays = 0.2 }));
        var w = f.World;
        var x = Hold(f, Stockade(f));
        f.Sim.Enqueue(new CaptiveCommand(x.Id, CaptiveChoice.Accept)); // not before he asks
        f.Run(0.1);
        Assert.Single(w.Captives);
        f.RunUntil(() => x.Asks, Day(w));
        var people = w.SettlerCount;
        f.Sim.Enqueue(new CaptiveCommand(x.Id, CaptiveChoice.Accept));
        f.Run(0.1);
        Assert.Empty(w.Captives);
        Assert.Equal(people + 1, w.SettlerCount);
        Assert.Contains(w.Settlers, s => s.Name == x.Name && !s.IsSoldier);
    }

    [Fact]
    public void HardLabourAndHungerMakeNobodyAskToStay()
    {
        var (f, _, _) = Village(defs: Defs(c => c with { Asks = 1, AsksAfterDays = 0.1 }));
        var w = f.World;
        var prison = Stockade(f);
        var (a, b, chief) = (Hold(f, prison), Hold(f, prison), Hold(f, prison, chief: true));
        (a.Laboured, b.Starved) = (true, true);
        f.Run(Day(w) * 0.4);
        Assert.False(a.Asks || b.Asks || chief.Asks);
    }

    [Fact]
    public void AFallenStockadeSetsThemFree()
    {
        var (f, _, _) = Village();
        var w = f.World;
        var prison = Stockade(f);
        var x = Hold(f, prison);
        w.RemoveBuilding(prison);
        f.Run(0.1);
        Assert.Equal(CaptiveState.Fleeing, x.State);
    }

    // ----- Our own in their hands, and cattle -----

    private static Embassy Ours(EconomyFixture f, int count)
    {
        var w = f.World;
        var people = w.Settlers.Where(s => !s.IsSoldier).Take(count).ToList();
        var e = new Embassy { Id = w.Diplomacy.NextEmbassyId++, Faction = Foe, Purpose = EmbassyPurpose.Captivity, Phase = EmbassyPhase.Held, RoadDays = 1, People = people.Select(s => s.Id.Value).ToList() };
        foreach (var s in people) { s.Embassy = e.Id; w.SendAway(s); }
        w.Diplomacy.Embassies.Add(e);
        return e;
    }

    [Fact]
    public void AChiefIsWorthSeveralOfOurs()
    {
        var (f, _, _) = Village();
        var w = f.World;
        var prison = Stockade(f);
        Ours(f, 3);
        var common = Hold(f, prison);
        Assert.Null(CaptiveRules.Price(w, Foe));
        f.Sim.Enqueue(new ExchangeCaptivesCommand(Foe));
        f.Run(0.1);
        Assert.Equal(CaptiveState.Held, common.State);
        var chief = Hold(f, prison, chief: true);
        Assert.Equal([common, chief], CaptiveRules.Price(w, Foe)!);
        var people = w.SettlerCount;
        f.Sim.Enqueue(new ExchangeCaptivesCommand(Foe));
        f.RunUntil(() => w.SettlerCount == people + 3, Day(w) * 4);
        Assert.Equal(people + 3, w.SettlerCount);
        Assert.Empty(w.Captives.Where(x => x.State == CaptiveState.Held));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StolenCattleComesHomeForCoinsOrForAMan(bool forMan)
    {
        var (f, _, _) = Village();
        var w = f.World;
        w.AddBuilding("pen", new Vec2(110, 80), 0, complete: true);
        var foe = w.Diplomacy.Get(Foe)!;
        foe.Cattle["cow"] = 1;
        w.AddToStorages("coins", 200, EconomyFixture.StorePos);
        var coins = w.StockTotal("coins");
        int? man = forMan ? Hold(f, Stockade(f)).Id : null;
        f.Sim.Enqueue(new ReclaimCattleCommand(Foe, "cow", man));
        f.Run(0.1);
        Assert.Empty(foe.Cattle);
        Assert.Equal(forMan ? coins : coins - CaptiveRules.CattlePrice(w, "cow"), w.StockTotal("coins"));
        f.RunUntil(() => w.Livestock.Animals.Count == 1, Day(w) * 10);
        Assert.Equal("cow", Assert.Single(w.Livestock.Animals.Values).Kind);
    }

    [Fact]
    public void InWarNoCoinsBuyTheCattleBack()
    {
        var (f, _, _) = Village();
        var foe = f.World.Diplomacy.Get(Foe)!;
        foe.Cattle["cow"] = 1;
        foe.Stance = Stance.War;
        f.World.AddToStorages("coins", 200, EconomyFixture.StorePos);
        f.Sim.Enqueue(new ReclaimCattleCommand(Foe, "cow"));
        f.Run(0.1);
        Assert.Equal(1, foe.Cattle["cow"]);
    }

    // ----- Banners taken -----

    [Fact]
    public void TheBannerOfABeatenBandHangsInTheBarracksAndSteadiesSoldiers()
    {
        var (f, soldiers, _) = Village();
        var w = f.World;
        var e = Runner(f, soldiers, "warrior", Foe, band: 4);
        var calm = MoraleRules.Fear(w, soldiers[0]);
        Assert.True(CaptiveRules.HasBanner(w, w.Raids.Single()));
        f.Run(0.4);
        Assert.Contains(w.Captives, x => x.Id == e.Id && x.Chief);
        Assert.Equal(Foe, Assert.Single(w.Trophies).Faction);
        Assert.Equal(1, CaptiveRules.Hung(w));
        Assert.Equal(calm * (1 - w.Defs.Military.Trophies.Holds), MoraleRules.Fear(w, soldiers[0]), 6);
        for (var i = 0; i < 10; i++) w.Trophies.Add(new Trophy(Foe, 0));
        Assert.Equal(w.Defs.Military.Trophies.Most, CaptiveRules.Hung(w));
    }

    [Fact]
    public void BanditsAndSmallBandsHaveNoBanner()
    {
        var (f, _, _) = Village();
        var raid = CombatTests.Spawn(f, "bandit", 6, Field);
        Assert.False(CaptiveRules.HasBanner(f.World, raid));
        var few = CombatTests.Spawn(f, "warrior", 2, Field);
        few.Faction = Foe;
        Assert.False(CaptiveRules.HasBanner(f.World, few));
    }

    // ----- Saved games -----

    [Fact]
    public void ASavedGameKeepsThemAll()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, seed: 42);
        var w = sim.World;
        w.NextEnemyId = 9;
        var x = new Captive { Id = 5, Name = "Мирон", Kind = "bandit", Race = "human", Faction = Foe, State = CaptiveState.Leaving, Health = 0.5, Food = 0.4, Position = new(30, 30), PreviousPosition = new(30, 30), Path = [new(31, 30)], Exit = new(1, 30) };
        w.Captives.Add(x);
        w.Trophies.Add(new Trophy(Foe, 3));
        w.Diplomacy.Get(Foe)!.Cattle["cow"] = 2;
        w.Diplomacy.CattleHome.Add(new CattleReturn { Faction = Foe, Kind = "sheep", Heads = 1, Day = 7 });
        var back = Snapshot.Restore(TestData.Defs, Snapshot.Capture(sim)).World;
        var y = Assert.Single(back.Captives);
        Assert.Equal((x.Name, x.State, x.Health, x.Food, x.Exit, 1), (y.Name, y.State, y.Health, y.Food, y.Exit, y.Path!.Count));
        Assert.Equal(new Trophy(Foe, 3), Assert.Single(back.Trophies));
        Assert.Equal(2, back.Diplomacy.Get(Foe)!.Cattle["cow"]);
        Assert.Equal("sheep", Assert.Single(back.Diplomacy.CattleHome).Kind);
    }
}
