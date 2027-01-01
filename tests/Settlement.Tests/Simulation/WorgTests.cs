using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Systems;
using Settlement.Simulation.World;
using Settlement.Simulation.Worgs;

namespace Settlement.Tests.Simulation;

/// <summary>A settlement of orcs (stage "New troops", Д7): its great wolves, their riders, their hunger, and what the neighbours think of it.</summary>
public class WorgTests
{
    private static readonly DefDatabase D = TestData.Defs;

    private static GameSimulation Orcs(ulong seed = 777, DefDatabase? defs = null)
    {
        var sim = new GameSimulation(defs ?? D, seed, race: "orc");
        sim.World.ThreatsEnabled = false;
        return sim;
    }

    private static void Days(GameSimulation sim, double days)
    {
        var ticks = (int)(days * D.Calendar.SecondsPerDay / sim.Clock.TickDuration);
        for (var i = 0; i < ticks; i++) sim.StepOnce();
    }

    /// <summary>One morning after another for the wolves alone.</summary>
    private static void NoMeat(GameWorld w)
    {
        foreach (var r in D.Worgs.Food) w.TakeFromStorages(r, 10_000, w.Map.StartPosition);
    }

    private static Worg Grown(GameWorld w, Vec2 at, BuildingId? kennel = null) => WorgRules.Add(w, Sex.Male, w.Day - 100, 1, at, kennel);

    [Fact]
    public void OrcsBeginWithAPairAndAKennelNobodyElseDoes()
    {
        foreach (var seed in new ulong[] { 1, 7, 42, 777, 1234 })
        {
            var w = new GameSimulation(D, seed, race: "orc").World;
            var kennel = Assert.Single(WorgRules.Kennels(w));
            Assert.Equal([Sex.Male, Sex.Female], WorgRules.All(w).Select(x => x.Sex));
            Assert.All(WorgRules.All(w), x => Assert.True(WorgRules.Obeys(w, x) && x.Kennel == kennel.Id));
            Assert.True(WorgRules.DaysOfFood(w) >= 8, $"seed {seed}");
        }
        var people = new GameSimulation(D, 777, race: "human").World;
        Assert.Empty(people.Worgs.All);
        Assert.Empty(WorgRules.Kennels(people));
        Assert.Equal(PlacementError.NotAvailable, people.CheckBuildingPlacement("kennel", people.Map.StartPosition + new Vec2(20, 20), 0));
    }

    [Fact]
    public void TheyEatEveryDayAndACubIsTamedByItsKeeper()
    {
        var sim = Orcs();
        var w = sim.World;
        var kennel = WorgRules.Kennels(w).First();
        var cub = WorgRules.Add(w, Sex.Male, w.Day, 0, kennel.Position, kennel.Id);
        var had = WorgRules.Stock(w);
        Days(sim, 1.3);
        Assert.True(had - WorgRules.Stock(w) is >= 2 and <= 8, $"{had} -> {WorgRules.Stock(w)}");
        Assert.All(WorgRules.All(w), x => Assert.Equal(0, x.Hungry));
        w.AddToStorages("smoked", 200, w.Map.StartPosition);
        Days(sim, 4);
        Assert.True(WorgRules.HasKeeper(w, kennel.Id));
        Assert.InRange(cub.Tame, 0.1, 0.9);
        Assert.False(WorgRules.Obeys(w, cub));
    }

    [Fact]
    public void PeopleLeaveThemTheLastMeatUnlessTheyStarve()
    {
        var w = Orcs().World;
        NoMeat(w);
        w.AddToStorages("meat", WorgRules.Kept(w), w.Map.StartPosition);
        Assert.True(WorgRules.IsKept(w, "meat", starving: false));
        Assert.False(WorgRules.IsKept(w, "meat", starving: true));
        Assert.False(WorgRules.IsKept(w, "bread", starving: false));
        w.AddToStorages("fish", 1, w.Map.StartPosition);
        Assert.False(WorgRules.IsKept(w, "meat", starving: false));
        Assert.False(WorgRules.IsKept(new GameSimulation(D, 777, race: "human").World, "meat", starving: false));
    }

