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

/// <summary>The warlord, ours and the enemy's (stage "New troops", Д4), the wall of shields, the head of a troll and advice before a fight.</summary>
public class WarlordTests
{
    private const string Foe = "chornogor";

    private static readonly DefDatabase Calm = TestData.With(s => s with
    {
        Threats = s.Threats with { Events = [], DailyChance = 0 },
        Needs = s.Needs with { Immigration = s.Needs.Immigration with { MaxPerArrival = 0 } },
        Military = s.Military with { SquadSize = 3 },
        Diplomacy = s.Diplomacy with
        {
            RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0, RelationNoisePerDay = 0, WarFirstRaidDays = 1000,
            Deals = s.Diplomacy.Deals with { GuestChancePerDay = 0, TributeChancePerDay = 0, RefugeesChancePerDay = 0, TheftChancePerDay = 0, HordeMinPeople = 1000 },
            Campaign = s.Diplomacy.Campaign with { Luck = 0, Captured = 0 },
        },
    });

    private static WarlordSettings Rules => Calm.Military.Warlord;

    /// <summary>Nine soldiers in three squads by the barracks; the first four have seen battles.</summary>
    private static (EconomyFixture F, List<Settler> Men) Army(string unit = "infantry", int soldiers = 9)
    {
        var f = new EconomyFixture(settlers: 14, forest: false, defs: Calm);
        var w = f.World;
        w.AddBuilding("well", new(36, 76), 0, complete: true);
        w.AddToStorages("bread", 100, EconomyFixture.StorePos);
        w.AddToStorages("coins", 100, EconomyFixture.StorePos);
        var barracks = w.AddBuilding("barracks", new(50, 84), 0, complete: true).Id;
        var men = w.Settlers.Take(soldiers).ToList();
        foreach (var s in men) w.Enlist(s, unit, w.SquadFor(barracks));
        foreach (var s in w.Settlers) s.Spouse = s.Mother = s.Father = null;
        for (var i = 0; i < Math.Min(4, soldiers); i++) men[i].Battles = Rules.Battles - (i == 0 ? 0 : 1);
        return (f, men);
    }

    private static Settler Choose(EconomyFixture f, string? temper = null)
    {
        var w = f.World;
        f.Run(6);
        var bid = temper is null ? w.WarlordBids[0] : w.WarlordBids.First(b => b.Temper == temper);
        f.Sim.Enqueue(new ChooseWarlordCommand(bid.Settler));
        f.Run(0.1);
        return WarlordRules.Of(w)!;
    }

    private static void Put(Settler s, Vec2 at) => (s.Position, s.PreviousPosition, s.Path) = (at, at, null);

    private static Raid Band(EconomyFixture f, Vec2 at, int warriors) =>
        f.World.StartRaid(LogEntry.War + Foe, "warrior", at, TroopRules.Muster(f.World, Foe, warriors), f.Sim.GameSeconds, Foe, led: true, warlord: WarlordRules.For(f.World, Foe, warriors));

    // ----- Who may lead -----

    [Fact]
    public void TheArmyPutsForwardItsMostSeasoned()
    {
        var (f, men) = Army();
        var w = f.World;
        f.Run(6);
        Assert.Equal(3, w.WarlordBids.Count);
        Assert.Contains(w.WarlordBids, b => b.Settler == men[0].Id.Value);
        Assert.All(w.WarlordBids, b => Assert.True(w.GetSettler(new SettlerId(b.Settler))!.Battles >= Rules.OtherBattles));
        Assert.Equal(3, w.WarlordBids.Select(b => b.Temper).Distinct().Count());
        Assert.Single(w.EventLog, e => e.Text.Contains("просить полководця"));
        // One of them falls: another steps forward, the rest keep their tempers.
        var before = w.WarlordBids.ToList();
        w.Discharge(w.GetSettler(new SettlerId(before[1].Settler))!);
        f.Run(6);
        Assert.Equal(3, w.WarlordBids.Count);
        Assert.Contains(before[0], w.WarlordBids);
        Assert.Contains(before[2], w.WarlordBids);
    }

