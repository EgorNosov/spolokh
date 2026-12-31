using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Who fights for the factions (stage "New troops", Д2): what a band is made of, its leader, those who shoot and those who burn.</summary>
public class TroopTests
{
    private static EconomyFixture Quiet(int settlers = 0) => new(settlers: settlers, forest: false, defs: TestData.With(s => s with
    {
        Diplomacy = s.Diplomacy with { RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0 },
    }));

    private static Raid Band(EconomyFixture f, string faction, Vec2 at, params string[] kinds) =>
        f.World.StartRaid(LogEntry.War + faction, "warrior", at, kinds, f.Sim.GameSeconds, faction, led: kinds.Length >= 3);

    [Fact]
    public void ABandIsMadeOfTheKindsOfItsFactionAndWorthWhatWasSent()
    {
        var w = Quiet().World;
        foreach (var f in w.Defs.Factions.Where(f => f.Troops is not null))
            for (var n = 1; n <= 12; n++)
            {
                var band = TroopRules.Muster(w, f.Id, n);
                Assert.All(band, k => Assert.Contains(f.Troops!.Kinds, x => x.Unit == k));
                Assert.InRange(band.Sum(k => TroopRules.Worth(w, k)), n - 1.2, n + 1.2);
                Assert.Equal(band, TroopRules.Muster(w, f.Id, n));
                if (TroopRules.LedBy(w, f.Id, band.Count) is { } leader) Assert.Equal(leader.Unit, band[0]);
                if (n >= 8) Assert.All(f.Troops!.Kinds, k => Assert.Contains(k.Unit, band));
            }
        // Knights are worth more, so fewer men come.
        Assert.True(TroopRules.Muster(w, "chornogor", 10).Count < 10);
        Assert.Equal(["wolfrider", "ravager"], TroopRules.Muster(w, "orda", 3));
        // Whoever shoots goes last.
        var forest = TroopRules.Muster(w, "lisovyky", 8);
        Assert.Equal(forest.OrderBy(k => k == "bowman"), forest);
    }