    [Fact]
    public void WithoutMeatTheyWhineThenKillCattleThenBiteThenLeave()
    {
        var sim = Orcs();
        var w = sim.World;
        foreach (var a in w.Livestock.Animals.Values.ToList()) w.Livestock.Animals.Remove(a.Id);
        var health = w.Settlers.Sum(s => s.Health);
        for (var i = 0; i < 26 && w.Worgs.All.Count > 0; i++) { NoMeat(w); Days(sim, 0.25); }
        Assert.Contains(w.EventLog, e => e.Text.Contains("скиглить"));
        Assert.Contains(w.EventLog, e => e.Text.Contains("покусав"));
        for (var i = 0; i < 12 && w.Worgs.All.Count > 0; i++) { NoMeat(w); Days(sim, 0.25); }
        Assert.Empty(w.Worgs.All);
        Assert.Contains(w.EventLog, e => e.Text.Contains("утік до лісу"));
        _ = health;
    }

    [Fact]
    public void AHungryOneTakesASheepBeforeAPerson()
    {
        var sim = Orcs();
        var w = sim.World;
        var wolf = WorgRules.All(w).First();
        WorgRules.Remove(w, WorgRules.All(w).Last());
        var sheep = LivestockSystem.Create(w, D.Animal("sheep"), Sex.Female, w.Day - 30, wolf.Position + new Vec2(3, 0));
        w.Livestock.Animals[sheep.Id] = sheep;
        wolf.Hungry = D.Worgs.Kills - 1;
        w.Worgs.Day = w.Day - 1;
        NoMeat(w);
        for (var i = 0; i < 600 && w.Livestock.Animals.ContainsKey(sheep.Id); i++) sim.StepOnce();
        Assert.False(w.Livestock.Animals.ContainsKey(sheep.Id));
        Assert.Equal(0, wolf.Hungry);
        Assert.Contains(w.EventLog, e => e.Text.Contains("лютововк"));
    }

    [Fact]
    public void AWellFedPairHasCubsAndStopsWhenTheKennelIsFull()
    {
        var sim = Orcs();
        var w = sim.World;
        for (var i = 0; i < D.Worgs.BreedDays * 2 + 6; i++) { w.AddToStorages("smoked", 40, w.Map.StartPosition); Days(sim, 1); }
        Assert.Equal(D.Building("kennel").Kennel, w.Worgs.All.Count);
    }

    [Fact]
    public void ARiderNeedsATamedWolfAndStrikesHarderInTheSaddle()
    {
        var sim = Orcs();
        var w = sim.World;
        var at = w.Map.StartPosition;
        BuildingId? barracks = null;
        for (var i = 0; i < 400 && barracks is null; i++)
        {
            var p = at + new Vec2(Math.Cos(i * 0.7), Math.Sin(i * 0.7)) * (14 + i * 0.1);
            if (w.CheckBuildingPlacement("barracks", p, 0) == PlacementError.None) barracks = w.AddBuilding("barracks", p, 0, complete: true).Id;
        }
        w.AddToStorages("weapons", 5, at);
        var train = new TrainSoldierCommand(barracks!.Value, "worgrider");
        sim.Enqueue(train);
        sim.Enqueue(train);
        sim.Enqueue(train);
        sim.StepOnce();
        Assert.Equal(2, w.Settlers.Count(s => s.Soldier?.Unit == "worgrider")); // two wolves, two riders
        var rider = w.Settlers.First(s => s.IsSoldier);
        var wolf = WorgRules.Of(w, rider)!;
        Assert.False(rider.Soldier!.Mounted);
        var onFoot = w.AttackOf(rider);
        foreach (var squad in w.Squads.Values.ToList()) sim.Enqueue(new SquadOrderCommand(squad.Id, Settlement.Simulation.Military.OrderKind.Hold));
        for (var i = 0; i < 1500 && !rider.Soldier.Mounted; i++) sim.StepOnce();
        Assert.True(rider.Soldier.Mounted, $"{rider.Position} {wolf.Position} {wolf.Activity} {rider.Soldier.OnDuty} {WorgRules.Obeys(w, wolf)} {wolf.Rider} {wolf.Path?.Count} {wolf.PathIndex} {w.Nav.RegionOf(wolf.Position)} {w.Nav.RegionOf(rider.Position)}");
        Assert.True(w.AttackOf(rider) > onFoot * 1.2);
        Assert.Equal(rider.Position, wolf.Position);

        // Saved in the saddle, loaded in the saddle, and both go on alike.
        var again = SaveFile.Load(D, SaveFile.Write(sim, "t"));
        Assert.True(again.World.GetSettler(rider.Id)!.Soldier!.Mounted);
        for (var i = 0; i < 300; i++) { sim.StepOnce(); again.StepOnce(); }
        Assert.Equal(sim.World.Worgs.All.Values.Select(x => x.Position), again.World.Worgs.All.Values.Select(x => x.Position));

        // The wolf is gone: he walks, and gets another when there is one.
        WorgRules.Remove(w, wolf);
        Assert.False(rider.Soldier.Mounted);
        var other = Grown(w, at);
        Days(sim, 1.05);
        Assert.Contains(w.Worgs.All.Values, x => x.Rider == rider.Id.Value);
        _ = other;
    }