    [Fact]
    public void NobodyIsPutForwardTooEarly()
    {
        var (few, _) = Army(soldiers: 6); // two squads
        few.Run(6);
        Assert.Empty(few.World.WarlordBids);
        var (green, men) = Army();
        men[0].Battles = Rules.Battles - 1; // seasoned, but nobody enough
        green.Run(6);
        Assert.Empty(green.World.WarlordBids);
        var (alone, one) = Army();
        for (var i = 1; i < 4; i++) one[i].Battles = 0;
        alone.Run(6);
        Assert.Empty(alone.World.WarlordBids); // no choice
        alone.Sim.Enqueue(new ChooseWarlordCommand(one[0].Id.Value));
        alone.Run(0.1);
        Assert.Null(alone.World.Warlord);
    }

    [Fact]
    public void TheChosenOneIsOverTheSquadsAndTheVillageFeasts()
    {
        var (f, men) = Army();
        var w = f.World;
        var squad = w.Squads[men[0].Soldier!.Squad];
        squad.Leader = men[0].Id.Value;
        f.Run(6);
        f.Sim.Enqueue(new ChooseWarlordCommand(men[0].Id.Value));
        f.Run(1);
        Assert.Equal(men[0].Id.Value, w.Warlord!.Settler);
        Assert.Empty(w.WarlordBids);
        Assert.Null(squad.Leader);
        Assert.NotEqual(men[0], MoraleRules.Commander(w, squad));
        Assert.True(CampaignRules.Feasts(w, f.Sim.GameSeconds / w.Defs.Calendar.SecondsPerDay));
        // Nobody makes a leader of a squad out of a warlord, and there is no second one.
        f.Sim.Enqueue(new AppointLeaderCommand(squad.Id, men[0].Id.Value));
        f.Sim.Enqueue(new ChooseWarlordCommand(men[1].Id.Value));
        f.Run(6);
        Assert.Null(squad.Leader);
        Assert.Equal(men[0].Id.Value, w.Warlord.Settler);
        // With nobody else in it the squad follows the warlord.
        foreach (var id in squad.Members.Where(id => id != men[0].Id).ToList()) w.Discharge(w.GetSettler(id)!);
        Assert.Equal(men[0], MoraleRules.Commander(w, squad));
    }

    // ----- What a warlord gives -----

    [Fact]
    public void ATemperWorksOnlyBesideTheWarlord()
    {
        foreach (var temper in Rules.Tempers)
        {
            var (f, men) = Army();
            var w = f.World;
            var man = men[8];
            foreach (var s in men) Put(s, new(50, 95));
            var (strike, fear) = (w.AttackOf(man), MoraleRules.Fear(w, man));
            var chief = Choose(f, temper.Id);
            Put(man, chief.Position + new Vec2(Rules.Near - 1, 0));
            Assert.Equal(temper, WarlordRules.Over(w, man));
            Assert.Equal(strike * temper.Strike, w.AttackOf(man), 6);
            Put(man, chief.Position + new Vec2(Rules.Near + 1, 0));
            Assert.Null(WarlordRules.Over(w, man));
            Assert.Equal(strike, w.AttackOf(man), 6);
            Assert.True(MoraleRules.Fear(w, man) >= fear * 0.99);
            Put(man, chief.Position);
            Assert.True(temper.Holds >= 1 || MoraleRules.Fear(w, man) < fear * 0.9);
            // One who ran leads nobody.
            chief.Soldier!.Broken = true;
            Assert.Null(WarlordRules.Over(w, man));
        }
    }

