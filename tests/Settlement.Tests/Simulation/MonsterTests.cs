using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Systems;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Monsters (stage "New troops", Д5): the unburied dead who rise by night, what lurks in a marsh, omens, what is made of trophies, the warlord's counsel and grave.</summary>
public class MonsterTests
{
    private static readonly DefDatabase Defs = TestData.With(s => s with
    {
        Threats = s.Threats with { DailyChance = 0, Risen = s.Threats.Risen with { Chance = 1 } },
        Needs = s.Needs with { Immigration = s.Needs.Immigration with { MaxPerArrival = 0 }, Health = s.Needs.Health with { RecoveryPerDay = 0 } },
        Diplomacy = s.Diplomacy with { RequestChancePerDay = 0, OfferChancePerDay = 0, WarFirstRaidDays = 1000 },
    });

    private static RisenSettings Risen => Defs.Threats.Risen;
    private static LairDef Lair => Defs.Enemy("bog").Lair!;
    private static readonly Vec2 MarshPos = new(97, 97);

    /// <summary>Two houses with grown-ups, bread and water; a marsh far in the corner.</summary>
    private static EconomyFixture Village(int people = 4, params string[] more)
    {
        var f = new EconomyFixture(0, forest: false, defs: Defs);
        var w = f.World;
        TestData.Paint(w, "marsh", 47, 47, 50, 50);
        w.RefreshNavigation();
        w.AddToStorages("bread", 90, EconomyFixture.StorePos);
        w.AddToStorages("firewood", 60, EconomyFixture.StorePos);
        w.AddBuilding("well", new(52, 72), 0, complete: true);
        w.AddBuilding("house", new(40, 82), 0, complete: true);
        w.AddBuilding("house", new(26, 82), 0, complete: true);
        foreach (var id in more) w.AddBuilding(id, new(20 + 16 * Array.IndexOf(more, id), 100), 0, complete: true);
        for (var i = 0; i < people; i++) w.AddSettler("human", new(38 + i, 70), null, [30, 30]);
        w.ThreatsEnabled = true;
        return f;
    }

    private static double Hour(EconomyFixture f) => f.World.DayPosition(f.Sim.GameSeconds);
    private static double Day(EconomyFixture f) => f.World.Defs.Calendar.SecondsPerDay;
    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day(f);
    private static void RunTo(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(Hour(f) - hour) < 0.002, Day(f) * 1.1);
    private static bool Logged(EconomyFixture f, string text) => f.World.EventLog.Any(e => e.Text.Contains(text));

    /// <summary>One of the village lies dead for so many days already.</summary>
    private static Body Dead(EconomyFixture f, double days, Vec2? at = null, int age = 30)
    {
        var w = f.World;
        var s = w.AddSettler("human", at ?? new(60, 60), null, [age, age]);
        var home = w.Buildings.Where(b => b.DefId == "house").OrderBy(b => w.GetState(b.Id)!.Residents.Count(id => id != s.Id)).Last().Id;
        w.RemoveSettler(s.Id);
        var body = new Body { Id = s.Id, Name = s.Name, RaceId = s.RaceId, Appearance = s.Appearance, Age = age, Position = s.Position, DiedAt = Now(f) - days, Cause = "food", Home = home };
        w.LayDown(body);
        return body;
    }

    // ----- The unburied -----

    [Fact]
    public void RavensTellOfOneWhoLiesTooLong()
    {
        var f = Village();
        RunTo(f, 0.4);
        var child = Dead(f, 0.75, age: 5);
        var body = Dead(f, 0.75);
        f.Run(5);
        Assert.False(body.Warned);
        f.Run(0.06 * Day(f));
        Assert.True(body.Warned);
        Assert.False(child.Warned); // children lie still
        Assert.True(Logged(f, "кружляє вороння"));
        Assert.Contains(Advisor.All(f.World), a => a.Id == "restless");
    }