    private static BuildingId Place(GameWorld w, string def, double from)
    {
        for (var i = 0; i < 600; i++)
        {
            var p = w.Map.StartPosition + new Vec2(Math.Cos(i * 0.7), Math.Sin(i * 0.7)) * (from + i * 0.1);
            if (w.CheckBuildingPlacement(def, p, 0) == PlacementError.None) return w.AddBuilding(def, p, 0, complete: true).Id;
        }
        throw new InvalidOperationException("no room for " + def);
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(2, false)]
    public void ItMournsARiderItCarriedForLongThenComesBack(int bond, bool mourns)
    {
        var sim = Orcs(defs: TestData.With(s => s with { Worgs = s.Worgs with { FallsWithRider = 0 } }));
        var w = sim.World;
        var barracks = Place(w, "barracks", 14);
        w.AddToStorages("weapons", 5, w.Map.StartPosition);
        sim.Enqueue(new TrainSoldierCommand(barracks, "worgrider"));
        sim.StepOnce();
        var rider = w.Settlers.Single(s => s.IsSoldier);
        var wolf = WorgRules.Of(w, rider)!;
        wolf.Bond = bond;
        w.HurtSettler(rider, 1e6, "bandit");
        for (var i = 0; i < 30; i++) sim.StepOnce();
        Assert.Null(w.GetSettler(rider.Id));
        Assert.Equal(mourns, wolf.Mourned == rider.Id.Value);
        Assert.Equal(!mourns, WorgRules.Obeys(w, wolf));
        Assert.Equal(0, wolf.Bond);
        if (!mourns) return;
        for (var i = 0; i < 1200 && WorgRules.Resting(w, rider.Id.Value) is { } at && wolf.Position.DistanceTo(at) > 3; i++) sim.StepOnce();
        Assert.True(wolf.Position.DistanceTo(WorgRules.Resting(w, rider.Id.Value)!.Value) <= 3);
        var again = SaveFile.Load(w.Defs, SaveFile.Write(sim, "t"));
        Assert.Equal(wolf.Mourned, again.World.Worgs.All[wolf.Id].Mourned);
        w.AddToStorages("smoked", 40, w.Map.StartPosition);
        Days(sim, D.Worgs.Bond.Mourns + 0.1);
        Assert.Null(wolf.Mourned);
    }

    [Fact]
    public void AHunterTakesOneAlongBringsMoreAndItSleepsThroughTheNight()
    {
        int Hunted(bool along)
        {
            var sim = Orcs();
            var w = sim.World;
            w.AddToStorages("smoked", 60, w.Map.StartPosition);
            var lodge = Place(w, "hunter", 20);
            sim.Enqueue(new SetWolfHuntCommand(lodge, along));
            var slept = false;
            for (var day = 0; day < 4; day++)
            {
                Days(sim, 0.5);
                foreach (var x in WorgRules.All(w).Where(x => x.HuntedDay >= 0))
                {
                    slept = true;
                    w.Night = true;
                    Assert.False(WorgRules.Obeys(w, x));
                    w.Night = false;
                }
                Days(sim, 0.5);
            }
            Assert.Equal(along, slept);
            return w.Stats.TotalProduced("meat");
        }
        var (alone, with) = (Hunted(false), Hunted(true));
        Assert.True(alone > 0 && with > alone * 1.15, $"{alone} {with}");
        var people = new GameSimulation(D, 777, race: "human").World;
        Assert.False(WorgRules.MayHunt(people, D.Building("hunter")));
    }

