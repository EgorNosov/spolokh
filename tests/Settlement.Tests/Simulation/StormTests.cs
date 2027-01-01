using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Spirit and wear in the storms of towns, and the families who see the army off (stage С7, К5).</summary>
public class StormTests
{
    private const string Foe = "chornogor";

    private static readonly DefDatabase Calm = TestData.With(s => s with
    {
        Threats = s.Threats with { Events = [] },
        Needs = s.Needs with { Immigration = s.Needs.Immigration with { MaxPerArrival = 0 } },
        Diplomacy = s.Diplomacy with
        {
            RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0, RelationNoisePerDay = 0, WarFirstRaidDays = 1000,
            Deals = s.Diplomacy.Deals with { GuestChancePerDay = 0, TributeChancePerDay = 0, RefugeesChancePerDay = 0, TheftChancePerDay = 0, HordeMinPeople = 1000 },
            Campaign = s.Diplomacy.Campaign with { Luck = 0, Captured = 0 },
        },
    });

    private static EconomyFixture Village(int soldiers = 6)
    {
        var f = new EconomyFixture(settlers: 12, forest: false, defs: Calm);
        var w = f.World;
        w.ThreatsEnabled = true;
        w.AddBuilding("well", new(36, 76), 0, complete: true);
        w.AddBuilding("storehouse", new(20, 60), 0, complete: true);
        w.AddToStorages("bread", 400, EconomyFixture.StorePos);
        w.AddToStorages("coins", 100, EconomyFixture.StorePos);
        var barracks = w.AddBuilding("barracks", new(50, 80), 0, complete: true).Id;
        foreach (var s in w.Settlers.Take(soldiers).ToList()) w.Enlist(s, "infantry", w.SquadFor(barracks));
        DiplomacyRules.DeclareWar(w, w.Diplomacy.Get(Foe)!, byPlayer: true);
        return f;
    }

    private static List<Settler> Soldiers(GameWorld w) => [.. w.Settlers.Where(s => s.IsSoldier)];
    private static double Day(GameWorld w) => w.Defs.Calendar.SecondsPerDay;

    private static Embassy March(EconomyFixture f, CampaignAim aim = CampaignAim.Plunder)
    {
        var w = f.World;
        var town = w.Diplomacy.Get(Foe)!.Towns.First(t => !t.Capital);
        f.Sim.Enqueue(new SendCampaignCommand(Foe, town.Name, [.. Soldiers(w).Select(s => s.Id.Value)], 0, aim, []));
        f.Sim.StepOnce();
        return Assert.Single(w.Diplomacy.Embassies);
    }

    [Fact]
    public void WithoutSpiritTheSameSoldiersAreWorthLess()
    {
        var w = Village().World;
        var men = Soldiers(w);
        foreach (var s in men) (s.Rest, s.Soldier!.Unpaid) = (1, 0);
        foreach (var s in men) Array.Fill(s.Needs, 1);
        var fresh = CampaignRules.Worth(w, men);
        Assert.Equal(1, CampaignRules.Heart(w, men), 6);
        foreach (var s in men) s.Soldier!.Unpaid = 3;
        var heart = 1 - 3 * w.Defs.Military.Pay.Unpaid;
        Assert.Equal(heart, CampaignRules.Heart(w, men), 6);
        Assert.Equal(fresh * (1 - w.Defs.Diplomacy.Campaign.Heartless * (1 - heart)), CampaignRules.Worth(w, men), 6);
    }

    [Fact]
    public void AFrightOfYesterdayDoesNotGoAlong()
    {
        var w = Village().World;
        var men = Soldiers(w);
        var before = CampaignRules.Worth(w, men);
        foreach (var s in men) s.Soldier!.Spirit = 0.3;
        Assert.Equal(before, CampaignRules.Worth(w, men), 6); // it passes on the way
    }

    [Fact]
    public void AStormWearsTheWeaponsAndTheReportTellsOfIt()
    {
        var f = Village(8);
        var w = f.World;
        March(f);
        f.RunUntil(() => w.Diplomacy.Battles.Count > 0, Day(w) * 20);
        var report = w.Diplomacy.Battles[0];
        var men = w.Away.Where(s => s.IsSoldier).ToList();
        Assert.NotEmpty(men);
        Assert.All(men, s => Assert.InRange(s.Soldier!.Gear[0].Condition, 0.5, 0.95));
        Assert.Equal(men.Average(s => s.Soldier!.Gear[0].Condition), report.Gear!.Value, 6);
        Assert.InRange(report.Heart!.Value, 0.5, 1);
        Assert.Contains("Спорядження після нього", FactionWords.Report(w, report));
    }