    [Fact]
    public void TheUnburiedRisesDrinksAndFallsAtDawn()
    {
        var f = Village();
        var w = f.World;
        RunTo(f, 0.85);
        var body = Dead(f, 1.5);
        RunTo(f, 0.94);
        var raid = Assert.Single(w.Raids);
        Assert.Same(body, raid.Risen);
        Assert.Equal(0, w.BodyCount);
        Assert.True(raid.Unseen);
        f.RunUntil(() => w.Settlers.Any(s => s.Health < 1), Day(f) * 0.25);
        var drained = w.Settlers.Single(s => s.Health < 1);
        Assert.Equal(1 - Risen.Drink, drained.Health, 2);
        Assert.Equal(body.Home, drained.Home); // it went where it had lived
        Assert.True(Logged(f, "стояло під дверима"));
        f.RunUntil(() => w.EnemyCount == 0, Day(f) * 0.4);
        Assert.Same(body, Assert.Single(w.Bodies));
        Assert.False(body.Still);
        Assert.True(body.Walked);
        // Others fall ill by a body that lies too long, but not by one that walked.
        var by = w.Settlers.First();
        by.Position = body.Position;
        var late = body.DiedAt + 3;
        Assert.Equal(0, SicknessRules.Strength(w, by, SicknessCause.Bodies, late));
        body.Walked = false;
        Assert.True(SicknessRules.Strength(w, by, SicknessCause.Bodies, late) > 0);
        body.Walked = true;
        Assert.False(body.Position == new Vec2(60, 60) && !raid.Members.Any());
        Assert.True(w.Settlers.All(s => s.Health > 0));
        Assert.True(Logged(f, "Поховайте, бо встане ще раз"));
        Assert.False(Logged(f, "Напад відбито"));
        // It rests a few days, then rises again.
        f.Run(Day(f) / 2);
        for (var night = 1; night < Risen.EveryDays; night++) { RunTo(f, 0.96); Assert.Null(RisenRules.Walking(w)); f.Run(Day(f) / 2); }
        RunTo(f, 0.94);
        Assert.NotNull(RisenRules.Walking(w));
    }

    [Fact]
    public void BuriedSlainOrYoungTheyLieStill()
    {
        var f = Village();
        RunTo(f, 0.85);
        Dead(f, 2, age: 6);
        Dead(f, 2).Still = true;
        Dead(f, 0.5);
        RunTo(f, 0.96);
        Assert.Empty(f.World.Raids);

        var peaceful = Village();
        peaceful.World.ThreatsEnabled = false;
        RunTo(peaceful, 0.85);
        Dead(peaceful, 2);
        RunTo(peaceful, 0.96);
        Assert.Empty(peaceful.World.Raids);

        // With a cemetery nobody lies long enough.
        var good = Village(4, "cemetery");
        RunTo(good, 0.4);
        Dead(good, 0.8);
        good.RunUntil(() => good.World.BodyCount == 0, Day(good) * 0.4);
        RunTo(good, 0.96);
        Assert.Empty(good.World.Raids);
    }

    [Fact]
    public void AWatchmanWithATorchDrivesItOff()
    {
        var f = Village();
        var w = f.World;
        w.AddBuilding("belfry", new(60, 76), 0, complete: true);
        RunTo(f, 0.85);
        var body = Dead(f, 1.5, new(110, 20));
        RunTo(f, 0.94);
        var walker = w.Settlers.First(s => WatchRules.HasTorch(w, s));
        var upyr = w.Enemies.Single();
        upyr.Position = upyr.PreviousPosition = walker.Position + new Vec2(3, 0);
        f.RunUntil(() => upyr.Leaving, 5);
        Assert.True(Logged(f, "злякався смолоскипа"));
        f.RunUntil(() => w.EnemyCount == 0, Day(f) * 0.3);
        Assert.False(body.Still);
        Assert.Equal(1, w.BodyCount);
    }

    [Fact]
    public void TheWeakAndTheSickItLeavesAlone()
    {
        var f = Village();
        var w = f.World;
        RunTo(f, 0.85);
        Dead(f, 1.5);
        foreach (var s in w.Settlers) s.Health = Risen.Spares - 0.1;
        RunTo(f, 0.94);
        f.RunUntil(() => w.EnemyCount == 0, Day(f) * 0.4);
        Assert.False(Logged(f, "стояло під дверима"));
        Assert.Equal(4, w.SettlerCount);
    }

