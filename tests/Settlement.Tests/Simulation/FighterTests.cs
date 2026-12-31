using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Pictures;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>New fighters (stage "New troops", Д3): who is good against whom, shields under arrows, arrows in the walls, water made ready, a band without its leader.</summary>
public class FighterTests
{
    private static EconomyFixture Quiet(int settlers = 0, Func<DefSet, DefSet>? change = null) => new(settlers: settlers, forest: false, defs: TestData.With(s =>
    {
        var quiet = s with { Diplomacy = s.Diplomacy with { RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0 }, Threats = s.Threats with { DailyChance = 0 } };
        return change is null ? quiet : change(quiet);
    }));

    private static Raid Band(EconomyFixture f, Vec2 at, params string[] kinds) =>
        f.World.StartRaid(LogEntry.War + "lisovyky", "warrior", at, kinds, f.Sim.GameSeconds, "lisovyky", led: false);

    /// <summary>One soldier of each of the units, by the barracks.</summary>
    private static List<Settler> Train(EconomyFixture f, params string[] units)
    {
        var w = f.World;
        foreach (var t in w.Defs.Techs) w.Research.Done.Add(t.Id);
        var barracks = w.Buildings.FirstOrDefault(b => b.DefId == "barracks") ?? w.AddBuilding("barracks", new(60, 84), 0, complete: true);
        foreach (var (item, n) in new[] { ("weapons", 20), ("spears", 20), ("armor", 20), ("bows", 20) }) w.AddToStorages(item, n, EconomyFixture.StorePos);
        var all = new List<Settler>();
        foreach (var unit in units)
        {
            f.Sim.Enqueue(new TrainSoldierCommand(barracks.Id, unit));
            f.Run(0.1);
            all.Add(w.Settlers.Single(s => s.IsSoldier && !all.Contains(s)));
            Assert.Equal(unit, all[^1].Soldier!.Unit);
        }
        return all;
    }

    private static double Blow(GameWorld w, Settler s, string foe) =>
        Combat.Damage(FighterRules.Attack(w, s, w.Defs.Enemy(foe)), w.Defs.Enemy(foe).Defense, 1, w.Defs.Military.MinDamage) / w.Defs.Unit(s.Soldier!.Unit).Cooldown;

    [Fact]
    public void EachIsGoodAgainstItsOwn()
    {
        var f = Quiet(settlers: 5);
        var w = f.World;
        var all = Train(f, "infantry", "spearman", "shieldbearer", "slayer", "heavy_infantry");
        var (foot, spear, shield, slayer, heavy) = (all[0], all[1], all[2], all[3], all[4]);
        Assert.True(Blow(w, spear, "troll") > Blow(w, foot, "troll") * 1.4);
        Assert.True(Blow(w, slayer, "troll") > Blow(w, heavy, "troll") * 2);
        Assert.True(Blow(w, slayer, "warrior") < Blow(w, foot, "warrior"));
        Assert.True(Blow(w, spear, "warrior") < Blow(w, foot, "warrior"));
        // The shield outlasts and strikes nearly as hard against men, but not against a troll.
        Assert.True(Blow(w, shield, "troll") < Blow(w, foot, "troll"));
        Assert.True(w.DefenseOf(shield) > w.DefenseOf(foot));
        Assert.True(CampaignRules.Worth(w, slayer) < CampaignRules.Worth(w, heavy)); // a town is defended by men
    }

    [Fact]
    public void TheBlowInAFightIsMultiplied()
    {
        foreach (var (unit, foe) in new[] { ("spearman", "troll"), ("slayer", "warrior"), ("infantry", "troll") })
        {
            var f = Quiet(settlers: 1);
            var w = f.World;
            var s = Train(f, unit)[0];
            s.Position = s.PreviousPosition = new(90, 90);
            var raid = Band(f, new(91, 90), foe);
            var e = w.GetEnemy(raid.Members[0])!;
            var full = e.Hp;
            var expected = Math.Max(1, w.AttackOf(s) * w.Defs.Unit(unit).Against.GetValueOrDefault(w.Defs.Enemy(foe).Kind, 1) - w.EnemyDefense(e)) * w.CoverAt(e.Position);
            f.RunUntil(() => e.Hp < full, 5);
            Assert.Equal(expected, full - e.Hp, 6);
        }
    }

