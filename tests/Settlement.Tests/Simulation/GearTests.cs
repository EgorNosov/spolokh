using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Weapons and armour, banners and duels (stage С7, К2).</summary>
public class GearTests
{
    private static readonly Vec2 Field = new(100, 40);

    private static (EconomyFixture F, List<Settler> Soldiers, Squad Squad, BuildingId Barracks) Squad(int count, string unit = "infantry", int others = 0)
    {
        var f = new EconomyFixture(settlers: count + others, wood: 0, stone: 0, forest: false);
        f.World.ThreatsEnabled = false;
        var barracks = f.World.AddBuilding("barracks", new Vec2(60, 84), 0, complete: true).Id;
        foreach (var (item, n) in f.World.Defs.Unit(unit).Equipment) f.World.AddToStorages(item, n * count, EconomyFixture.StorePos);
        for (var i = 0; i < count; i++) f.Sim.Enqueue(new TrainSoldierCommand(barracks, unit));
        f.Run(0.1);
        var soldiers = f.World.Settlers.Where(s => s.IsSoldier).ToList();
        Assert.Equal(count, soldiers.Count);
        return (f, soldiers, f.World.Squads.Values.First(), barracks);
    }

    private static void Place(IEnumerable<Settler> soldiers, Vec2 at)
    {
        var i = 0;
        foreach (var s in soldiers) s.Position = s.PreviousPosition = at + new Vec2(0, i++);
    }

    private static List<T> Collect<T>(EconomyFixture f) where T : Settlement.Core.Events.IDomainEvent
    {
        var list = new List<T>();
        f.Sim.Events.Subscribe<T>(list.Add);
        return list;
    }

    private static bool Until(EconomyFixture f, Func<bool> done, double seconds)
    {
        for (var t = 0.0; t < seconds && !done(); t++) f.Run(1);
        return done();
    }

    // ----- Wear -----

    [Fact]
    public void AFightWearsOutWeapons()
    {
        var (f, all, _, _) = Squad(2);
        Assert.All(all, s => Assert.Equal(1, Assert.Single(s.Soldier!.Gear).Condition));
        Place(all, Field);
        CombatTests.Spawn(f, "bandit", 2, Field + new Vec2(3, 0));
        f.Run(10);
        Assert.Contains(all, s => s.Soldier!.Gear[0].Condition < 1);
    }

    [Fact]
    public void SlightWearDoesNotMatterAndAUselessWeaponStillStrikes()
    {
        var (f, all, _, _) = Squad(1);
        var (w, s) = (f.World, all[0]);
        var (attack, defense) = (w.AttackOf(s), w.DefenseOf(s));
        var gear = s.Soldier!.Gear[0];
        gear.Condition = GearRules.Settings(w).GoodFrom;
        Assert.Equal(attack, w.AttackOf(s), 6);
        Assert.DoesNotContain("зношен", GearText.Of(w, s));
        gear.Condition = 0;
        var def = GearRules.Def(w, "weapons")!;
        Assert.Equal(attack * def.Attack, w.AttackOf(s), 6);
        Assert.Equal(defense * def.Defense, w.DefenseOf(s), 6);
        Assert.Contains("(зношено)", GearText.Of(w, s));
        gear.Condition = 0.3;
        Assert.InRange(w.AttackOf(s), attack * def.Attack + 0.01, attack - 0.01);
    }

    [Fact]
    public void DisbandingDoesNotMendAnything()
    {
        var (f, all, _, barracks) = Squad(1);
        var w = f.World;
        all[0].Soldier!.Gear[0].Condition = 0.5;
        f.Sim.Enqueue(new DisbandSoldierCommand(all[0].Id));
        f.Run(0.1);
        Assert.Equal(0, w.StockTotal("weapons"));
        Assert.Equal(0.5, Assert.Single(w.WornGear).Condition);
        Assert.Contains("×1", GearText.Chest(w));

        f.Sim.Enqueue(new TrainSoldierCommand(barracks, "infantry"));
        f.Run(0.1);
        Assert.Empty(w.WornGear);
        Assert.Equal(0.5, w.Settlers.Single(s => s.IsSoldier).Soldier!.Gear[0].Condition);
    }