    [Fact]
    public void AVillageAwakeGivesItNothing()
    {
        var f = Village();
        var w = f.World;
        RunTo(f, 0.85);
        var body = Dead(f, 1.5, new(110, 20));
        RunTo(f, 0.94);
        Sightings.See(w, w.Raids.Single(), w.Settlers.First());
        f.RunUntil(() => w.Enemies.All(e => e.Leaving), 60);
        Assert.True(Logged(f, "Село не спить"));
        f.RunUntil(() => w.EnemyCount == 0, Day(f) * 0.3);
        Assert.All(w.Settlers, s => Assert.True(s.Health > 0.99));
        Assert.Equal(1, w.BodyCount);
    }

    [Fact]
    public void SlainItNeverRisesAgain()
    {
        var f = Village(6, "barracks");
        var w = f.World;
        foreach (var s in w.Settlers.Take(5).ToList()) w.Enlist(s, "slayer", w.SquadFor(w.Buildings.First(b => b.DefId == "barracks").Id));
        RunTo(f, 0.85);
        var body = Dead(f, 1.5);
        RunTo(f, 0.94);
        var upyr = w.Enemies.Single();
        var i = 0;
        f.Sim.Enqueue(new SquadOrderCommand(w.Squads.Keys.First(), OrderKind.Guard, upyr.Position));
        foreach (var s in w.Settlers.Where(s => s.IsSoldier)) s.Position = s.PreviousPosition = upyr.Position + new Vec2(3, i++);
        f.RunUntil(() => w.EnemyCount == 0, 90);
        Assert.True(body.Still);
        Assert.Same(body, Assert.Single(w.Bodies));
        Assert.Equal("upyr", Assert.Single(w.Heads).Kind);
        RunTo(f, 0.96);
        Assert.Empty(w.Raids);
    }

    // ----- The lurker -----

    private static Raid Bog(EconomyFixture f)
    {
        f.World.ForcedEvents.Add("bog");
        f.Run(1.2);
        return Assert.Single(f.World.Raids);
    }

    private static Settler Stand(EconomyFixture f, Vec2 at)
    {
        var s = f.World.AddSettler("human", at, null, [30, 30]);
        s.Plan.Add(new TaskStep(StepKind.Wait) { Duration = 1000 });
        return s;
    }

    [Fact]
    public void ItLiesWhereTheMarshIsNearest()
    {
        var f = Village();
        RunTo(f, 0.4);
        var raid = Bog(f);
        Assert.Equal("marsh", Defs.Terrain(f.World.Map.TerrainAtWorld(raid.Exit)).Id);
        Assert.True(raid.Unseen);
        Assert.True(LurkerRules.Lies(f.World, f.World.Enemies.Single()));
        Assert.False(f.World.Threatened); // the village lives on
        Assert.True(AlarmRules.BeastSeason(f.World)); // but nobody goes to the wild alone
        // No marsh, no lurker.
        var dry = new EconomyFixture(3, forest: false, defs: Defs);
        dry.World.ForcedEvents.Add("bog");
        dry.Run(1.2);
        Assert.Empty(dry.World.Raids);
    }

    [Fact]
    public void ALonelyOneIsDraggedAwayForGood()
    {
        var f = Village();
        RunTo(f, 0.4);
        var raid = Bog(f);
        var victim = Stand(f, raid.Exit + new Vec2(-16, 0));
        f.RunUntil(() => f.World.Enemies.Single().Holding == victim.Id, 30);
        Assert.False(raid.Unseen);
        f.Run(0.2);
        Assert.Equal(SettlerActivity.BeingDragged, victim.Activity);
        f.RunUntil(() => f.World.GetSettler(victim.Id) is null, 60);
        Assert.Equal(0, f.World.BodyCount); // the marsh gives nobody back
        Assert.True(Logged(f, "затягнуто в болото"));
        f.RunUntil(() => f.World.EnemyCount == 0, 30); // sated
    }

    [Fact]
    public void NeighboursPullTheVictimOut()
    {
        var f = Village();
        RunTo(f, 0.4);
        var raid = Bog(f);
        var victim = Stand(f, raid.Exit + new Vec2(-22, 0));
        f.RunUntil(() => f.World.Enemies.Single().Holding == victim.Id, 30);
        var helpers = Enumerable.Range(0, 2).Select(i => f.World.AddSettler("human", victim.Position + new Vec2(-9, i), null, [30, 30])).ToList();
        f.RunUntil(() => f.World.Enemies.All(e => e.Holding is null), 40);
        Assert.True(victim.Health > 0);
        Assert.NotNull(f.World.GetSettler(victim.Id));
        Assert.True(Logged(f, "вирвали"));
        f.RunUntil(() => f.World.EnemyCount == 0, 40);
        Assert.All(helpers, h => Assert.True(h.Health > 0));
    }