    [Fact]
    public void ACarefulOneSparesThoseBeside()
    {
        double Hurt(bool led)
        {
            var (f, men) = Army();
            var w = f.World;
            var man = men[8];
            if (led) Choose(f, "careful"); else f.Run(6);
            foreach (var s in men.Where(s => s != man)) Put(s, new(10, 10));
            if (WarlordRules.Of(w) is { } chief) { Put(chief, new(90, 100)); w.Squads[chief.Soldier!.Squad].Order = new SquadOrder(OrderKind.Hold) { Point = new(90, 100) }; }
            Put(man, new(90, 90));
            var raid = f.World.StartRaid(LogEntry.War + Foe, "warrior", new(91, 90), 1, f.Sim.GameSeconds, Foe);
            w.GetEnemy(raid.Members[0])!.TargetSettler = man.Id;
            f.RunUntil(() => man.Health < 1, 6);
            return 1 - man.Health;
        }
        Assert.Equal(Hurt(false) * Rules.Tempers.First(t => t.Id == "careful").Harm, Hurt(true), 6);
    }

    [Fact]
    public void TheWarlordIsTougherAndTheArmyWithThemStronger()
    {
        foreach (var temper in Rules.Tempers)
        {
            var (f, men) = Army();
            var w = f.World;
            f.Run(6);
            var hp = w.MaxHpOf(men[0]);
            var chief = Choose(f, temper.Id);
            Assert.Equal(hp * Rules.Hp, w.MaxHpOf(chief), 6);
            var (with, without) = (men, men.Where(s => s != chief).ToList());
            Assert.Equal(without.Sum(s => CampaignRules.Worth(w, s)), CampaignRules.Worth(w, without), 6);
            Assert.Equal(with.Sum(s => CampaignRules.Worth(w, s)) * Math.Sqrt(temper.Strike / temper.Harm), CampaignRules.Worth(w, with), 6);
            // Beside the warlord at home a soldier is not counted twice.
            Put(men[8], chief.Position);
            var near = CampaignRules.Worth(w, men[8]);
            Put(men[8], new(10, 10));
            Assert.Equal(near, CampaignRules.Worth(w, men[8]), 6);
            Assert.InRange(Math.Sqrt(temper.Strike / temper.Harm), 1, 1.16);
            Assert.Contains("Веде полководець", FactionWords.Readiness(w, with));
        }
    }

    [Fact]
    public void TheWarlordLeadsTheArmyOut()
    {
        var (f, men) = Army();
        var w = f.World;
        men[1].Deeds["storm"] = 9; // more seasoned, but no warlord
        f.Run(6);
        f.Sim.Enqueue(new ChooseWarlordCommand(men[0].Id.Value));
        DiplomacyRules.DeclareWar(w, w.Diplomacy.Get(Foe)!, byPlayer: true);
        f.Run(0.1);
        f.Sim.Enqueue(new SendCampaignCommand(Foe, w.Diplomacy.Get(Foe)!.Towns.First(t => !t.Capital).Name, [.. men.Select(s => s.Id.Value)], 0, CampaignAim.Plunder, []));
        f.Run(0.1);
        Assert.Equal(men[0], CampaignRules.Leader(w, Assert.Single(w.Diplomacy.Embassies)));
        f.RunUntil(() => w.Diplomacy.Embassies.Count == 0 || w.GetAway(men[0].Id) is not null, 900);
        f.Run(10);
        Assert.NotNull(w.Warlord); // away is not gone
    }

    // ----- When a warlord is gone -----

    [Fact]
    public void ADeadWarlordTakesTheHeartOutOfTheArmy()
    {
        var (f, men) = Army();
        var w = f.World;
        var chief = Choose(f, "bold");
        var far = men[8];
        Put(far, new(5, 5));
        far.Soldier!.Spirit = 1;
        w.HurtSettler(chief, 1e6, "warrior");
        f.RunUntil(() => w.Warlord is null, 5);
        Assert.InRange(far.Soldier.Spirit, 0.1, 0.8);
        Assert.Contains(w.EventLog, e => e.Text.Contains("Загинув полководець"));
        Assert.Equal(w.Day + Rules.MourningDays, w.WarlordNotBefore);
        foreach (var s in men.Where(s => s != chief)) s.Battles = Rules.Battles;
        f.Run(6);
        Assert.Empty(w.WarlordBids);
        Assert.Contains("не раніше ніж за", WarlordText.Of(w));
        w.WarlordNotBefore = w.Day;
        f.Run(6);
        Assert.NotEmpty(w.WarlordBids);
    }