    [Fact]
    public void AShieldStopsArrowsButNotBlades()
    {
        double Hurt(string foe, double away, bool withShield)
        {
            var f = Quiet(settlers: 2);
            var w = f.World;
            var bearer = Train(f, withShield ? "shieldbearer" : "infantry")[0];
            var man = w.Settlers.Single(s => !s.IsSoldier);
            man.Position = man.PreviousPosition = new(90, 90);
            bearer.Position = bearer.PreviousPosition = new(90, 92.5);
            var raid = Band(f, new(90 + away, 90), foe);
            w.GetEnemy(raid.Members[0])!.TargetSettler = man.Id;
            f.RunUntil(() => man.Health < 1 || bearer.Health < 1, 5);
            return man.Health < 1 ? 1 - man.Health : 0;
        }
        var (bare, covered) = (Hurt("bowman", 9, false), Hurt("bowman", 9, true));
        Assert.True(bare > 0);
        Assert.Equal(bare * (1 - TestData.Defs.Unit("shieldbearer").Shield!.Arrows), covered, 6);
        Assert.Equal(Hurt("warrior", 1, false), Hurt("warrior", 1, true), 6);
    }

    [Fact]
    public void WhoeverRunsCoversNobody()
    {
        var f = Quiet(settlers: 1);
        var bearer = Train(f, "shieldbearer")[0];
        Assert.NotNull(FighterRules.ShieldOver(f.World, bearer.Position + new Vec2(3, 0)));
        Assert.Null(FighterRules.ShieldOver(f.World, bearer.Position + new Vec2(5, 0)));
        bearer.Soldier!.Broken = true;
        Assert.Null(FighterRules.ShieldOver(f.World, bearer.Position));
    }

    [Fact]
    public void TheTextsNameTheKinds()
    {
        var d = TestData.Defs;
        Assert.Contains("Сильніший проти: вершників ×2, чудовиськ ×1.7".Replace("1.7", $"{1.7:0.##}"), FighterText.Strengths(d, d.Unit("spearman")));
        Assert.Contains("Слабший проти: людей", FighterText.Train(d, d.Unit("slayer"), "Ремісничі цехи"));
        Assert.Contains("Щит знімає 60%", FighterText.Train(d, d.Unit("shieldbearer")));
        Assert.Equal("", FighterText.Strengths(d, d.Unit("infantry")));
        Assert.Equal("Це чудовисько. Добрі проти: ловець чудовиськ, списник", FighterText.Weakness(d, d.Enemy("troll")));
        Assert.Contains("щитоносець", FighterText.Weakness(d, d.Enemy("knight")));
    }

    // ----- Data only -----

    private static (PeopleLook People, BeastLooks Beasts) Looks(DefDatabase d)
    {
        var folder = Path.Combine(TestData.RepoRoot, "data", "visuals");
        return (PeopleLook.LoadFromFile(Path.Combine(folder, PeopleLook.FileName), d), BeastLooks.LoadFromFile(Path.Combine(folder, BeastLooks.FileName), d));
    }

    [Fact]
    public void NobodyLacksAnything()
    {
        var (people, beasts) = Looks(TestData.Defs);
        Assert.Empty(FighterCheck.Lacking(TestData.Defs, people, beasts));
    }

    [Fact]
    public void TheCheckTellsWhatANewOneLacks()
    {
        var d = TestData.With(s => s with
        {
            Military = s.Military with { Units = [.. s.Military.Units, new UnitDef { Id = "slinger", Name = "Пращник", Label = "Пр", Hp = 50, Attack = 6, Range = 12, Cooldown = 2 }] },
            Threats = s.Threats with { Enemies = [.. s.Threats.Enemies, s.Threats.Enemies.First(e => e.Id == "guard") with { Id = "pikeman", Name = "Пікінер", Kind = "man" }] },
        });
        var (people, beasts) = Looks(TestData.Defs);
        var lacks = FighterCheck.Lacking(d, people, beasts);
        Assert.Equal(4, lacks.Count(x => x.Contains("slinger"))); // no barracks, no look, a spear for one who shoots, no words in the wiki
        Assert.Equal(3, lacks.Count(x => x.Contains("pikeman"))); // no look, nobody brings it, no words
        Assert.Equal(7, lacks.Count);
        // It can be trained and it fights all the same.
        var f = Quiet(1, s => s with { Military = s.Military with { Units = d.Set.Military.Units }, Buildings = [.. s.Buildings.Select(b => b.Barracks is null ? b : b with { Barracks = b.Barracks with { Units = ["slinger"] } })] });
        Assert.Equal("slinger", Train(f, "slinger")[0].Soldier!.Unit);
    }