    [Fact]
    public void CompanyAndChildrenAreLeftAlone()
    {
        var f = Village();
        RunTo(f, 0.4);
        var raid = Bog(f);
        for (var i = 0; i < Defs.Threats.Company.Safe; i++) Stand(f, raid.Exit + new Vec2(-14, i));
        f.Run(12);
        Assert.Null(f.World.Enemies.Single().Holding);

        var g = Village();
        RunTo(g, 0.4);
        var other = Bog(g);
        g.World.AddSettler("human", other.Exit + new Vec2(-12, 0), null, [6, 6]);
        g.Run(5);
        Assert.Null(g.World.Enemies.Single().Holding);
    }

    [Fact]
    public void ABlowMakesItLetGo()
    {
        var f = Village();
        var w = f.World;
        RunTo(f, 0.4);
        var raid = Bog(f);
        var victim = Stand(f, raid.Exit + new Vec2(-20, 0));
        var e = w.Enemies.Single();
        f.RunUntil(() => e.Holding is not null, 30);
        w.HurtEnemy(e, 5);
        Assert.Null(e.Holding);
        Assert.True(e.Leaving);
        Assert.True(Logged(f, $"{victim.Name}: вирвано"));
    }

    [Fact]
    public void AnOmenGoesBeforeIt()
    {
        var often = TestData.With(s => s with
        {
            Threats = s.Threats with { DailyChance = 1, Events = [.. s.Threats.Events.Where(e => e.Id == "bog").Select(e => e with { MinDay = 1, MinPopulation = 1, Seasons = [] })] },
        });
        var f = new EconomyFixture(5, forest: false, defs: often);
        var w = f.World;
        TestData.Paint(w, "marsh", 47, 47, 50, 50);
        w.RefreshNavigation();
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        w.ThreatsEnabled = true;
        f.RunUntil(() => w.Omen is not null, Day(f) * 5);
        Assert.Empty(w.Raids);
        Assert.True(Logged(f, "блукають вогники"));
        Assert.Contains(Advisor.All(w), a => a.Id == "lurker");
        var place = w.Omen!.Place!.Value;
        f.RunUntil(() => w.Raids.Count > 0, Day(f) * 1.2);
        Assert.Null(w.Omen);
        Assert.Equal(place, w.Raids[0].Exit);
    }

    // ----- What is made of trophies -----

    private static (EconomyFixture F, BuildingId Shop) Workshop(string kind, string shop)
    {
        var f = Village(6, "barracks", shop);
        var w = f.World;
        w.AddToStorages("iron", 12, EconomyFixture.StorePos);
        w.AddToStorages("clothes", 4, EconomyFixture.StorePos);
        w.Heads.Add(new MonsterHead(kind, "Хтось", 0));
        return (f, w.Buildings.First(b => b.DefId == shop).Id);
    }

    private static void Order(EconomyFixture f, string craft, bool wanted = true) { f.Sim.Enqueue(new OrderCraftCommand(craft, wanted)); f.Run(0.1); }

    [Fact]
    public void AHeadHangsOnTheWallOrGoesToTheSmith()
    {
        var (f, _) = Workshop("troll", "weaponsmith");
        var w = f.World;
        Assert.Equal(1, HeadRules.Hung(w));
        Assert.Equal(["troll_cup", "troll_armor"], CraftRules.Offers(w).Select(x => x.Id));
        Order(f, "troll_armor"); // no armourer
        Assert.Single(w.Heads);
        Order(f, "troll_cup");
        Assert.Empty(w.Heads);
        Assert.Equal(0, HeadRules.Mood(w));
        Order(f, "troll_cup", false); // it hangs again
        Assert.Single(w.Heads);
        Order(f, "troll_cup");
        f.RunUntil(() => w.StockTotal("curio") == 2, Day(f) * 1.5);
        Assert.Empty(w.CraftOrders);
        Assert.Empty(CraftRules.Offers(w));
        Assert.True(Logged(f, "Кубок із троля"));
    }

