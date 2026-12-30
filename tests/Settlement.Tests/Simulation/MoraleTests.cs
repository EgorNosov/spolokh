using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The spirit of fighters (stage С7, К1).</summary>
public class MoraleTests
{
    private static readonly Vec2 Field = new(100, 40);

    private static (EconomyFixture F, List<Settler> Soldiers, Squad Squad) Squad(int count, string unit = "militia")
    {
        var f = new EconomyFixture(settlers: count, wood: 0, stone: 0, forest: false);
        f.Sim.World.ThreatsEnabled = false;
        var barracks = f.World.AddBuilding("barracks", new Vec2(60, 84), 0, complete: true).Id;
        foreach (var (item, n) in f.World.Defs.Unit(unit).Equipment) f.World.AddToStorages(item, n * count, EconomyFixture.StorePos);
        for (var i = 0; i < count; i++) f.Sim.Enqueue(new TrainSoldierCommand(barracks, unit));
        f.Run(0.1);
        var soldiers = f.World.Settlers.Where(s => s.IsSoldier).ToList();
        Assert.Equal(count, soldiers.Count);
        return (f, soldiers, f.World.Squads.Values.First());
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

    [Fact]
    public void ABlowAndADeathNearbyTakeSpirit()
    {
        var (f, all, _) = Squad(3);
        Place(all, Field);
        f.World.HurtSettler(all[0], 10, "bandit");
        Assert.InRange(all[0].Soldier!.Spirit, 0.5, 0.95);
        Assert.Equal(1, all[1].Soldier!.Spirit);

        all[2].Position = Field + new Vec2(60, 0); // sees nothing of it
        f.World.Die(all[0], "bandit", 0);
        Assert.True(all[1].Soldier!.Spirit < 0.9);
        Assert.Equal(1, all[2].Soldier!.Spirit);
    }

    [Fact]
    public void WhoeverBreaksRunsToTheBarracksAndHeedsNoOrderUntilCalm()
    {
        var (f, all, squad) = Squad(1);
        var s = all[0];
        var routs = Collect<SquadRouted>(f);
        Place(all, Field);
        var raid = CombatTests.Spawn(f, "troll", 1, Field + new Vec2(12, 0));
        s.Soldier!.Spirit = 0.1;
        f.Run(1);
        Assert.True(s.Soldier.Broken);
        Assert.Equal(SettlerActivity.Fleeing, s.Activity);
        Assert.Contains("наказів не слухає", MoraleText.Of(f.World, s));
        Assert.Contains("втекли: 1", MoraleText.Of(f.World, squad));

        f.World.RemoveEnemy(raid.Members[0]);
        f.Sim.Enqueue(new SquadOrderCommand(squad.Id, OrderKind.Move, new Vec2(110, 20)));
        var home = f.World.AccessPoint(squad.Home)!.Value;
        f.RunUntil(() => s.Hiding, 120);
        Assert.True(s.Position.DistanceTo(home) < 4); // inside the barracks
        Assert.Equal(OrderKind.Move, squad.Order.Kind); // the order waits
        f.RunUntil(() => !s.Soldier.Broken, 600);
        Assert.False(s.Hiding);
        Assert.True(s.Soldier.Spirit >= f.World.Defs.Military.Morale.RalliesAt);
        Assert.Equal([true, false], routs.Select(r => r.Running));
        Assert.Contains(f.World.EventLog, e => e.EventId == "rout" && e.Bad);
        f.RunUntil(() => squad.Order.Kind == OrderKind.Guard, 200); // and is carried out now
    }

    [Fact]
    public void StrongerEnemiesWearTheSpiritDownAndAWallOrACommanderHolds()
    {
        double After(bool wall)
        {
            var (f, all, squad) = Squad(1);
            Place(all, Field);
            if (wall) f.World.AddBuilding("watchtower", Field + new Vec2(-4, 0), 0, complete: true);
            squad.Order = new SquadOrder(OrderKind.Hold) { Point = Field };
            CombatTests.Spawn(f, "troll", 2, Field + new Vec2(14, 0));
            Assert.Equal(f.World.Defs.Military.Morale.OddsMost, MoraleRules.Odds(f.World, Field));
            f.Run(1);
            return all[0].Soldier!.Spirit;
        }
        var (open, walled) = (After(false), After(true));
        Assert.True(open < 1);
        Assert.True(walled > open && walled < 1, $"{walled} {open}");

        var (g, _, two) = Squad(2);
        var pair = two.Members.Select(g.World.GetSettler).OfType<Settler>().ToList(); // the first of equals leads
        Place(pair, Field);
        var fear = MoraleRules.Fear(g.World, pair[1]);
        Assert.True(MoraleRules.HasCommander(g.World, pair[1]));
        Assert.False(MoraleRules.HasCommander(g.World, pair[0]));
        Assert.True(fear < MoraleRules.Fear(g.World, pair[0]));
        pair[0].Position = Field + new Vec2(60, 0);
        Assert.True(MoraleRules.Fear(g.World, pair[1]) > fear);
    }

    [Fact]
    public void TheMostSeasonedLeadsAndTheFallOfTheCommanderIsWorse()
    {
        double AfterDeathOf(int who)
        {
            var (f, all, squad) = Squad(3);
            Place(all, Field);
            all[1].Deeds["fight"] = 2;
            Assert.Equal(all[1], MoraleRules.Commander(f.World, squad));
            all[2].Deeds["fight"] = 1; // steps up later
            f.World.Die(all[who], "troll", 0);
            Assert.Equal(who == 1 ? all[2] : all[1], MoraleRules.Commander(f.World, squad));
            return all[2].Soldier!.Spirit;
        }
        Assert.True(AfterDeathOf(1) < AfterDeathOf(0));
    }

    [Fact]
    public void HungerSleepAndWoundsLowerTheMostSpirit()
    {
        var (f, all, _) = Squad(1);
        var (w, s) = (f.World, all[0]);
        var rules = w.Defs.Military.Morale;
        Assert.Equal(1, MoraleRules.Ceiling(w, s));
        s.Needs[w.Defs.NeedIndex("food")] = 0;
        Assert.Equal(1 - rules.Hungry, MoraleRules.Ceiling(w, s), 6);
        s.Rest = 0;
        Assert.Equal(1 - rules.Hungry - rules.Tired, MoraleRules.Ceiling(w, s), 6);
        Assert.Contains("голод", MoraleText.Of(w, s));
        Assert.Contains("утома", MoraleText.Of(w, s));
    }

    [Fact]
    public void NobodyIsAfraidInATower()
    {
        var (f, all, _) = Squad(1);
        var tower = f.World.AddBuilding("watchtower", Field, 0, complete: true).Id;
        all[0].Soldier!.GarrisonedIn = tower;
        MoraleRules.Scare(f.World, all[0], 1);
        Assert.Equal(1, all[0].Soldier!.Spirit);
    }

    [Fact]
    public void EnemiesRunOneByOneButATrollNever()
    {
        var (f, all, _) = Squad(2, "infantry");
        Place(all, Field);
        var broke = Collect<EnemyBroke>(f);
        var raid = CombatTests.Spawn(f, "warrior", 3, Field + new Vec2(10, 0));
        var second = f.World.GetEnemy(raid.Members[1])!;
        second.Spirit = 0.1;
        f.Run(1);
        Assert.Equal(second.Id, Assert.Single(broke).Enemy);
        Assert.True(second.Leaving);
        Assert.Equal(RaidPhase.Attacking, raid.Phase);
        Assert.False(f.World.GetEnemy(raid.Members[0])!.Leaving);

        var troll = f.World.GetEnemy(CombatTests.Spawn(f, "troll", 1, Field + new Vec2(-10, 0)).Members[0])!;
        MoraleRules.Scare(f.World, troll, 5);
        Assert.Equal(1, troll.Spirit);
    }

    [Fact]
    public void RaidersLetThoseWhoRunGoAndABeatenSquadLives()
    {
        var (f, all, _) = Squad(4);
        f.World.AddToStorages("wood", 100, EconomyFixture.StorePos);
        var ended = Collect<RaidEnded>(f);
        CombatTests.Spawn(f, "warrior", 5, new Vec2(100, 60));
        f.RunUntil(() => ended.Count > 0, 400);
        Assert.InRange(f.World.SettlerCount, 1, 3); // the lost battle cost lives, not everybody
        Assert.True(ended[0].Stolen.GetValueOrDefault("wood") > 0);
        f.RunUntil(() => f.World.Settlers.All(s => !s.Soldier!.Broken && !s.Hiding), 600);
    }

    [Fact]
    public void TheFallOfTheChiefShakesTheBandAndCheersOurs()
    {
        var (f, all, _) = Squad(1);
        Place(all, Field);
        all[0].Soldier!.Spirit = 0.5;
        var raid = CombatTests.Spawn(f, "bandit", 3, Field + new Vec2(5, 0));
        var chief = f.World.GetEnemy(raid.Members[0])!;
        MoraleRules.Lost(f.World, chief, raid, f.World.Defs.Military.Morale.Fallen);
        Assert.Equal(0.5 + f.World.Defs.Military.Morale.Cheer, all[0].Soldier!.Spirit, 6);
        Assert.All(raid.Members.Skip(1), id => Assert.True(f.World.GetEnemy(id)!.Spirit < 0.8));
    }

    [Fact]
    public void SpiritIsSavedAndOldSavesAreInGoodHeart()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(TestData.Defs, seed: 42);
        var w = sim.World;
        var s = w.Settlers.First(x => !FamilyRules.IsChild(w, x));
        var squad = new Squad(1, "a", w.Buildings.First().Id);
        w.Squads.Add(1, squad);
        squad.Members.Add(s.Id);
        s.Soldier = new SoldierInfo("militia", 1) { Spirit = 0.3, Broken = true };
        squad.Routed = true;
        var raid = w.StartRaid("bandits", "bandit", s.Position, 1, 0);
        w.GetEnemy(raid.Members[0])!.Spirit = 0.6;
        var file = SaveFile.Write(sim);
        var again = SaveFile.Load(TestData.Defs, file).World;
        var kept = again.GetSettler(s.Id)!.Soldier!;
        Assert.Equal((0.3, true), (kept.Spirit, kept.Broken));
        Assert.True(again.Squads[squad.Id].Routed);
        Assert.Equal(0.6, again.GetEnemy(raid.Members[0])!.Spirit);

        var old = SaveFile.Load(TestData.Defs, SnowAndIceTests.Downgrade(file, 45, model =>
        {
            foreach (var p in model["Settlers"]!.AsArray())
                if (p!["Soldier"] is System.Text.Json.Nodes.JsonObject q) { q.Remove("Spirit"); q.Remove("Broken"); }
            foreach (var e in model["Enemies"]!.AsArray()) e!.AsObject().Remove("Spirit");
            foreach (var q in model["Squads"]!.AsArray()) q!.AsObject().Remove("Routed");
        })).World;
        Assert.Equal((1.0, false), (old.GetSettler(s.Id)!.Soldier!.Spirit, old.GetSettler(s.Id)!.Soldier!.Broken));
        Assert.Equal(1, old.Enemies.Single().Spirit);
    }
}