    [Fact]
    public void WrongKindsAreReported()
    {
        var bad = Assert.Throws<DefValidationException>(() => TestData.With(s => s with
        {
            Military = s.Military with { Units = [.. s.Military.Units.Select(u => u.Id == "slayer" ? u with { Against = new() { ["dragon"] = 2 } } : u.Id == "shieldbearer" ? u with { Shield = new ShieldDef { Arrows = 2 } } : u)] },
            Threats = s.Threats with { Enemies = [.. s.Threats.Enemies.Select(e => e.Id == "wolf" ? e with { Kind = "fish" } : e)] },
        }));
        Assert.Contains("'dragon'", bad.Message);
        Assert.Contains("'fish'", bad.Message);
        Assert.Contains("shield", bad.Message);
    }

    // ----- Arrows in the walls -----

    [Fact]
    public void ArrowsStickInWoodByTheMarkAndFallOutInADay()
    {
        var f = Quiet();
        var w = f.World;
        var house = w.AddBuilding("house", new(90, 60), 0, complete: true);
        var well = w.AddBuilding("well", new(90, 100), 0, complete: true);
        var shots = 0;
        f.Sim.Events.Subscribe<ArrowShot>(_ => shots++);
        for (var i = 0; i < 40; i++)
        {
            ArrowRules.Shoot(w, f.Sim.Events, new(70 + i * 0.1, 80), house.Position + new Vec2(0, 5), 0);
            ArrowRules.Shoot(w, f.Sim.Events, new(70 + i * 0.1, 80), well.Position + new Vec2(0, 2), 0);  // stone
            ArrowRules.Shoot(w, f.Sim.Events, new(70 + i * 0.1, 80), new(70, 90), 0);                     // nothing there
        }
        f.Run(0.1);
        Assert.Equal(120, shots);
        Assert.Equal(w.Defs.Military.Arrows.Most, w.GetState(house.Id)!.Arrows);
        Assert.Equal(0, w.Buildings.Where(b => b.Id != house.Id).Sum(b => w.GetState(b.Id)!.Arrows));
        f.Run(w.Defs.Calendar.SecondsPerDay * w.Defs.Military.Arrows.Days + 1);
        Assert.Equal(0, w.GetState(house.Id)!.Arrows);
    }

    [Fact]
    public void ChildrenPullThemOutAndTheHeadsGoToTheStores()
    {
        var f = Quiet();
        var w = f.World;
        var house = w.AddBuilding("house", new(30, 84), 0, complete: true);
        w.AddToStorages("bread", 100, EconomyFixture.StorePos);
        var mother = w.AddSettler("human", new(30, 78), Sex.Female, [30, 30]);
        var child = w.AddSettler("human", new(30, 78), Sex.Male, [10, 10]);
        child.Mother = mother.Id.Value;
        f.RunUntil(() => w.DayPosition(f.Sim.GameSeconds) is > 0.4 and < 0.45, w.Defs.Calendar.SecondsPerDay * 1.2);
        var state = w.GetState(house.Id)!;
        (state.Arrows, state.ArrowsUntil) = (9, w.Day + 2);
        child.NextChoreAt = 0;
        var iron = w.StockTotal("iron");
        f.RunUntil(() => state.Arrows == 0, 90);
        Assert.Equal(1, w.ArrowsKept); // nine heads: one iron and one over
        f.RunUntil(() => w.StockTotal("iron") == iron + 1, 90);
        Assert.Contains(w.EventLog, l => l.Text.Contains("повитягали стріли"));
    }

    // ----- Water made ready -----