    [Fact]
    public void TheLeaderIsStrongerAndIsCalledAsItsFactionCallsHim()
    {
        var f = Quiet();
        var w = f.World;
        var raid = Band(f, "chornogor", new(100, 60), "knight", "knight", "warrior");
        var (leader, knight) = (w.GetEnemy(raid.Members[0])!, w.GetEnemy(raid.Members[1])!);
        var by = w.Defs.Diplomacy.BandLeader;
        Assert.Equal(w.EnemyMaxHp(knight) * by.Hp, leader.Hp, 6);
        Assert.Equal(w.EnemyAttack(knight) * by.Attack, w.EnemyAttack(leader), 6);
        Assert.Equal(w.EnemyDefense(knight) + by.Armour, w.EnemyDefense(leader), 6);
        Assert.Equal(raid.Members.Sum(id => w.GetEnemy(id)!.Hp), raid.InitialHp, 6);
        var look = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), TestData.Defs);
        Assert.Equal("Сотник", EnemyLooks.NameOf(look, w, leader));
        Assert.Equal("Лицар", EnemyLooks.NameOf(look, w, knight));
        Assert.Equal("Воїн, лицарі (2), веде сотник.", TroopRules.Band(w, raid));
        // A band of robbers without a faction behind it has a leader only in name.
        var robbers = w.StartRaid("bandits", "bandit", new(100, 40), 4, 0);
        Assert.Equal(w.EnemyMaxHp(w.GetEnemy(robbers.Members[1])!), w.GetEnemy(robbers.Members[0])!.Hp, 6);
        Assert.Equal("Отаман", EnemyLooks.NameOf(look, w, w.GetEnemy(robbers.Members[0])!));
    }

    [Fact]
    public void AKilledKnightCostsItsFactionMore()
    {
        var f = Quiet();
        var w = f.World;
        var chornogor = w.Diplomacy.Get("chornogor")!;
        var raid = Band(f, "chornogor", new(100, 60), "warrior", "knight");
        var before = chornogor.Strength;
        var c = new Settlement.Simulation.Systems.SimContext(w, f.Sim.Events, 0, 0.1);
        Settlement.Simulation.Systems.EnemyDeaths.Kill(c, w.GetEnemy(raid.Members[0])!);
        var one = before - chornogor.Strength;
        Settlement.Simulation.Systems.EnemyDeaths.Kill(c, w.GetEnemy(raid.Members[1])!);
        Assert.Equal(w.Defs.Diplomacy.StrengthPerKill, one, 6);
        Assert.Equal(one * TroopRules.Worth(w, "knight"), before - one - chornogor.Strength, 6);
    }

    [Fact]
    public void ArchersShootFromAfarAndNobodyStrikesBackAcrossTheField()
    {
        var f = Quiet(settlers: 1);
        var w = f.World;
        var s = w.Settlers.Single();
        var arrows = 0;
        f.Sim.Events.Subscribe<ArrowShot>(_ => arrows++);
        var raid = Band(f, "lisovyky", s.Position + new Vec2(12, 0), "bowman");
        var e = w.GetEnemy(raid.Members[0])!;
        var at = e.Position;
        f.Run(0.5);
        Assert.True(arrows > 0);
        Assert.True(s.Health < 1);
        Assert.Equal(at, e.Position);
        Assert.Equal(w.EnemyMaxHp(e), e.Hp, 6);
    }

    [Fact]
    public void ArchersShootOverAWallButSwordsmenMustBreakIt()
    {
        foreach (var (kind, hurt) in new[] { ("bowman", true), ("warrior", false) })
        {
            var f = Quiet(settlers: 1);
            var w = f.World;
            var s = w.Settlers.Single();
            for (var x = -4; x <= 4; x++)
            for (var y = -4; y <= 4; y++)
                if (Math.Max(Math.Abs(x), Math.Abs(y)) == 4) w.AddBuilding("palisade", new(60 + x * 2 + 1, 80 + y * 2 + 1), 0, complete: true);
            s.Position = s.PreviousPosition = new(61, 81);
            var raid = Band(f, "lisovyky", new(61, 93), kind);
            Assert.NotEqual(w.EnemyNav.RegionOf(s.Position), w.EnemyNav.RegionOf(new(61, 93)));
            f.Run(1);
            Assert.Equal(hurt, s.Health < 1);
        }
    }

    [Fact]
    public void ATorcherBurnsOneHouseAndThenRobs()
    {
        var f = Quiet();
        var w = f.World;
        var house = w.AddBuilding("house", new(80, 60), 0, complete: true);
        var raid = Band(f, "kaptur", new(92, 60), "torcher");
        var e = w.GetEnemy(raid.Members[0])!;
        Assert.True(EnemyLooks.HasTorch(w, e));
        f.RunUntil(() => w.GetState(house.Id)?.Burning != false, 60);
        Assert.True(e.Torched);
        Assert.False(EnemyLooks.HasTorch(w, e));
        Assert.Contains(w.EventLog, l => l.Text.Contains("Палій підпалив"));
        // The storehouse is robbed, not burnt.
        f.RunUntil(() => e.Laden || w.GetEnemy(e.Id) is null, 120);
        Assert.True(e.Laden);
        Assert.False(w.GetState(f.Store)!.Burning);
    }

    [Fact]
    public void ABigBandOfRobbersBringsATorcher()
    {
        var w = Quiet().World;
        var e = w.Defs.Threats.Events.Single(x => x.Id == "bandits");
        Assert.Equal("torcher", e.Along);
        Assert.True(e.AlongFrom > e.Count);
    }

    [Fact]
    public void APartyKeepsItsKindsAndItsLeaderFallsLast()
    {
        var f = Quiet();
        var w = f.World;
        var (a, b) = (w.Diplomacy.Get("chornogor")!, w.Diplomacy.Get("lypova")!);
        (a.AtWarWith, b.AtWarWith, a.WarUntil, b.WarUntil) = (b.Id, a.Id, 1000, 1000);
        var strong = PartyRules.Spawn(w, a, PartyKind.Army, 8, b.Id);
        var weak = PartyRules.Spawn(w, b, PartyKind.Army, 4, a.Id);
        strong.Position = weak.Position + new Vec2(3, 0);
        Assert.True(strong.Led && weak.Led);
        var leader = weak.Members[0];
        f.RunUntil(() => weak.Members.Count == 1, 200);
        Assert.Same(leader, weak.Members[0]);
        // Turned hostile, it comes as what it was.
        var kinds = strong.Members.Select(m => m.Kind).ToList();
        var raid = PartyRules.ToRaid(w, strong, f.Sim.GameSeconds);
        Assert.True(raid.Led);
        Assert.Equal(kinds, raid.Members.Select(id => (string?)w.GetEnemy(id)!.DefId));
    }

    [Fact]
    public void ArchersOnTheWallsMakeATownStronger()
    {
        var w = Quiet().World;
        Assert.True(TroopRules.FromTheWalls(w, "lisovyky") > TroopRules.FromTheWalls(w, "lypova"));
        Assert.Equal(1, TroopRules.FromTheWalls(w, "chornogor"));
        Assert.Equal(1, TroopRules.FromTheWalls(w, "orda"));
        Assert.Contains("стрільці, воїни; веде ловчий", FactionWords.Defenders(w, w.Diplomacy.Get("lisovyky")!));
        Assert.Contains("Стріляють зі стін", FactionWords.Defenders(w, w.Diplomacy.Get("lisovyky")!));
        Assert.Contains("лицарі", FactionWords.Defenders(w, w.Diplomacy.Get("chornogor")!));
    }

    [Fact]
    public void ABandIsSavedExactly()
    {
        var sim = new GameSimulation(TestData.Defs, 777);
        var w = sim.World;
        var at = w.SettlementHeart();
        w.StartRaid(LogEntry.War + "kaptur", "warrior", at + new Vec2(25, 0), ["bandit", "bandit", "torcher"], sim.GameSeconds, "kaptur", led: true);
        PartyRules.Spawn(w, w.Diplomacy.Get("brama")!, PartyKind.Reinforcement, 4);
        for (var i = 0; i < 100; i++) sim.StepOnce();
        Assert.NotEmpty(w.Raids);
        var loaded = SaveFile.Load(w.Defs, SaveFile.Write(sim));
        for (var i = 0; i < 300; i++) { sim.StepOnce(); loaded.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(loaded)));
    }

    [Fact]
    public void ABandCanBeCalledInTheCreativeModeOnly()
    {
        var f = Quiet();
        var w = f.World;
        f.Sim.Enqueue(new SendBandCommand("brama", 5, new(100, 60)));
        f.Run(0.2);
        Assert.Empty(w.Raids);
        w.Creative.Enabled = true;
        f.Sim.Enqueue(new SendBandCommand("brama", 5, new(100, 60)));
        f.Run(0.2);
        Assert.Contains("ironclad", w.Enemies.Select(e => e.DefId));
        Assert.True(Assert.Single(w.Raids).Led);
        f.Sim.Enqueue(new ClearEnemiesCommand());
        f.Run(0.5);
        Assert.Empty(w.Enemies);
        Assert.Empty(w.Raids);
    }

    [Fact]
    public void WrongTroopsAreReported()
    {
        Assert.Contains("troops name 'wolf'", Errors(new() { Kinds = [new() { Unit = "wolf" }] }));
        Assert.Contains("troops need different kinds", Errors(new() { Kinds = [] }));
        Assert.Contains("needs a name", Errors(new() { Kinds = [new() { Unit = "knight" }], Leader = new() { Unit = "knight" } }));
        static string Errors(TroopSettings troops) => Assert.ThrowsAny<Exception>(() => TestData.With(s => s with
        {
            Diplomacy = s.Diplomacy with { Factions = [.. s.Diplomacy.Factions.Select(x => x.Id == "chornogor" ? x with { Troops = troops } : x)] },
        })).Message;
    }
}