    [Fact]
    public void AnAmuletKeepsTheDeadInTheirPlace()
    {
        var (f, _) = Workshop("upyr", "armorer");
        Assert.Equal(1, RisenRules.Ward(f.World));
        Order(f, "fang_ward");
        f.RunUntil(() => f.World.Relics.Contains("fang_ward"), Day(f) * 1.5);
        Assert.Equal(0.25, RisenRules.Ward(f.World), 6);
        f.World.Heads.Add(new MonsterHead("upyr", "Хтось", 0));
        Assert.DoesNotContain(CraftRules.Offers(f.World), x => x.Id == "fang_ward"); // one is enough
    }

    [Fact]
    public void ALanternShowsTheWatchMore()
    {
        var f = Village(5, "belfry");
        RunTo(f, 0.95);
        var w = f.World;
        var walker = w.Settlers.First(s => WatchRules.HasTorch(w, s));
        var before = WatchRules.Sight(w, walker);
        w.Relics.Add("bog_lantern");
        Assert.Equal(before * 1.5, WatchRules.Sight(w, walker), 6);
    }

    [Fact]
    public void AFangBladeGoesToAHunterAndBitesMonsters()
    {
        var f = Village(4, "barracks");
        var w = f.World;
        var men = w.Settlers.Take(3).ToList();
        var barracks = w.Buildings.First(b => b.DefId == "barracks").Id;
        w.Enlist(men[0], "infantry", w.SquadFor(barracks));
        w.Enlist(men[1], "slayer", w.SquadFor(barracks));
        w.Enlist(men[2], "infantry", w.SquadFor(barracks));
        var (plain, wolf, man) = (FighterRules.Attack(w, men[0], Defs.Enemy("troll")), FighterRules.Attack(w, men[0], Defs.Enemy("wolf")), FighterRules.Attack(w, men[0], Defs.Enemy("bandit")));
        men[0].Battles = 9;
        w.WornGear.Add(new GearPiece { Item = "fang_blade" });
        w.WornGear.Add(new GearPiece { Item = "troll_armor" });
        f.Run(1);
        Assert.Empty(w.WornGear);
        var bladed = men.Single(s => s.Soldier!.Gear.Any(g => g.Item == "fang_blade"));
        var armoured = men.Single(s => s.Soldier!.Gear.Any(g => g.Item == "troll_armor"));
        Assert.Equal(men[1], armoured);
        Assert.True(w.DefenseOf(armoured) > Defs.Unit("slayer").Defense);
        if (bladed != men[0]) return; // a hunter who fights with a blade takes it first
        Assert.True(FighterRules.Attack(w, men[0], Defs.Enemy("troll")) / plain > FighterRules.Attack(w, men[0], Defs.Enemy("wolf")) / wolf);
        Assert.True(FighterRules.Attack(w, men[0], Defs.Enemy("wolf")) / wolf > FighterRules.Attack(w, men[0], Defs.Enemy("bandit")) / man);
    }

    // ----- The warlord -----

    [Fact]
    public void AWarlordAdvisesByTheirTemper()
    {
        var f = Village(3);
        var w = f.World;
        WarlordRules.Counsel Says(string temper, double ours)
        {
            w.Warlord = new Warlord(w.Settlers.First().Id.Value, "Він", temper, 0);
            return WarlordRules.Advises(w, ours, 100)!.Value;
        }
        Assert.Equal(WarlordRules.Counsel.Go, Says("bold", 90));
        Assert.Equal(WarlordRules.Counsel.Wait, Says("careful", 90));
        Assert.Equal(WarlordRules.Counsel.Wait, Says("careful", 130));
        Assert.Equal(WarlordRules.Counsel.Go, Says("steadfast", 130));
        Assert.Equal(WarlordRules.Counsel.Go, Says("careful", 150));
        Assert.Equal(WarlordRules.Counsel.Never, Says("bold", 40));
        w.Warlord = null;
        Assert.Null(WarlordRules.Advises(w, 200, 100));
    }