    [Fact]
    public void NobodyIsArmedWithScrapAndNewThingsGoFirst()
    {
        var (f, all, _, barracks) = Squad(1, others: 1);
        var w = f.World;
        w.WornGear.Add(new GearPiece { Item = "weapons", Condition = 0.1 });
        f.Sim.Enqueue(new TrainSoldierCommand(barracks, "infantry"));
        f.Run(0.1);
        Assert.Single(w.Settlers, s => s.IsSoldier);
        w.WornGear.Add(new GearPiece { Item = "weapons", Condition = 0.5 });
        w.AddToStorages("weapons", 1, EconomyFixture.StorePos);
        f.Sim.Enqueue(new TrainSoldierCommand(barracks, "infantry"));
        f.Run(0.1);
        Assert.All(w.Settlers.Where(s => s.IsSoldier), s => Assert.Equal(1, s.Soldier!.Gear[0].Condition));
        Assert.Equal(2, w.WornGear.Count);
    }

    // ----- Mending -----

    [Fact]
    public void TheSmithMendsTheThingsOfThoseAtHomeWithOneLotOfIron()
    {
        var (f, all, _, _) = Squad(3, others: 1);
        var w = f.World;
        f.World.AddToStorages("iron", 1, EconomyFixture.StorePos);
        foreach (var s in all) s.Soldier!.Gear[0].Condition = 0.4;
        w.WornGear.Add(new GearPiece { Item = "weapons", Condition = 0.5 });
        var smithy = w.AddBuilding("weaponsmith", new Vec2(70, 70), 0, complete: true).Id;
        Assert.Contains("Чекає ремонту: 4", GearText.Shop(w, w.GetBuilding(smithy)!));
        var mended = Collect<GearMended>(f);
        Assert.True(Until(f, () => mended.Count > 0, 300));
        Assert.Equal(3, mended[0].Pieces);
        Assert.All(all, s => Assert.Equal(1, s.Soldier!.Gear[0].Condition));
        Assert.Equal(0, w.StockTotal("iron"));
        Assert.Equal(0.5, Assert.Single(w.WornGear).Condition); // no iron left for this one
        w.AddToStorages("iron", 1, EconomyFixture.StorePos);
        Assert.True(Until(f, () => w.StockTotal("weapons") == 1, 300));
        Assert.Empty(w.WornGear);
    }

    [Fact]
    public void AFullStoreOfNewWeaponsDoesNotStopTheMending()
    {
        var (f, all, _, _) = Squad(1, others: 1);
        var w = f.World;
        w.AddToStorages("iron", 1, EconomyFixture.StorePos);
        w.AddToStorages("weapons", 30, EconomyFixture.StorePos);
        var smithy = w.AddBuilding("weaponsmith", new Vec2(70, 70), 0, complete: true).Id;
        w.GetState(smithy)!.StockLimit = 20;
        Assert.True(w.IsStockLimitReached(smithy));
        all[0].Soldier!.Gear[0].Condition = 0.4;
        Assert.True(Until(f, () => all[0].Soldier!.Gear[0].Condition == 1, 300));
        Assert.Equal(30, w.StockTotal("weapons"));
    }

    [Fact]
    public void ThoseAtAPostHaveNothingMended()
    {
        var (f, all, _, _) = Squad(1);
        all[0].Soldier!.Gear[0].Condition = 0.4;
        Assert.Single(GearRules.ToMend(f.World, "weapons"));
        all[0].Soldier!.OnDuty = true;
        Assert.Empty(GearRules.ToMend(f.World, "weapons"));
    }

    // ----- The field -----

    [Fact]
    public void ThingsOfTheFallenAreBroughtHomeOnceItIsQuiet()
    {
        var (f, all, _, _) = Squad(2, others: 2);
        var w = f.World;
        Place(all, new Vec2(75, 70));
        var raid = CombatTests.Spawn(f, "bandit", 1, new Vec2(150, 40));
        w.Die(all[0], "bandit", f.Sim.GameSeconds / w.Defs.Calendar.SecondsPerDay);
        var gear = Assert.Single(w.FieldGear);
        Assert.Equal(GearRules.Settings(w).Fallen, gear.Piece.Condition, 6);
        Assert.False(GearRules.FieldIsQuiet(w));
        f.Run(3);
        Assert.Null(gear.Taker);
        w.RemoveEnemy(raid.Members[0]);
        w.Raids.Clear();
        var gathered = Collect<GearGathered>(f);
        Assert.True(Until(f, () => gathered.Count > 0, 200));
        Assert.Empty(w.FieldGear);
        Assert.Single(w.WornGear);
    }