    [Fact]
    public void WaterIsMadeReadyWhenATorchIsSeen()
    {
        var f = Quiet(settlers: 4);
        var w = f.World;
        var well = w.AddBuilding("well", new(40, 74), 0, complete: true);
        w.AddBuilding("belfry", new(50, 74), 0, complete: true);
        var state = w.GetState(well.Id)!;
        var plain = Band(f, new(110, 70), "warrior");
        f.Run(6);
        Assert.Equal(0, state.Buckets); // no torch, no need
        foreach (var id in plain.Members.ToList()) w.RemoveEnemy(id);
        w.Raids.Clear();
        f.Run(15); // out of their shelters again
        var raid = Band(f, new(112, 70), "torcher");
        var e = w.GetEnemy(raid.Members[0])!;
        f.RunUntil(() => { e.Position = new(112, 70); e.Torched = false; e.Stealing = 0; return state.Buckets >= w.Defs.Threats.Fire.Ready.Buckets; }, 90);
        Assert.Equal(w.Defs.Threats.Fire.Ready.Buckets, state.Buckets);
        Assert.Contains(w.EventLog, l => l.Text.Contains("набирають воду"));
        w.RemoveEnemy(e.Id);
        w.Raids.Clear();
        f.Run(w.Defs.Calendar.SecondsPerDay * w.Defs.Threats.Fire.Ready.Days + 30);
        Assert.Equal(0, state.Buckets); // poured out
    }

    [Fact]
    public void WithWaterReadyAFireIsOutSooner()
    {
        double Out(int buckets)
        {
            var f = Quiet(settlers: 4);
            var w = f.World;
            var well = w.GetState(w.AddBuilding("well", new(40, 74), 0, complete: true).Id)!;
            (well.Buckets, well.BucketsUntil) = (buckets, w.Day + 1);
            w.Ignite(f.Store);
            w.GetState(f.Store)!.Fire = 0.5;
            var time = f.RunUntil(() => !w.GetState(f.Store)!.Burning, 300);
            Assert.True(well.Buckets < buckets || buckets == 0);
            return time;
        }
        Assert.True(Out(8) < Out(0) * 0.8, $"{Out(8)} {Out(0)}");
    }

    // ----- A band without its leader -----

    [Fact]
    public void ABandMayGoHomeWhenItsLeaderIsBeaten()
    {
        foreach (var chance in new[] { 0.0, 1.0 })
        {
            var f = Quiet(change: s => s with { Military = s.Military with { Duel = s.Military.Duel with { Withdraws = chance } } });
            var w = f.World;
            var man = w.AddSettler("human", new(60, 80));
            var raid = Band(f, new(100, 60), "bandit", "bandit", "bandit");
            raid.Exit = new(2, 2);
            raid.Duel = new Duel { Champion = man.Id.Value, Chief = raid.Members[0], Phase = DuelPhase.Fighting, Left = 60 };
            var over = new List<DuelOver>();
            f.Sim.Events.Subscribe<DuelOver>(over.Add);
            w.GetEnemy(raid.Members[0])!.Hp = 1;
            f.Run(0.1);
            Assert.Equal((DuelPhase.Won, chance > 0), (over.Single().Outcome, over.Single().Withdrew));
            Assert.Equal(chance > 0 ? 2 : 0, raid.Members.Skip(1).Select(w.GetEnemy).Count(e => e is { Leaving: true }));
            Assert.Equal(chance > 0, w.EventLog.Any(l => l.Text.Contains("повертає додому без бою")));
        }
    }

    [Fact]
    public void ArrowsAndBucketsAreSaved()
    {
        var sim = new GameSimulation(TestData.Defs, 777);
        var w = sim.World;
        var id = w.Buildings.First().Id;
        var state = w.GetState(id)!;
        (state.Arrows, state.ArrowsUntil, state.Buckets, state.BucketsUntil) = (4, 6.5, 3, 5.5);
        w.ArrowsKept = 5;
        var loaded = SaveFile.Load(w.Defs, SaveFile.Write(sim)).World;
        Assert.Equal(5, loaded.ArrowsKept);
        var back = loaded.GetState(id)!;
        Assert.Equal((4, 6.5, 3, 5.5), (back.Arrows, back.ArrowsUntil, back.Buckets, back.BucketsUntil));
    }
}