    [Fact]
    public void AFewStormsWithoutASmithyMakeTheArmyWeaker()
    {
        var w = Village().World;
        var men = Soldiers(w);
        var fresh = CampaignRules.Worth(w, men);
        foreach (var s in men) GearRules.Stormed(w, s, w.Defs.Diplomacy.Campaign.StormBlows);
        Assert.Equal(fresh, CampaignRules.Worth(w, men), 6); // the first one costs nothing yet
        for (var i = 0; i < 2; i++) foreach (var s in men) GearRules.Stormed(w, s, w.Defs.Diplomacy.Campaign.StormBlows);
        Assert.InRange(CampaignRules.Worth(w, men) / fresh, 0.6, 0.95);
        Assert.Contains("полагодьте", FactionWords.Readiness(w, men));
    }

    [Fact]
    public void TheAdviserWarnsOfALowSpiritInAWar()
    {
        var w = Village().World;
        Assert.DoesNotContain(Advisor.All(w), a => a.Id == "spirit");
        foreach (var s in Soldiers(w)) (s.Rest, s.Wound) = (0, new Wound());
        var advice = Assert.Single(Advisor.All(w), a => a.Id == "spirit");
        Assert.Contains("недосип, рани", advice.Text);
    }

    [Fact]
    public void AnArmySettingOutFightsBackWhenBanditsMeetIt()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var e = March(f);
        f.Run(5);
        var raid = CombatTests.Spawn(f, "bandit", 3, men[0].Position + new Vec2(8, 0));
        var fought = false;
        f.RunUntil(() =>
        {
            fought |= men.Any(m => m.Activity == SettlerActivity.Fighting);
            return w.EnemyCount == 0 || Soldiers(w).Count == 0;
        }, 120, fail: false);
        Assert.True(fought, "nobody struck back");
        Assert.True(raid.Killed + raid.Captured > 0);
        f.RunUntil(() => e.Phase == EmbassyPhase.Going, 3 * Day(w));
        Assert.True(e.People.Count >= 5, $"only {e.People.Count} set out");
    }

    [Fact]
    public void WhoeverIsStruckDownOnTheWayStaysAtHome()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var e = March(f);
        f.Run(5);
        men[0].Health = 0.3;
        f.Run(1);
        Assert.Null(men[0].Embassy);
        Assert.Equal(5, e.People.Count);
    }

    // ----- Seeing them off -----

    [Fact]
    public void TheFamilySeesTheArmyOffAndMeetsItOnceEach()
    {
        var f = Village(8);
        var w = f.World;
        var men = Soldiers(w);
        var home = w.Settlers.Where(s => !s.IsSoldier).ToList();
        var (wife, stranger) = (home[0], home[1]);
        foreach (var s in men) s.Spouse = null;
        (wife.Spouse, men[0].Spouse) = (men[0].Id.Value, wife.Id.Value);
        var e = March(f);
        Assert.Null(CampaignRules.Farewell(w, stranger, w.Day));
        var (off, met, together) = (false, false, false);
        f.RunUntil(() =>
        {
            off |= wife.CurrentStep?.Kind == StepKind.SeeOff && wife.Activity == SettlerActivity.SeeingOff;
            together |= off && men[0].Activity == SettlerActivity.Mustering && men[0].Position.DistanceTo(wife.Position) < 9;
            met |= wife.CurrentStep?.Kind == StepKind.SeeOff && wife.Activity == SettlerActivity.Meeting;
            return met;
        }, Day(w) * 20, fail: false);
        Assert.True(off, "she comes to the barracks when they leave");
        Assert.True(together, "he stands in the ranks before her");
        // She meets them unless they come by night, or he fell.
        if (e.People.Contains(men[0].Id.Value) && !met) Assert.NotEqual(e.Id * 2 + 1, wife.SeenOff);
        Assert.Null(stranger.SeenOff);
    }

    [Fact]
    public void NobodyGoesOutToTheRoadWhileEnemiesAreAbout()
    {
        var f = Village();
        var w = f.World;
        var wife = w.Settlers.First(s => !s.IsSoldier);
        var man = Soldiers(w)[0];
        (wife.Spouse, man.Spouse) = (man.Id.Value, wife.Id.Value);
        March(f);
        wife.SeenOff = null;
        Assert.NotNull(CampaignRules.Farewell(w, wife, w.Day));
        w.AddEnemy("bandit", 0, new(5, 5));
        Assert.Null(CampaignRules.Farewell(w, wife, w.Day));
    }

    [Fact]
    public void WhomOneHasSeenOffIsSaved()
    {
        var sim = new GameSimulation(TestData.Defs, 7);
        var w = sim.World;
        w.Settlers.First().SeenOff = 7;
        w.Diplomacy.Battles.Add(new BattleReport { Faction = Foe, Town = "X", Heart = 0.8, Gear = 0.6 });
        var again = SaveFile.Load(w.Defs, SaveFile.Write(sim)).World;
        Assert.Equal(7, again.Settlers.First().SeenOff);
        Assert.Equal((0.8, 0.6), (again.Diplomacy.Battles[0].Heart, again.Diplomacy.Battles[0].Gear));
    }
}