    [Fact]
    public void WhoeverIsInterruptedLaysTheThingDown()
    {
        var (f, _, _, _) = Squad(1, others: 1);
        var w = f.World;
        GearRules.Drop(w, new GearPiece { Item = "weapons", Condition = 0.5 }, new Vec2(75, 70), 0);
        var gear = w.FieldGear[0];
        Assert.True(Until(f, () => gear.Carried, 100));
        var bearer = w.GetSettler(new SettlerId(gear.Taker!.Value))!;
        Until(f, () => bearer.Position.DistanceTo(new Vec2(75, 70)) > 2, 20);
        w.AbortPlan(bearer);
        Assert.False(gear.Carried);
        Assert.Null(gear.Taker);
        Assert.Equal(bearer.Position, gear.Position);
    }

    [Fact]
    public void WhatNobodyFetchesRustsAway()
    {
        var f = new EconomyFixture(settlers: 0, wood: 0, stone: 0, forest: false);
        GearRules.Drop(f.World, new GearPiece { Item = "weapons" }, Field, -GearRules.Settings(f.World).FieldDays - 0.1);
        f.Run(1);
        Assert.Empty(f.World.FieldGear);
    }

    [Fact]
    public void SlainWarriorsLeaveSomeWornWeapons()
    {
        var (f, _, _, _) = Squad(1);
        var w = f.World;
        var raid = CombatTests.Spawn(f, "warrior", 40, Field);
        foreach (var id in raid.Members.ToList()) GearRules.DropOf(w, w.GetEnemy(id)!, chief: false, 0);
        Assert.InRange(w.FieldGear.Count, 10, 30);
        Assert.All(w.FieldGear, g => Assert.InRange(g.Piece.Condition, GearRules.Settings(w).TrophyFrom, GearRules.Settings(w).TrophyTo));
        w.FieldGear.Clear();
        GearRules.DropOf(w, w.GetEnemy(CombatTests.Spawn(f, "wolf", 1, Field).Members[0])!, chief: true, 0);
        Assert.Empty(w.FieldGear);
    }

    // ----- The banner -----

    [Fact]
    public void ABannerCostsClothAndHoldsTheSpirit()
    {
        var (f, all, squad, _) = Squad(3);
        var w = f.World;
        Place(all, Field);
        f.Sim.Enqueue(new RaiseBannerCommand(squad.Id));
        f.Run(0.1);
        Assert.False(squad.Banner); // no cloth
        var before = MoraleRules.Fear(w, all[2]);
        foreach (var (res, n) in BannerRules.Settings(w).Cost) w.AddToStorages(res, n, EconomyFixture.StorePos);
        f.Sim.Enqueue(new RaiseBannerCommand(squad.Id));
        f.Run(0.1);
        Assert.True(squad.Banner);
        Assert.NotEqual(MoraleRules.Commander(w, squad)!.Id.Value, squad.Bearer);
        Assert.All(BannerRules.Settings(w).Cost.Keys, res => Assert.Equal(0, w.StockTotal(res)));
        Place(all, Field);
        Assert.Equal(before * BannerRules.Settings(w).Holds, MoraleRules.Fear(w, all[2]), 6);
        Assert.Equal(w.AttackOf(all[2]), w.Defs.Military.Banner.Strike * AttackWithout(w, squad, all[2]), 6);
        Assert.Contains("прапор", GearText.Of(w, BannerRules.Bearer(w, squad)!));
    }