    [Fact]
    public void SoldiersRememberTheirWarlordByTheGrave()
    {
        var f = Village(6, "barracks", "cemetery");
        var w = f.World;
        var men = w.Settlers.Take(4).ToList();
        foreach (var s in men) w.Enlist(s, "infantry", w.SquadFor(w.Buildings.First(b => b.DefId == "barracks").Id));
        w.Warlord = new Warlord(men[0].Id.Value, men[0].Name, "bold", 0);
        RunTo(f, 0.3);
        men[0].Health = 0;
        f.RunUntil(() => w.BodyCount > 0, 5);
        Assert.True(w.Bodies.Single().Warlord);
        f.RunUntil(() => w.BodyCount == 0, Day(f));
        var yard = w.Buildings.First(b => b.DefId == "cemetery");
        Assert.True(Assert.Single(w.GetState(yard.Id)!.Graves).Warlord);
        var grave = BurialRules.WarlordsGrave(w, yard)!.Value;

        // The day of memory.
        var near = new HashSet<int>();
        for (var i = 0; i < 400 && !MemorialRules.IsDay(w); i++)
        {
            foreach (var s in w.Settlers) { (s.Rest, s.Health) = (1, 1); Array.Fill(s.Needs, 1); }
            f.RunUntil(() => MemorialRules.IsDay(w), Day(f) / 4, fail: false);
        }
        f.RunUntil(() => { foreach (var s in men.Skip(1)) if (s.Activity == SettlerActivity.Remembering && s.Position.DistanceTo(grave) < 4) near.Add(s.Id.Value); return near.Count == 3; }, Day(f), fail: false);
        Assert.Equal(3, near.Count);
    }

    // ----- Saves and data -----

    // ----- A grave without a body -----

    [Fact]
    public void OneTheMarshTookHasAGraveWithNobodyInIt()
    {
        var f = Village(4, "cemetery");
        var w = f.World;
        RunTo(f, 0.35);
        var victim = w.Settlers.Last();
        var kin = w.Settlers.First();
        kin.Spouse = victim.Id.Value;
        w.Die(victim, LurkerRules.Taken, Now(f));
        Assert.Equal(0, w.BodyCount);
        Assert.Equal(victim.Id, Assert.Single(w.Unreturned).Id);
        // A body comes first.
        var body = Dead(f, 0.1);
        var yard = w.GetState(w.Buildings.First(b => b.DefId == "cemetery").Id)!;
        f.RunUntil(() => yard.Graves.Count > 0, Day(f));
        Assert.Equal((body.Id.Value, false), (yard.Graves[0].Id, yard.Graves[0].Empty));
        var before = kin.Grief;
        f.RunUntil(() => yard.Graves.Count > 1, Day(f));
        Assert.Equal((victim.Id.Value, true, LurkerRules.Taken), (yard.Graves[1].Id, yard.Graves[1].Empty, yard.Graves[1].Cause));
        Assert.Empty(w.Unreturned);
        Assert.True(kin.Grief < before);
        Assert.True(Logged(f, "Могила без тіла: " + victim.Name));
    }

    [Fact]
    public void NobodyKnowsOfTheFallenUntilTheOthersAreHome()
    {
        var f = Village(6, "cemetery");
        var w = f.World;
        RunTo(f, 0.3);
        var gone = w.Settlers.Last();
        w.Diplomacy.Embassies.Add(new Settlement.Simulation.Diplomacy.Embassy { Id = 77, Faction = w.Diplomacy.Factions[0].Id, Town = w.Diplomacy.Factions[0].Capital.Name, People = [], Phase = Settlement.Simulation.Diplomacy.EmbassyPhase.Going, Start = Now(f), End = Now(f) + 50, RoadDays = 50 });
        gone.Embassy = 77;
        w.SendAway(gone);
        w.RemoveAway(gone.Id);
        Assert.Equal(77, Assert.Single(w.Unreturned).Journey);
        Assert.Null(BurialRules.Awaited(w));
        f.Run(Day(f) * 0.3);
        Assert.Single(w.Unreturned);
        w.Diplomacy.Embassies.Clear();
        Assert.NotNull(BurialRules.Awaited(w));
        f.RunUntil(() => w.Unreturned.Count == 0, Day(f) * 1.5);
        Assert.True(Assert.Single(w.GetState(w.Buildings.First(b => b.DefId == "cemetery").Id)!.Graves).Empty);
    }