    [Fact]
    public void FedTheySingAndStrangersWaitForTheMorning()
    {
        var sim = Orcs();
        var w = sim.World;
        w.Night = true;
        Assert.True(WorgRules.Sings(w));
        Assert.True(WorgRules.KeepsOut(w, "lypova"));
        Assert.False(WorgRules.KeepsOut(w, "orda"));
        Assert.False(WorgRules.KeepsOut(w, null));
        var s = w.Settlers.First();
        var calm = SleepRules.Quality(w, s, 0);
        WorgRules.All(w).First().Hungry = 1;
        Assert.False(WorgRules.Sings(w));
        Assert.Equal(calm, SleepRules.Quality(w, s, 0) * D.Worgs.Song.Sleep, 9);
        w.Night = false;
        Assert.False(WorgRules.Sings(w));
    }

    [Fact]
    public void PeopleTrainNoRiders()
    {
        var w = new GameSimulation(D, 777, race: "human").World;
        Assert.False(WorgRules.Keeps(w));
        Assert.Null(WorgRules.Free(w));
    }

    [Fact]
    public void ALooseOneFightsWhoComesToTheKennel()
    {
        var sim = Orcs();
        var w = sim.World;
        var wolf = WorgRules.All(w).First();
        var raid = w.StartRaid("raid", "bandit", wolf.Position + new Vec2(4, 0), 1, 0);
        var foe = w.GetEnemy(raid.Members[0])!;
        var hp = foe.Hp;
        for (var i = 0; i < 200 && w.GetEnemy(foe.Id) is { } e && e.Hp >= hp; i++) sim.StepOnce();
        Assert.True(w.GetEnemy(foe.Id) is not { } left || left.Hp < hp);
    }

    [Fact]
    public void TheNeighboursAreColdUntilTheyTrustAndTheHordeIsKin()
    {
        var people = new GameSimulation(D, 777, race: "human").World;
        var w = Orcs().World;
        foreach (var f in w.Diplomacy.Factions)
        {
            var usual = people.Diplomacy.Get(f.Id)!.Attitude;
            if (DiplomacyRules.Def(w, f).Brigands) { Assert.Equal(usual, f.Attitude, 3); continue; }
            if (f.Id == "orda")
            {
                Assert.True(f.Attitude >= 30 && DiplomacyRules.IsKindred(w, f) && DiplomacyRules.Trusts(w, f));
                continue;
            }
            Assert.Equal(usual - 20, f.Attitude, 3);
            Assert.False(DiplomacyRules.Trusts(w, f));
            Assert.True(DiplomacyRules.Markup(w, f.Id) > DiplomacyRules.Markup(people, f.Id));
            f.Attitude = 40;
            Assert.True(DiplomacyRules.Warm(w, f));
            Assert.True(DiplomacyRules.Trusts(w, f));
            f.Attitude = -10; // it does not forget
            Assert.True(DiplomacyRules.Trusts(w, f));
        }
        Assert.All(people.Diplomacy.Factions, f => Assert.True(DiplomacyRules.Trusts(people, f)));
    }

    [Fact]
    public void AnEmbassyBringsACubFromTheHorde()
    {
        var w = Orcs().World;
        var horde = w.Diplomacy.Get("orda")!;
        Assert.True(DealRules.Offers(w, horde, EmbassyPurpose.Cub));
        Assert.Equal(D.Worgs.CubPrice, DealRules.Price(w, EmbassyPurpose.Cub, null, 0));
        Assert.False(DealRules.Offers(new GameSimulation(D, 777, race: "human").World, horde, EmbassyPurpose.Cub));
        var cub = WorgRules.Bring(w, WorgRules.Wanted(w))!;
        Assert.False(WorgRules.IsGrown(w, cub));
        while (WorgRules.Bring(w, Sex.Male) is not null) { }
        Assert.Equal(D.Building("kennel").Kennel, w.Worgs.All.Count);
    }

    [Fact]
    public void TheHordeDoesNotLeaveAFriendWithoutWolves()
    {
        var sim = Orcs();
        var w = sim.World;
        foreach (var x in w.Worgs.All.Values.ToList()) WorgRules.Remove(w, x);
        Days(sim, 1.05);
        Assert.Equal(2, w.Worgs.All.Count);
        foreach (var x in w.Worgs.All.Values.ToList()) WorgRules.Remove(w, x);
        Days(sim, 1.05);
        Assert.Empty(w.Worgs.All); // once a year
    }

    [Fact]
    public void WrongDataIsRefused()
    {
        Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Worgs = s.Worgs with { Kills = 1 } }));
        Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Worgs = s.Worgs with { Enemy = "nobody" } }));
        Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Diplomacy = s.Diplomacy with { Prejudices = [new PrejudiceDef { Race = "nobody" }] } }));
    }
}