    [Fact]
    public void TheNearestPicksTheBannerUpAndWithNobodyNearItIsLost()
    {
        var (f, all, squad, _) = Squad(3);
        var w = f.World;
        Place(all, Field);
        (squad.Banner, squad.Bearer, squad.BannerAt) = (true, all[1].Id.Value, all[1].Position);
        w.AddToStorages("wood", 50, EconomyFixture.StorePos); // or they would leave at once
        var raid = CombatTests.Spawn(f, "warrior", 1, Field + new Vec2(12, 0));
        var (passed, lost) = (Collect<BannerPassed>(f), Collect<BannerLost>(f));
        w.Die(all[1], "warrior", 0);
        f.Run(1);
        Assert.Single(passed);
        Assert.True(squad.Banner);

        var bearer = BannerRules.Bearer(w, squad)!;
        var other = squad.Members.Select(w.GetSettler).First(s => s!.Id != bearer.Id)!;
        other.Position = other.PreviousPosition = new Vec2(60, 84);
        other.Soldier!.Spirit = 1;
        squad.BannerAt = bearer.Position;
        CombatTests.Spawn(f, "warrior", 2, bearer.Position + new Vec2(3, 0)); // the first may have run by now
        w.Die(bearer, "warrior", 0);
        GearSystemTick(f);
        Assert.False(squad.Banner);
        Assert.Single(lost);
        Assert.True(other.Soldier.Spirit < 0.9);
        Assert.NotEmpty(raid.Members);
    }

    private static double AttackWithout(GameWorld w, Squad squad, Settler s)
    {
        var bearer = squad.Bearer;
        squad.Bearer = null;
        var attack = w.AttackOf(s);
        squad.Bearer = bearer;
        return attack;
    }

    private static void GearSystemTick(EconomyFixture f) => f.Run(0.6);

    // ----- The duel -----

    private static (EconomyFixture F, List<Settler> Soldiers, Raid Raid, Duel Duel, List<DuelOver> Over) Called(int soldiers = 3)
    {
        var (f, all, squad, _) = Squad(soldiers);
        Place(all, Field);
        f.Sim.Enqueue(new SquadOrderCommand(squad.Id, OrderKind.Guard, Field));
        f.Run(0.1);
        var over = Collect<DuelOver>(f);
        // Not every leader is of that sort: try until one is.
        for (var i = 0; i < 20; i++)
        {
            var raid = CombatTests.Spawn(f, "bandit", 4, Field + new Vec2(25, 0));
            raid.DuelAsked = false;
            f.Run(0.1);
            if (raid.Duel is { } duel) return (f, all, raid, duel, over);
            foreach (var id in raid.Members.ToList()) f.World.RemoveEnemy(id);
            f.World.Raids.Clear();
        }
        throw new InvalidOperationException("no leader calls anybody out");
    }

    [Fact]
    public void WhileTheCallStandsNobodyStrikes()
    {
        var (f, all, raid, duel, over) = Called();
        Assert.Equal(MoraleRules.Commander(f.World, f.World.Squads.Values.First())!.Id.Value, duel.Champion);
        Assert.Contains("кличе на поєдинок", GearText.Call(f.World, duel));
        f.Run(20);
        Assert.Equal(DuelPhase.Offered, duel.Phase);
        Assert.All(raid.Members, id => Assert.Equal(f.World.EnemyMaxHp(f.World.GetEnemy(id)!), f.World.GetEnemy(id)!.Hp));
        Assert.All(all, s => Assert.Equal(1, s.Health));
        f.Run(DuelRules.Settings(f.World).AnswerSeconds);
        Assert.Equal(DuelPhase.Refused, Assert.Single(over).Outcome);
        f.Run(15);
        Assert.Contains(f.World.Enemies, e => e.Hp < f.World.EnemyMaxHp(e)); // now they fight
        Assert.Single(over);
    }

    [Fact]
    public void TheLeaderBeatenGoesAndHisBandLosesHeart()
    {
        var (f, all, raid, duel, over) = Called();
        var w = f.World;
        w.GetEnemy(duel.Chief)!.Hp *= 0.5;
        f.Sim.Enqueue(new AnswerDuelCommand(raid.Id, true));
        Assert.True(Until(f, () => over.Count > 0, 60));
        Assert.Equal(DuelPhase.Won, over[0].Outcome);
        Assert.All(all.Where(s => s.Id.Value != duel.Champion), s => Assert.Equal(1, s.Health));
        Assert.True(w.GetEnemy(duel.Chief) is null or { Leaving: true });
        Assert.All(raid.Members.Where(id => id != duel.Chief).Select(w.GetEnemy).OfType<Enemy>(), e => Assert.True(e.Leaving || e.Spirit < 0.7));
        Assert.Equal(1, w.GetSettler(new SettlerId(duel.Champion))!.Deeds.GetValueOrDefault("duel"));
    }