    [Fact]
    public void WhoeverIsCalledAwayLeavesTheEmptyGraveToAnother()
    {
        var f = Village(3, "cemetery");
        var w = f.World;
        RunTo(f, 0.35);
        w.Die(w.Settlers.Last(), LurkerRules.Taken, Now(f));
        f.RunUntil(() => w.Unreturned[0].Bearer is not null, Day(f));
        w.AbortPlan(w.GetSettler(w.Unreturned[0].Bearer!.Value)!);
        Assert.Null(w.Unreturned[0].Bearer);
        f.RunUntil(() => w.Unreturned.Count == 0, Day(f));
    }

    [Fact]
    public void AllOfItIsSaved()
    {
        var sim = new GameSimulation(Defs, 777);
        var w = sim.World;
        var s = w.AddSettler("human", w.Map.StartPosition, null, [30, 30]);
        w.RemoveSettler(s.Id);
        var body = new Body { Id = s.Id, Name = s.Name, RaceId = s.RaceId, Age = 30, Position = s.Position, DiedAt = 0, Cause = "food", Home = new BuildingId(1) };
        w.LayDown(body);
        RisenRules.Rise(w, sim.Events, body, 10);
        w.Enemies.Single().Visited.Add(3);
        body.Warned = true;
        w.Heads.Add(new MonsterHead("troll", "Хтось", 2));
        w.CraftOrders.Add(new CraftOrder("fang_blade", new MonsterHead("upyr", "Хтось", 3)));
        w.Relics.Add("bog_lantern");
        w.Omen = new Omen("bog", 9, new(90, 90));
        w.Unreturned.Add(new Lost { Id = new(900), Name = "Далекий", Age = 40, Cause = "war", Warlord = true, Journey = 5 });
        var file = SaveFile.Write(sim, "t");
        var back = SaveFile.Load(Defs, file).World;
        Assert.Equal(w.CraftOrders, back.CraftOrders);
        Assert.Equal(w.Relics, back.Relics);
        var lost = Assert.Single(back.Unreturned);
        Assert.Equal((900, "Далекий", 40, "war", true, 5), (lost.Id.Value, lost.Name, lost.Age, lost.Cause, lost.Warlord, lost.Journey));
        Assert.Empty(SaveFile.Load(Defs, SnowAndIceTests.Downgrade(file, 55, x => x.Remove("Unreturned"))).World.Unreturned);
        Assert.Equal((w.Omen, w.LastRisenRoll, w.RisenRestsUntil), (back.Omen, back.LastRisenRoll, back.RisenRestsUntil));
        Assert.Equal(w.Day + Risen.EveryDays, back.RisenRestsUntil);
        var risen = back.Raids.Single().Risen!;
        Assert.Equal((body.Id, body.Home, true, body.DiedAt), (risen.Id, risen.Home, risen.Warned, risen.DiedAt));
        Assert.Equal([3], back.Enemies.Single().Visited);
        Assert.Throws<SaveException>(() => SaveFile.Load(Defs, SnowAndIceTests.Downgrade(file, SaveFile.FormatVersion, x => x["Relics"]![0] = "nothing")));
        w.Raids.Clear();
        w.RemoveEnemy(w.Enemies.Single().Id);
        var old = SaveFile.Load(Defs, SnowAndIceTests.Downgrade(SaveFile.Write(sim, "t"), 54, x => { foreach (var key in new[] { "CraftOrders", "Relics", "Omen", "LastRisenRoll" }) x.Remove(key); })).World;
        Assert.Empty(old.Relics);
        Assert.Null(old.Omen);
    }

    [Fact]
    public void WrongNumbersAreRefused()
    {
        void Refused(Func<DefSet, DefSet> change, string what) => Assert.Contains(what, Assert.ThrowsAny<Exception>(() => TestData.With(change)).Message);
        Refused(s => s with { Threats = s.Threats with { Risen = s.Threats.Risen with { AfterDays = 9 } } }, "risen");
        Refused(s => s with { Threats = s.Threats with { Enemies = [.. s.Threats.Enemies.Select(e => e.Id == "bog" ? e with { Lair = null } : e)] } }, "needs a lair");
        Refused(s => s with { Military = s.Military with { Crafts = [.. s.Military.Crafts.Select(x => x with { Relic = new RelicDef() })] } }, "one of them");
        Refused(s => s with { Military = s.Military with { Crafts = [.. s.Military.Crafts.Select(x => x with { From = "wolf" })] } }, "leaves a trophy");
    }
}
