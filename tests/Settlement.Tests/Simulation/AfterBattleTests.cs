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

/// <summary>Wages, spoils, weariness of war, veterans, the memorial stone and named weapons (stage С7, К4).</summary>
public class AfterBattleTests
{
    private const string Foe = "chornogor";
    private static readonly Vec2 Field = new(100, 40);
    private static readonly DefDatabase Quiet = TestData.With(s => s with
    {
        Threats = s.Threats with { Events = [] },
        Needs = s.Needs with { Immigration = s.Needs.Immigration with { MaxPerArrival = 0 } },
        Diplomacy = s.Diplomacy with { Campaign = s.Diplomacy.Campaign with { Luck = 0 } },
    });

    private static EconomyFixture Village(int soldiers = 3, string unit = "infantry", int others = 5)
    {
        var f = new EconomyFixture(settlers: soldiers + others, wood: 60, stone: 0, forest: false, defs: Quiet);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 60, EconomyFixture.StorePos);
        var barracks = w.AddBuilding("barracks", new Vec2(60, 84), 0, complete: true).Id;
        foreach (var s in w.Settlers.Take(soldiers).ToList()) w.Enlist(s, unit, w.SquadFor(barracks));
        return f;
    }

    private static List<Settler> Soldiers(EconomyFixture f) => f.World.Settlers.Where(s => s.IsSoldier).ToList();
    private static double Day(GameWorld w) => w.Defs.Calendar.SecondsPerDay;
    private static MilitarySettings M(GameWorld w) => w.Defs.Military;

    /// <summary>Runs until the next payday is over, everybody fed.</summary>
    private static void NextSeason(EconomyFixture f)
    {
        var w = f.World;
        var before = w.PaidOn;
        for (var i = 0; i < 60 && w.PaidOn == before; i++)
        {
            foreach (var s in w.Settlers) Array.Fill(s.Needs, 1);
            f.RunUntil(() => w.PaidOn != before, Day(w) / 2, fail: false);
        }
        Assert.NotEqual(before, w.PaidOn);
    }

    private static Settler Child(EconomyFixture f, Settler of, double age = 10)
    {
        var w = f.World;
        var x = w.AddSettler(of.RaceId, of.Position, Sex.Female, born: w.Day - age * w.Defs.Population.Life.DaysPerYear);
        x.Father = of.Id.Value;
        return x;
    }

    // ----- Wages -----

    [Fact]
    public void SoldiersArePaidEverySeasonAndTheMilitiaServesForNothing()
    {
        var f = Village(soldiers: 2);
        var w = f.World;
        w.Enlist(w.Settlers.First(s => !s.IsSoldier), "militia", w.Squads.Values.First());
        w.AddToStorages("coins", 50, EconomyFixture.StorePos);
        Assert.Equal(4, WarRules.Wages(w));
        NextSeason(f);
        Assert.Equal(46, w.StockTotal("coins"));
        Assert.Equal(1, w.Defs.DayOfSeason(w.PaidOn!.Value));
        f.Run(Day(w) * 0.5);
        Assert.Equal(46, w.StockTotal("coins")); // once a season
        Assert.All(Soldiers(f), s => Assert.Equal(0, s.Soldier!.Unpaid));
    }

    [Fact]
    public void WithoutCoinsTheSpiritSinksAndTheDebtIsPaidAsSoonAsThereAreSome()
    {
        var f = Village(soldiers: 2);
        var w = f.World;
        NextSeason(f);
        var s = Soldiers(f)[0];
        Assert.Equal((1, 4), (s.Soldier!.Unpaid, WarRules.Debt(w)));
        Assert.Equal(1 - M(w).Pay.Unpaid, MoraleRules.Ceiling(w, s), 6);
        w.AddToStorages("coins", 3, EconomyFixture.StorePos);
        f.Run(6);
        Assert.Equal((1, 2), (w.StockTotal("coins"), WarRules.Debt(w))); // enough for one of them
        w.AddToStorages("coins", 3, EconomyFixture.StorePos);
        f.Run(6);
        Assert.Equal(0, WarRules.Debt(w));
        Assert.Equal(1, MoraleRules.Ceiling(w, s), 6);
    }

    [Fact]
    public void NobodyLeavesAtOnceButInTheEndTheyLayTheArmsDown()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var s = Soldiers(f)[0];
        for (var i = 0; i < M(w).Pay.LeavesAfter; i++) NextSeason(f);
        Assert.True(s.IsSoldier);
        var weapons = w.StockTotal("weapons");
        NextSeason(f);
        Assert.False(s.IsSoldier);
        Assert.Equal(weapons + 1, w.StockTotal("weapons"));
        Assert.Contains(w.EventLog, e => e.EventId == "quit");
    }

    [Fact]
    public void WhoeverRanCanAlwaysCalmDown()
    {
        var f = Village(soldiers: 1);
        var s = Soldiers(f)[0];
        (s.Soldier!.Unpaid, f.World.Weariness, s.Rest) = (9, 1, 0);
        Array.Fill(s.Needs, 0);
        s.Wound = new Wound();
        Assert.True(MoraleRules.Ceiling(f.World, s) >= M(f.World).Morale.RalliesAt);
    }

    // ----- Spoils -----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CoinsOfACampaignAreSharedIfThePlayerWishes(bool share)
    {
        var f = Village(soldiers: 6);
        var w = f.World;
        w.AddToStorages("bread", 200, EconomyFixture.StorePos);
        var foe = w.Diplomacy.Get(Foe)!;
        DiplomacyRules.DeclareWar(w, foe, byPlayer: true);
        f.Sim.Enqueue(new ShareSpoilsCommand(share));
        foreach (var s in Soldiers(f)) s.Soldier!.Unpaid = 1;
        w.PaidOn = 0;
        f.Sim.Enqueue(new SendCampaignCommand(Foe, foe.Towns.First(t => !t.Capital).Name, [.. Soldiers(f).Select(s => s.Id.Value)], 0, CampaignAim.Plunder, []));
        f.RunUntil(() => w.Diplomacy.Battles.Count > 0, Day(w) * 20);
        var report = w.Diplomacy.Battles[0];
        Assert.True(report.Won);
        Assert.True(report.Loot["coins"] > 8);
        f.RunUntil(() => w.Diplomacy.Embassies.Count == 0, Day(w) * 10);
        var men = Soldiers(f);
        Assert.NotEmpty(men);
        Assert.All(men, s => Assert.Equal((share, 1), (WarRules.HasSpoils(w, s), s.Battles)));
        var given = share ? (int)Math.Ceiling(report.Loot["coins"] * M(w).Spoils.Share) : 0;
        Assert.InRange(w.StockTotal("coins"), 1, report.Loot["coins"] - given); // debts are taken from the rest
        if (!share) return;
        Assert.All(men, s => Assert.Equal(0, s.Soldier!.Unpaid));
        var fear = MoraleRules.Fear(w, men[0]);
        men[0].SpoilsUntil = 0;
        Assert.Equal(fear / M(w).Spoils.Holds, MoraleRules.Fear(w, men[0]), 6);
    }

    // ----- Weariness -----

    [Fact]
    public void ManyFallenMakeEverybodyGloomyAndItPasses()
    {
        var f = Village(soldiers: 3, others: 7);
        var w = f.World;
        foreach (var s in Soldiers(f).Take(2)) w.Die(s, "bandit", 0);
        Assert.Equal(2, w.Fallen.Count);
        Assert.InRange(w.Weariness, 0.5, 0.55); // a fifth of the settlement
        Assert.True(WarRules.MoodLoss(w) > 0.05);
        f.Run(6);
        Assert.True(w.IsWeary);
        Assert.Contains(w.EventLog, e => e.EventId == "weary" && e.Bad);
        var before = w.Weariness;
        f.Run(Day(w));
        var slow = before - w.Weariness;
        Assert.Equal(M(w).Weariness.FadePerDay, slow, 3);
        w.AddBuilding("memorial_stone", new Vec2(80, 60), 0, complete: true);
        before = w.Weariness;
        f.Run(Day(w));
        Assert.Equal(slow * M(w).Weariness.Stone, before - w.Weariness, 3);
        before = w.Weariness;
        DiplomacyRules.MakePeace(w, w.Diplomacy.Get(Foe)!);
        Assert.Equal(before - M(w).Weariness.Peace, w.Weariness, 6);
        f.Run(Day(w));
        Assert.False(w.IsWeary);
    }

    [Fact]
    public void AnOrdinaryDeathIsNoWar()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        w.Die(w.Settlers.First(s => !s.IsSoldier), "wolf", 0);
        w.Die(w.Settlers.First(s => !s.IsSoldier), "food", 0);
        Assert.Empty(w.Fallen);
        Assert.Equal(0, w.Weariness);
        w.Die(Soldiers(f)[0], "wolf", 0); // a soldier fell on duty
        Assert.Single(w.Fallen);
    }

    // ----- Veterans -----

    [Fact]
    public void WhoComesThroughManyBattlesIsAVeteranAndTeaches()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var s = Soldiers(f)[0];
        w.AddToStorages("weapons", 2, EconomyFixture.StorePos);
        var (blow, fear) = (w.AttackOf(s), MoraleRules.Fear(w, s));
        for (var i = 1; i <= M(w).Veterans.Battles; i++)
        {
            Assert.False(VeteranRules.IsVeteran(w, s));
            s.Position = s.PreviousPosition = Field;
            CombatTests.Spawn(f, "bandit", 1, Field + new Vec2(1, 0));
            w.Enemies.Single().Hp = 1;
            f.RunUntil(() => w.Raids.Count == 0, 60);
            s.Health = 1;
            s.Wound = null;
            Assert.Equal(i, s.Battles);
        }
        Assert.True(VeteranRules.IsVeteran(w, s));
        Assert.Equal(blow * M(w).Veterans.Strike, w.AttackOf(s), 3);
        Assert.True(MoraleRules.Fear(w, s) < fear);
        f.Sim.Enqueue(new TrainSoldierCommand(w.Buildings.First(b => b.DefId == "barracks").Id, "infantry"));
        f.Run(0.1);
        var recruit = Soldiers(f).Single(x => x != s);
        Assert.True(recruit.Soldier!.Drilled);
        Assert.Equal(M(w).Veterans.Drill, MoraleRules.Experience(w, recruit));
    }

    // ----- Named weapons -----

    private static GearPiece Name(EconomyFixture f, Settler s, string deed = "duel")
    {
        SkillRules.Did(f.World, s, deed);
        return NamedArms.Of(s)!;
    }

    [Fact]
    public void AGreatDeedNamesTheWeaponAndItIsNoLongerLikeOthers()
    {
        var f = Village(soldiers: 2);
        var w = f.World;
        var (s, other) = (Soldiers(f)[0], Soldiers(f)[1]);
        var blow = w.AttackOf(s);
        SkillRules.Did(w, s, "fight");
        Assert.Null(NamedArms.Of(s));
        var sword = Name(f, s);
        Assert.Contains(sword.Name, M(w).Named.Names["weapons"]);
        Assert.Equal(blow * M(w).Named.Strike, w.AttackOf(s), 3);
        Assert.NotEqual(sword.Name, Name(f, other).Name);
        GearRules.Strikes(w, s);
        Assert.Equal(1 - M(w).Gear.Items["weapons"].Strike * M(w).Named.Wear, sword.Condition, 6);
        // Laid down, it stays with its owner; and is taken up again.
        var stock = w.StockTotal("weapons");
        f.Sim.Enqueue(new DisbandSoldierCommand(s.Id));
        f.Run(0.1);
        Assert.Same(sword, s.Arms);
        Assert.Equal(stock, w.StockTotal("weapons"));
        w.TakeFromStorages("weapons", stock, default);
        f.Sim.Enqueue(new TrainSoldierCommand(w.Buildings.First(b => b.DefId == "barracks").Id, "infantry"));
        f.Run(0.1);
        Assert.True(s.IsSoldier); // the only one with anything to fight with
        Assert.Null(s.Arms);
        Assert.Same(sword, Assert.Single(s.Soldier!.Gear));
    }

    [Fact]
    public void ItGoesToTheEldestChildAndSteadiesThem()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var s = Soldiers(f)[0];
        var sword = Name(f, s);
        var younger = Child(f, s, 8);
        var elder = Child(f, s, 20);
        w.Die(s, "bandit", 0);
        Assert.Same(sword, elder.Arms);
        Assert.Null(younger.Arms);
        Assert.Equal(s.Name, sword.From);
        Assert.Empty(w.FieldGear);
        var barracks = w.AddBuilding("barracks", new Vec2(30, 84), 0, complete: true).Id;
        w.Enlist(elder, "infantry", w.SquadFor(barracks), GearRules.Take(w, w.Defs.Unit("infantry"), default, elder));
        var fear = MoraleRules.Fear(w, elder);
        sword.From = null;
        Assert.Equal(MoraleRules.Fear(w, elder) * M(w).Named.Heir, fear, 6);
    }

    [Fact]
    public void WithoutChildrenItLiesOnTheFieldAndIsNeverMixedWithTheStores()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var s = Soldiers(f)[0];
        var sword = Name(f, s);
        w.Die(s, "bandit", 0);
        var lies = Assert.Single(w.FieldGear).Piece;
        Assert.Equal(sword.Name, lies.Name);
        lies.Condition = 1;
        var stock = w.StockTotal("weapons");
        GearRules.PutAway(w, lies, default);
        f.Run(5);
        Assert.Equal(stock, w.StockTotal("weapons"));
        Assert.Equal(sword.Name, Assert.Single(w.WornGear, g => g.Name is not null).Name);
    }

    // ----- Memory and peace -----

    [Fact]
    public void OnTheDayOfMemoryPeopleStandByTheStone()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var stone = w.AddBuilding("memorial_stone", new Vec2(80, 60), 0, complete: true);
        Assert.Empty(MemorialRules.Graveyards(w));
        w.Fallen.Add(new Fallen(99, "Мирон", 0, "warrior", "Крем'янець")); // never came home: there is no grave
        Assert.Equal(stone.Id, Assert.Single(MemorialRules.Graveyards(w)).Id);
        for (var i = 0; i < 200 && !w.Settlers.Any(s => MemorialRules.Remembered(w, s)); i++)
        {
            foreach (var s in w.Settlers) (s.Rest, s.Health) = (1, 1);
            foreach (var s in w.Settlers) Array.Fill(s.Needs, 1);
            f.RunUntil(() => w.Settlers.Any(s => MemorialRules.Remembered(w, s)), Day(w) / 4, fail: false);
        }
        Assert.Contains(w.Settlers, s => MemorialRules.Remembered(w, s));
    }

    [Fact]
    public void PeaceSendsTheirCaptivesHomeToo()
    {
        var f = Village();
        var w = f.World;
        var foe = w.Diplomacy.Get(Foe)!;
        foe.Stance = Stance.War;
        Captive Man(string? faction) => new() { Id = w.NextEnemyId++, Name = "Мирон", Kind = "warrior", Race = "human", Faction = faction, State = CaptiveState.Yielded, Health = 1, Food = 1, Position = Field, PreviousPosition = Field, Exit = new(1, 40), Since = 0 };
        var (his, bandit) = (Man(Foe), Man(null));
        w.Captives.AddRange([his, bandit]);
        DiplomacyRules.MakePeace(w, foe);
        Assert.Equal(CaptiveState.Leaving, his.State);
        Assert.Equal(CaptiveState.Yielded, bandit.State);
    }

    [Fact]
    public void ABannerGivenBackInPeaceIsRemembered()
    {
        var f = Village();
        var w = f.World;
        var foe = w.Diplomacy.Get(Foe)!;
        w.Trophies.Add(new Trophy(Foe, 0));
        foe.Stance = Stance.War;
        f.Sim.Enqueue(new ReturnBannerCommand(Foe));
        f.Run(0.1);
        Assert.Single(w.Trophies);
        foe.Stance = Stance.Peace;
        var attitude = foe.Attitude;
        f.Sim.Enqueue(new ReturnBannerCommand(Foe));
        f.Run(0.1);
        Assert.Empty(w.Trophies);
        Assert.Equal(attitude + M(w).Trophies.Returned, foe.Attitude, 1);
    }

    // ----- Saved games -----

    [Fact]
    public void ASavedGameKeepsItAll()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, seed: 42);
        var w = sim.World;
        var s = w.Settlers.First();
        (s.Battles, s.SpoilsUntil, s.Arms) = (3, 5, new GearPiece { Item = "weapons", Name = "Гроза", Deed = "за взяте місто", From = "Остап" });
        var squad = w.SquadFor(w.AddBuilding("barracks", w.Map.StartPosition + new Vec2(40, 0), 0, complete: true).Id);
        var soldier = w.Settlers.Skip(1).First();
        w.Enlist(soldier, "infantry", squad);
        (soldier.Soldier!.Unpaid, soldier.Soldier.Drilled) = (2, true);
        var raid = w.StartRaid("test", "bandit", w.Map.StartPosition, 1, 0);
        raid.Fighters.Add(soldier.Id.Value);
        w.Fallen.Add(new Fallen(99, "Мирон", 1, "warrior", "Крем'янець"));
        (w.Weariness, w.IsWeary, w.SharesSpoils, w.PaidOn) = (0.4, true, false, 12);
        var back = Snapshot.Restore(TestData.Defs, Snapshot.Capture(sim)).World;
        var t = back.GetSettler(s.Id)!;
        Assert.Equal((3, 5.0, s.Arms), (t.Battles, t.SpoilsUntil, t.Arms));
        var q = back.GetSettler(soldier.Id)!.Soldier!;
        Assert.Equal((2, true), (q.Unpaid, q.Drilled));
        Assert.Equal([soldier.Id.Value], back.Raids.Single(r => r.Id == raid.Id).Fighters);
        Assert.Equal(w.Fallen, back.Fallen);
        Assert.Equal((0.4, true, false, (long?)12), (back.Weariness, back.IsWeary, back.SharesSpoils, back.PaidOn));
    }
}
