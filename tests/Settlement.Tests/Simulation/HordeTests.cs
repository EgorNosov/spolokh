using System.Text.Json.Nodes;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The horde of the orcs (stage "New troops", Д6): riders on great wolves in new games, the people of the steppe in old ones.</summary>
public class HordeTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly PeopleLook People = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), D);
    private static readonly BeastLooks Beasts = BeastLooks.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", BeastLooks.FileName), D);

    private static EconomyFixture Quiet(int settlers = 0) => new(settlers: settlers, forest: false, defs: TestData.With(s => s with
    {
        Diplomacy = s.Diplomacy with { RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0 },
    }));

    /// <summary>A game begun before the horde became orcs, saved and loaded again.</summary>
    private static GameSimulation Old(GameSimulation sim) =>
        SaveFile.Load(sim.World.Defs, SnowAndIceTests.Downgrade(SaveFile.Write(sim, "t"), 56, x => x["Diplomacy"]!.AsObject().Remove("Former")));

    [Fact]
    public void InANewGameTheHordeIsOrcsAndMarriesNobody()
    {
        var w = new GameSimulation(D, 777).World;
        var horde = w.FactionOf("orda")!;
        Assert.Equal("orc", horde.Race);
        Assert.Empty(w.Diplomacy.Former);
        Assert.DoesNotContain(DealKinds.Marriage, horde.Deals);
        Assert.Equal("Псар", horde.Specialist!.Name);
        Assert.True(horde.Horde); // the tribute stays
        Assert.False(D.Race("orc").Playable);
        Assert.Null(w.FactionOf("nobody"));
        var band = TroopRules.Muster(w, "orda", 8);
        Assert.Contains("wolfrider", band);
        Assert.Contains("ravager", band);
        Assert.Equal("wolfrider", band[0]); // the leader rides
    }

    [Fact]
    public void InAnOldSaveItStaysThePeopleItWas()
    {
        var sim = new GameSimulation(D, 777);
        var w = Old(sim).World;
        Assert.Equal(["orda"], w.Diplomacy.Former);
        var horde = w.FactionOf("orda")!;
        Assert.Equal("human", horde.Race);
        Assert.Contains(DealKinds.Marriage, horde.Deals);
        Assert.Equal("Табунник", horde.Specialist!.Name);
        Assert.Equal("human", DiplomacyRules.Def(w, w.Diplomacy.Get("orda")!).Race);
        Assert.All(TroopRules.Muster(w, "orda", 6), k => Assert.Equal("warrior", k));
        var raid = w.StartRaid(LogEntry.War + "orda", "warrior", w.Map.StartPosition, 2, 0, "orda");
        Assert.All(raid.Members, id => Assert.Equal("human", EnemyLooks.For(People, w, w.GetEnemy(id)!)!.Race.Id));
        // And stays so from then on.
        Assert.Equal(["orda"], SaveFile.Load(D, SaveFile.Write(Old(sim), "t")).World.Diplomacy.Former);

        // A game that never had the horde has nothing to keep.
        var without = new GameSimulation(D, 777, factions: [.. D.Factions.Select(f => f.Id).Where(id => id != "orda")]);
        Assert.Empty(Old(without).World.Diplomacy.Former);
    }

    [Fact]
    public void WhoRefusesTheTributeMeetsTheRiders()
    {
        var f = Quiet(settlers: 12);
        var w = f.World;
        w.ThreatsEnabled = true;
        DealRules.RefuseTribute(w, w.Diplomacy.Get("orda")!);
        var journey = Assert.Single(w.Diplomacy.Journeys, j => j.Kind == PartyKind.Band);
        journey.ArrivesDay = w.Day + 1;
        f.RunUntil(() => w.Raids.Any(r => r.Faction == "orda"), 700);
        var raid = w.Raids.First(r => r.Faction == "orda");
        Assert.Contains(raid.Members, id => w.GetEnemy(id)!.DefId == "wolfrider");
    }

    [Fact]
    public void SpearsAreGoodAgainstRidersAndNobodyOutrunsThem()
    {
        var rider = D.Enemy("wolfrider");
        Assert.Equal("spearman", FighterRules.BestAgainst(D, rider)[0].Id);
        Assert.True(rider.Speed > 1.4 * D.Enemy("bandit").Speed);
    }

    [Fact]
    public void ARiderSitsOnAGreatWolf()
    {
        var w = new GameSimulation(D, 777).World;
        var raid = w.StartRaid(LogEntry.War + "orda", "warrior", w.Map.StartPosition, ["wolfrider", "wolfrider", "ravager"], 0, "orda", led: true);
        var (rider, walker) = (w.GetEnemy(raid.Members[1])!, w.GetEnemy(raid.Members[2])!);
        var p = EnemyLooks.For(People, w, rider)!;
        Assert.Equal(("orc", "worg"), (p.Race.Id, p.Mount));
        Assert.Equal(p.HeightScale, Beasts.MountOf(p, w.Seed, 5)!.Size);
        Assert.Null(EnemyLooks.For(People, w, walker)!.Mount);
        Assert.Null(Beasts.MountOf(EnemyLooks.For(People, w, walker)!, w.Seed, 5));
        Assert.Equal("Ватажок", EnemyLooks.NameOf(People, w, w.GetEnemy(raid.Members[0])!));
        Assert.Equal("worg", EnemyLooks.For(People, w, w.GetEnemy(raid.Members[0])!)!.Mount);
        string Pose() => People.AnimationNames[EnemyLooks.Action(People, rider).Anim];
        Assert.Equal("ride", Pose());
        rider.TargetBuilding = new(3);
        Assert.Equal("ride_fight", Pose());
        rider.Position += new Vec2(1, 0);
        Assert.Equal("ride", Pose());
        // The saddle of people.json is on the back of the beast of beasts.json.
        var (saddle, beast) = (p.Race.Saddle!, Beasts.Beast("worg")!);
        Assert.InRange(saddle.Back, beast.Height * 0.85, beast.Height);
        Assert.InRange(saddle.Girth, beast.Girth * 0.8, beast.Girth);
    }

    [Fact]
    public void OneWhoYieldsGoesOnFoot()
    {
        var w = new GameSimulation(D, 777).World;
        var captive = new Captive { Id = 7, Kind = "wolfrider", Race = "orc", Faction = "orda", Name = "Ґрум" };
        var p = EnemyLooks.For(People, w, captive);
        Assert.Null(p.Mount);
        Assert.Null(p.Weapon);
        Assert.Equal("orc", p.Race.Id);
    }

    [Fact]
    public void WrongFormerFactionsAreRefused()
    {
        void Refused(Func<FactionDef, FactionDef> change, string what) => Assert.Contains(what, Assert.ThrowsAny<Exception>(() => TestData.With(s => s with
        {
            Diplomacy = s.Diplomacy with { Factions = [.. s.Diplomacy.Factions.Select(f => f.Id == "orda" ? change(f) : f)] },
        })).Message);
        Refused(f => f with { Former = f.Former! with { Id = "steppe" } }, "same id and towns");
        Refused(f => f with { Former = f.Former! with { Towns = ["Деінде"] } }, "same id and towns");
        Refused(f => f with { Former = f.Former! with { Race = "elf" } }, "unknown race");
    }
}