    [Fact]
    public void TheCommanderBeatenLivesAndTheSquadLosesHeart()
    {
        var (f, all, raid, duel, over) = Called();
        var champion = all.First(s => s.Id.Value == duel.Champion);
        champion.Health = DuelRules.Settings(f.World).HealthFrom + 0.01;
        f.World.GetEnemy(duel.Chief)!.Hp *= 5;
        f.Sim.Enqueue(new AnswerDuelCommand(raid.Id, true));
        Assert.True(Until(f, () => over.Count > 0, 100));
        Assert.Equal(DuelPhase.Lost, over[0].Outcome);
        Assert.True(champion.Health > 0);
        Assert.True(champion.Soldier!.Broken);
        Assert.All(all.Where(s => s.Id != champion.Id), s => Assert.True(s.Soldier!.Spirit < 1));
    }

    [Fact]
    public void AFightThatDoesNotEndIsADraw()
    {
        var (f, _, raid, duel, over) = Called();
        duel.Phase = DuelPhase.Fighting;
        duel.Left = 0.05;
        f.Run(0.2);
        Assert.Equal(DuelPhase.Drawn, Assert.Single(over).Outcome);
        Assert.Contains(raid.Members, id => id == duel.Chief);
    }

    [Fact]
    public void WolvesAndSmallBandsCallNobody()
    {
        var (f, all, _, _) = Squad(3);
        Place(all, Field);
        foreach (var (enemy, count) in new[] { ("wolf", 5), ("bandit", 2), ("troll", 3) })
        {
            var raid = CombatTests.Spawn(f, enemy, count, Field + new Vec2(25, 0));
            raid.DuelAsked = false;
            f.Run(0.1);
            Assert.False(raid.DuelAsked);
        }
    }

    // ----- Saves -----

    [Fact]
    public void AllOfItIsSaved()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, seed: 42);
        var w = sim.World;
        var barracks = w.AddBuilding("barracks", w.Map.StartPosition + new Vec2(20, 0), 0, complete: true).Id;
        w.AddToStorages("weapons", 1, w.Map.StartPosition);
        sim.Enqueue(new TrainSoldierCommand(barracks, "infantry"));
        sim.StepOnce();
        sim.StepOnce();
        var s = w.Settlers.Single(x => x.IsSoldier);
        s.Soldier!.Gear[0].Condition = 0.42;
        var squad = w.Squads.Values.Single();
        (squad.Banner, squad.Bearer, squad.BannerAt) = (true, s.Id.Value, s.Position);
        w.WornGear.Add(new GearPiece { Item = "armor", Condition = 0.3 });
        GearRules.Drop(w, new GearPiece { Item = "spears", Condition = 0.2 }, w.Map.StartPosition, 1);
        var raid = new Raid(w.NextRaidId++, "bandits", "bandit", w.Map.StartPosition, 0) { DuelAsked = true, Duel = new Duel { Squad = squad.Id, Champion = s.Id.Value, Chief = 5, Left = 12 } };
        w.Raids.Add(raid);

        var again = Snapshot.Restore(TestData.Defs, Snapshot.Capture(sim)).World;
        Assert.Equal(0.42, again.GetSettler(s.Id)!.Soldier!.Gear.Single().Condition);
        Assert.Equal((true, (int?)s.Id.Value), (again.Squads[squad.Id].Banner, again.Squads[squad.Id].Bearer));
        Assert.Equal(w.WornGear, again.WornGear);
        Assert.Equal(w.FieldGear, again.FieldGear);
        Assert.NotSame(w.FieldGear[0].Piece, again.FieldGear[0].Piece);
        Assert.Equal(raid.Duel, again.Raids.Single().Duel);
        Assert.Equal(w.NextFieldGearId, again.NextFieldGearId);
    }

    [Fact]
    public void AWorkshopIsAdvisedWhenThingsAreWorn()
    {
        var (f, all, _, _) = Squad(2);
        Assert.DoesNotContain(Advisor.All(f.World), a => a.Id == "worn");
        foreach (var s in all) s.Soldier!.Gear[0].Condition = 0.2;
        Assert.Equal("weaponsmith", Advisor.All(f.World).Single(a => a.Id == "worn").Building);
    }
}