    [Fact]
    public void ALordWhoLaysDownArmsFrightensNobody()
    {
        var (f, men) = Army();
        var w = f.World;
        var chief = Choose(f);
        f.Sim.Enqueue(new DisbandSoldierCommand(chief.Id));
        f.Run(1);
        Assert.Null(w.Warlord);
        Assert.All(men.Where(s => s.IsSoldier), s => Assert.True(s.Soldier!.Spirit > 0.9));
        Assert.Contains(w.EventLog, e => e.Text.Contains("склав зброю"));
    }

    // ----- Armour and a weapon -----

    [Fact]
    public void TheirOwnArmourIsMadeAndTheOldGoesToTheNextLeader()
    {
        var (f, men) = Army();
        var w = f.World;
        var squad = w.Squads[men[0].Soldier!.Squad];
        men[0].Soldier!.Gear.Add(new GearPiece { Item = LeaderRules.Settings(w).Armour.Gear });
        f.Run(6);
        f.Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, Rules.Armour.Gear, true));
        f.Run(0.1);
        Assert.Empty(squad.Orders); // there is no warlord to wear it
        f.Sim.Enqueue(new ChooseWarlordCommand(men[0].Id.Value));
        f.Run(3);
        var next = MoraleRules.Commander(w, squad)!;
        Assert.NotNull(LeaderRules.PieceOf(w, next));
        Assert.Null(LeaderRules.PieceOf(w, men[0]));
        w.AddBuilding(Rules.Armour.Building, new(30, 40), 0, complete: true);
        foreach (var (res, n) in Rules.Armour.Cost) w.AddToStorages(res, n, EconomyFixture.StorePos);
        Assert.Equal(PlacementError.None, LeaderRules.Refuses(w, squad, Rules.Armour));
        f.Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, Rules.Armour.Gear, true));
        f.Run(0.1);
        Assert.Single(squad.Orders);
        var other = w.Squads.Values.First(q => q != squad);
        Assert.Equal(PlacementError.NotAvailable, LeaderRules.Refuses(w, other, Rules.Armour));
        var before = w.DefenseOf(men[0]);
        f.RunUntil(() => LeaderRules.PieceOf(men[0], Rules.Armour) is not null, w.Defs.Calendar.SecondsPerDay * 5);
        Assert.Equal(before + w.Defs.Military.Gear.Items[Rules.Armour.Gear].Armour, w.DefenseOf(men[0]), 6);
        Assert.Contains("обладунок полководця", WarlordText.Of(w));
        // It lies in the chest when the warlord is gone, and nobody else takes it.
        w.Discharge(men[0]);
        f.Run(3);
        Assert.Contains(w.WornGear, g => g.Item == Rules.Armour.Gear);
        Assert.DoesNotContain(men, s => LeaderRules.PieceOf(s, Rules.Armour) is not null);
    }

    [Fact]
    public void AWarlordLooksLikeNobodyElse()
    {
        var look = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), TestData.Defs);
        foreach (var race in TestData.Defs.Races)
        {
            var plain = PersonLooks.For(look, race.Id, Appearance.Masculine, 7, 3, look.Soldier("heavy_infantry"));
            var leader = PersonLooks.AsLeader(look, plain, armoured: true);
            var lord = PersonLooks.AsWarlord(look, plain, armoured: true);
            Assert.True(lord.HeightScale > leader.HeightScale);
            Assert.Contains(lord.Parts, p => p.Kind == "mantle");
            Assert.NotEqual(leader.Tint(TintKey.Leader), lord.Tint(TintKey.Leader));
            Assert.True(lord.Parts.Count + 4 <= PersonDrawList.MaxLayers);
            Assert.Equal(lord.Parts.OrderBy(p => p.Slot).Select(p => p.Slot), lord.Parts.Select(p => p.Slot));
        }
    }

    // ----- The enemy's -----

    [Fact]
    public void ABigArmyOfTheEnemyHasOneToo()
    {
        var (f, _) = Army();
        var w = f.World;
        Assert.Null(WarlordRules.For(w, Foe, Rules.Enemy.From - 1));
        Assert.Null(WarlordRules.For(w, "kaptur", 50)); // robbers follow their ataman
        Assert.NotNull(WarlordRules.For(w, Foe, Rules.Enemy.From));
        Assert.True(w.Defs.Diplomacy.MaxWarBand >= Rules.Enemy.From);
        var (small, big) = (Band(f, new(100, 100), 6), Band(f, new(100, 20), 12));
        Enemy Chief(Raid r) => w.GetEnemy(r.Members[0])!;
        Assert.Null(small.Warlord);
        Assert.True(w.EnemyMaxHp(Chief(big)) > w.EnemyMaxHp(Chief(small)));
        Assert.True(w.EnemyAttack(Chief(big)) > w.EnemyAttack(Chief(small)));
        var look = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), TestData.Defs);
        Assert.Equal("Воєвода", EnemyLooks.NameOf(look, w, Chief(big)));
        Assert.Equal("Сотник", EnemyLooks.NameOf(look, w, Chief(small)));
        Assert.Contains("веде воєвода", TroopRules.Band(w, big));
        // Those near him fight by his temper, those far do not.
        var man = w.GetEnemy(big.Members[^1])!;
        man.Position = Chief(big).Position + new Vec2(-3, 0);
        big.Warlord = "bold";
        var near = w.EnemyAttack(man);
        man.Position = Chief(big).Position + new Vec2(-Rules.Near - 5, 0);
        Assert.Equal(near / w.EnemyAttack(man), Rules.Tempers.First(t => t.Id == "bold").Strike, 6);
        // A careful one: a blow does them less harm.
        big.Warlord = "careful";
        man.Position = Chief(big).Position;
        var hp = man.Hp;
        w.HurtEnemy(man, 10);
        Assert.Equal(hp - 10 * Rules.Tempers.First(t => t.Id == "careful").Harm, man.Hp, 6);
    }

    [Fact]
    public void WhenHeFallsTheWholeArmyHearsOfIt()
    {
        double Left(bool warlord)
        {
            var (f, _) = Army();
            var w = f.World;
            var raid = Band(f, new(100, 100), 12);
            if (!warlord) raid.Warlord = null;
            var far = w.GetEnemy(raid.Members[^1])!;
            far.Position = new(100, 40);
            far.Spirit = 1;
            var chief = w.GetEnemy(raid.Members[0])!;
            w.RemoveEnemy(chief.Id);
            MoraleRules.Lost(w, chief, raid, w.Defs.Military.Morale.Fallen);
            return far.Spirit;
        }
        Assert.Equal(1, Left(false));
        Assert.InRange(Left(true), 0.1, 0.9);
    }

    [Fact]
    public void AnArmyOnTheRoadKeepsItsWarlordWhenItTurnsOnUs()
    {
        var (f, _) = Army();
        var w = f.World;
        var party = PartyRules.Spawn(w, w.Diplomacy.Get(Foe)!, PartyKind.Army, 12);
        Assert.NotNull(party.Warlord);
        var hp = party.Members[0].Hp;
        Assert.Equal(TroopRules.MaxHp(w, party, party.Members[0]), hp, 6);
        var raid = PartyRules.ToRaid(w, party, f.Sim.GameSeconds);
        Assert.Equal(party.Warlord, raid.Warlord);
        Assert.Equal(hp, w.EnemyMaxHp(w.GetEnemy(raid.Members[0])!), 6);
    }

    // ----- The wall of shields, the head of a troll, advice -----

    [Fact]
    public void ThreeShieldsMakeAWallUnderArrows()
    {
        var (f, men) = Army("shieldbearer", 3);
        var w = f.World;
        var wall = w.Defs.Unit("shieldbearer").Shield!.Wall!;
        for (var i = 0; i < 3; i++) Put(men[i], new(90 + i * 1.5, 90));
        Assert.Null(FighterRules.WallOf(w, men[0])); // nobody shoots
        var raid = w.StartRaid(LogEntry.War + "lisovyky", "warrior", new(108, 90), ["bowman"], f.Sim.GameSeconds, "lisovyky");
        var bowman = w.GetEnemy(raid.Members[0])!;
        Assert.Equal(wall, FighterRules.WallOf(w, men[1]));
        Assert.Equal(1 - wall.Arrows, FighterRules.PastShields(w, bowman, w.Defs.Enemy("bowman"), men[1]), 6);
        Assert.Contains("стіні щитів", FighterText.Wall(w, men[1]));
        // Others behind them are covered as by any shield.
        var stranger = w.Settlers.First(s => !s.IsSoldier);
        Put(stranger, new(90, 91));
        Assert.Equal(1 - w.Defs.Unit("shieldbearer").Shield!.Arrows, FighterRules.PastShields(w, bowman, w.Defs.Enemy("bowman"), stranger), 6);
        Put(men[2], new(90, 100));
        Assert.Null(FighterRules.WallOf(w, men[1])); // two are no wall
        // A wall walks slowly.
        double Walked(bool closed)
        {
            var (g, trio) = Army("shieldbearer", 3);
            for (var i = 0; i < 3; i++) Put(trio[i], new(60, 100 + i * 1.5));
            if (closed) g.World.GetEnemy(g.World.StartRaid(LogEntry.War + "lisovyky", "warrior", new(52, 112), ["bowman"], g.Sim.GameSeconds, "lisovyky").Members[0])!.Cooldown = 100;
            g.World.Squads[trio[0].Soldier!.Squad].Order = new SquadOrder(OrderKind.Move) { Point = new(20, 100) };
            g.Run(3);
            return 60 - trio[0].Position.X;
        }
        Assert.Equal(wall.Speed, Walked(true) / Walked(false), 1);
    }

    [Fact]
    public void ATrollCalledInTheCreativeModeFightsLikeATroll()
    {
        var (f, _) = Army("infantry", 1);
        f.World.Creative.Enabled = true;
        f.Sim.Enqueue(new SendBandCommand("orda", 1, new(93, 92), "troll"));
        f.Run(0.2);
        Assert.Equal("troll", Assert.Single(f.World.Raids).Enemy); // it goes by the ways of a troll, which never runs
    }

    [Fact]
    public void AHunterBringsHomeTheHeadOfATroll()
    {
        string? Killed(string unit)
        {
            var (f, men) = Army(unit, 6);
            var w = f.World;
            for (var i = 0; i < 6; i++) Put(men[i], new(90 + i, 90));
            var raid = w.StartRaid("troll", "troll", new(93, 92), 1, f.Sim.GameSeconds);
            f.RunUntil(() => raid.Killed == 1, 120);
            f.Run(20);
            if (w.Heads.Count == 0) { Assert.Equal(0, HeadRules.Mood(w)); return null; }
            Assert.Equal(1, HeadRules.Hung(w));
            Assert.Equal(w.Defs.Military.Trophies.HeadMood, HeadRules.Mood(w), 6);
            Assert.Contains("голова троля", WarlordText.Heads(w));
            return Assert.Single(w.Heads).Kind;
        }
        Assert.Equal("troll", Killed("slayer"));
        Assert.Null(Killed("infantry"));
    }

    [Fact]
    public void TheAdvisorNamesWhoIsMissing()
    {
        var (f, men) = Army();
        var w = f.World;
        w.StartRaid("troll", "troll", new(100, 20), 1, f.Sim.GameSeconds);
        var said = Assert.Single(Advisor.All(w), a => a.Id == "foe");
        Assert.Contains("троль", said.Text);
        Assert.Contains("списник", said.Text);
        Assert.DoesNotContain("ловець", said.Text); // nobody can train one yet
        w.Discharge(men[0]);
        w.Enlist(men[0], "spearman", w.SquadFor(w.Buildings.First(b => b.DefId == "barracks").Id));
        Assert.DoesNotContain(Advisor.All(w), a => a.Id == "foe");
    }

    // ----- Data and saves -----

    [Fact]
    public void AWarlordIsSavedAndOldSavesHaveNone()
    {
        var sim = new GameSimulation(TestData.Defs, 777);
        var w = sim.World;
        var barracks = w.AddBuilding("barracks", w.Map.StartPosition + new Vec2(12, 0), 0, complete: true).Id;
        var men = w.Settlers.Take(3).ToList();
        foreach (var s in men) w.Enlist(s, "infantry", w.SquadFor(barracks));
        w.Warlord = new Warlord(men[0].Id.Value, men[0].Name, "bold", 1);
        w.WarlordBids.Add(new WarlordBid(men[1].Id.Value, "careful"));
        w.WarlordNotBefore = 7;
        w.Heads.Add(new MonsterHead("troll", "Хтось", 2));
        w.StartRaid(LogEntry.War + Foe, "warrior", w.Map.StartPosition, ["warrior"], 0, Foe, led: true, warlord: "careful");
        var file = SaveFile.Write(sim, "t");
        var back = SaveFile.Load(TestData.Defs, file).World;
        Assert.Equal(w.Warlord, back.Warlord);
        Assert.Equal(w.WarlordBids, back.WarlordBids);
        Assert.Equal((7L, "careful"), (back.WarlordNotBefore, back.Raids[^1].Warlord));
        Assert.Equal(w.Heads, back.Heads);
        var old = SaveFile.Load(TestData.Defs, SnowAndIceTests.Downgrade(file, 53, x =>
        {
            foreach (var key in new[] { "Warlord", "WarlordBids", "WarlordNotBefore", "Heads" }) x.Remove(key);
        })).World;
        Assert.Null(old.Warlord);
        Assert.Empty(old.Heads);
        Assert.Throws<SaveException>(() => SaveFile.Load(TestData.Defs, SnowAndIceTests.Downgrade(file, SaveFile.FormatVersion, x => x["Warlord"]!["Temper"] = "nobody")));
    }

    [Fact]
    public void WrongNumbersAreRefused()
    {
        void Refused(Func<MilitarySettings, MilitarySettings> change, string what) =>
            Assert.Contains(what, Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Military = change(s.Military) })).Message);
        Refused(m => m with { Warlord = m.Warlord with { Bids = 9 } }, "fewer tempers than bids");
        Refused(m => m with { Warlord = m.Warlord with { Tempers = [.. m.Warlord.Tempers.Select(t => t with { Harm = 1.5 })] } }, "must not weaken");
        Refused(m => m with { Warlord = m.Warlord with { Weapon = m.Warlord.Armour } }, "same gear twice");
        Refused(m => m with { Warlord = m.Warlord with { Armour = m.Warlord.Armour with { Cost = new() { ["iron"] = 11 } } } }, "room for");
        Refused(m => m with { Units = [.. m.Units.Select(u => u.Shield is null ? u : u with { Shield = u.Shield with { Wall = new ShieldWallDef { From = 1, Arrows = 0.9 } } })] }, "shield wall");
    }
}
