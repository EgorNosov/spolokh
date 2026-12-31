using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Leaders of squads, their armour, the gathering before a march and charms for the road (stage "New troops", Д1).</summary>
public class LeaderTests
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

    private static EconomyFixture Village(int soldiers = 6, int people = 12, bool armorer = false)
    {
        var f = new EconomyFixture(settlers: people, forest: false, defs: Calm);
        var w = f.World;
        w.AddBuilding("well", new(36, 76), 0, complete: true);
        w.AddBuilding("storehouse", new(20, 60), 0, complete: true);
        w.AddToStorages("bread", 400, EconomyFixture.StorePos);
        w.AddToStorages("coins", 100, EconomyFixture.StorePos);
        var barracks = w.AddBuilding("barracks", new(50, 80), 0, complete: true).Id;
        if (armorer) w.AddBuilding("armorer", new(30, 40), 0, complete: true);
        foreach (var s in w.Settlers.Take(soldiers).ToList()) w.Enlist(s, "infantry", w.SquadFor(barracks));
        DiplomacyRules.DeclareWar(w, w.Diplomacy.Get(Foe)!, byPlayer: true);
        foreach (var s in w.Settlers) s.Spouse = s.Mother = s.Father = null;
        return f;
    }

    private static List<Settler> Soldiers(GameWorld w) => [.. w.Settlers.Where(s => s.IsSoldier)];
    private static Squad First(GameWorld w) => w.Squads.Values.First();
    private static double Day(GameWorld w) => w.Defs.Calendar.SecondsPerDay;

    private static Embassy March(EconomyFixture f)
    {
        var w = f.World;
        f.Sim.Enqueue(new SendCampaignCommand(Foe, w.Diplomacy.Get(Foe)!.Towns.First(t => !t.Capital).Name, [.. Soldiers(w).Select(s => s.Id.Value)], 0, CampaignAim.Plunder, []));
        f.Sim.StepOnce();
        return Assert.Single(w.Diplomacy.Embassies);
    }

    private static void Wed(Settler a, Settler b) => (a.Spouse, b.Spouse) = (b.Id.Value, a.Id.Value);
    private static GearPiece Armour(GameWorld w, double condition = 1) => new() { Item = LeaderRules.Settings(w).Armour.Gear, Condition = condition };

    // ----- Who leads -----

    [Fact]
    public void ThePlayersChoiceLeadsUntilTheyFallOrRun()
    {
        var f = Village();
        var w = f.World;
        var (squad, men) = (First(w), Soldiers(w));
        men[1].Battles = 3;
        Assert.Equal(men[1], MoraleRules.Commander(w, squad));
        f.Sim.Enqueue(new AppointLeaderCommand(squad.Id, men[4].Id.Value));
        f.Sim.StepOnce();
        Assert.Equal(men[4], MoraleRules.Commander(w, squad));
        Assert.Contains("ваш вибір", LeaderText.Of(w, squad));
        men[4].Soldier!.Broken = true;
        Assert.Equal(men[1], MoraleRules.Commander(w, squad));
        men[4].Soldier!.Broken = false;
        w.Die(men[4], "bandit", 1);
        f.Run(1);
        Assert.Equal(men[1], MoraleRules.Commander(w, squad));
        Assert.Null(squad.Leader);
        Assert.Contains("найдосвідченіший", LeaderText.Of(w, squad));
    }

    [Fact]
    public void OnlyAMemberLeadsAndNobodyIsChangedInAFight()
    {
        var f = Village();
        var w = f.World;
        var (squad, men) = (First(w), Soldiers(w));
        f.Sim.Enqueue(new AppointLeaderCommand(squad.Id, w.Settlers.First(s => !s.IsSoldier).Id.Value));
        f.Sim.StepOnce();
        Assert.Null(squad.Leader);
        w.AddEnemy("bandit", 0, men[0].Position + new Vec2(4, 0));
        Assert.False(LeaderRules.MayAppoint(w, squad));
        f.Sim.Enqueue(new AppointLeaderCommand(squad.Id, men[2].Id.Value));
        f.Sim.StepOnce();
        Assert.Null(squad.Leader);
    }

    // ----- Their armour -----

    [Fact]
    public void TheSmithMakesArmourToOrderAndTheLeaderPutsItOn()
    {
        var f = Village(armorer: true);
        var w = f.World;
        var squad = First(w);
        Assert.Equal(PlacementError.NotEnoughResources, LeaderRules.Refuses(w, squad, LeaderRules.Settings(w).Armour));
        Assert.Contains("Бракує матеріалу", LeaderText.Piece(w, squad, LeaderRules.Settings(w).Armour));
        var cost = LeaderRules.Settings(w).Armour.Cost;
        foreach (var (res, n) in cost) w.AddToStorages(res, n - w.StockTotal(res), EconomyFixture.StorePos);
        w.GetState(w.Buildings.First(b => b.DefId == "armorer").Id)!.StockLimit = 0; // enough of everything else: still they come for this
        f.Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, LeaderRules.Settings(w).Armour.Gear, true));
        f.Sim.StepOnce();
        Assert.NotEmpty(squad.Orders);
        f.RunUntil(() => squad.Orders.Count == 0, Day(w) * 4);
        f.Run(2);
        var leader = LeaderRules.Wearer(w, squad);
        Assert.Equal(MoraleRules.Commander(w, squad), leader);
        Assert.Empty(w.WornGear);
        Assert.All(cost.Keys, r => Assert.Equal(0, w.StockTotal(r)));
        Assert.Equal(PlacementError.NotAvailable, LeaderRules.Refuses(w, squad, LeaderRules.Settings(w).Armour)); // one is enough
    }

    [Fact]
    public void WithoutAWorkshopItCannotBeOrdered()
    {
        var f = Village();
        var w = f.World;
        foreach (var (res, n) in LeaderRules.Settings(w).Armour.Cost) w.AddToStorages(res, n, EconomyFixture.StorePos);
        f.Sim.Enqueue(new OrderLeaderGearCommand(First(w).Id, LeaderRules.Settings(w).Armour.Gear, true));
        f.Sim.StepOnce();
        Assert.Empty(First(w).Orders);
        Assert.Contains("Спершу поставте", LeaderText.Piece(w, First(w), LeaderRules.Settings(w).Armour));
    }

    [Fact]
    public void ItProtectsAndStrikesAndWearsOut()
    {
        var w = Village().World;
        var s = Soldiers(w)[0];
        var def = GearRules.Def(w, LeaderRules.Settings(w).Armour.Gear)!;
        var (attack, defense) = (w.AttackOf(s), w.DefenseOf(s));
        var piece = Armour(w);
        s.Soldier!.Gear.Add(piece);
        Assert.Equal(attack * def.Power, w.AttackOf(s), 6);
        Assert.Equal(defense + def.Armour, w.DefenseOf(s), 6);
        Assert.Contains("обладунок командира 100%", GearText.Of(w, s));
        GearRules.Struck(w, s);
        Assert.Equal(1 - def.Struck, piece.Condition, 6);
        piece.Condition = 0;
        Assert.Equal(attack, w.AttackOf(s), 6);
        Assert.Equal(defense + def.Armour * def.Defense, w.DefenseOf(s), 6);
    }

    [Fact]
    public void TheArmourGoesOnToTheNextLeaderButNotInAFight()
    {
        var f = Village();
        var w = f.World;
        var (squad, men) = (First(w), Soldiers(w));
        men[0].Soldier!.Gear.Add(Armour(w, 0.8));
        squad.Leader = men[3].Id.Value;
        var foe = w.AddEnemy("bandit", 0, men[0].Position + new Vec2(4, 0));
        LeaderRules.HandOver(w, squad);
        Assert.Equal(men[0], LeaderRules.Wearer(w, squad));
        w.RemoveEnemy(foe.Id);
        f.Run(1);
        Assert.Equal(men[3], LeaderRules.Wearer(w, squad));
        Assert.Equal(0.8, LeaderRules.PieceOf(w, men[3])!.Condition, 6);
        Assert.Null(LeaderRules.PieceOf(w, men[0]));
    }

    [Fact]
    public void AfterTheLeaderFallsItIsFoundOnTheFieldAndNeverGetsIntoTheStores()
    {
        var f = Village();
        var w = f.World;
        var (squad, men) = (First(w), Soldiers(w));
        men[0].Soldier!.Gear.Add(Armour(w));
        squad.Leader = men[0].Id.Value;
        w.Die(men[0], "bandit", 0);
        Assert.Contains(w.FieldGear, g => g.Piece.Item == LeaderRules.Settings(w).Armour.Gear);
        f.RunUntil(() => LeaderRules.Wearer(w, squad) is not null, Day(w) * 3);
        Assert.Equal(MoraleRules.Commander(w, squad), LeaderRules.Wearer(w, squad));
    }

    [Fact]
    public void TheArmourOfADischargedLeaderWaitsInTheChest()
    {
        var f = Village(soldiers: 1);
        var w = f.World;
        var man = Soldiers(w)[0];
        man.Soldier!.Gear.Add(Armour(w));
        f.Sim.Enqueue(new DisbandSoldierCommand(man.Id));
        f.Run(3);
        Assert.Equal(LeaderRules.Settings(w).Armour.Gear, Assert.Single(w.WornGear).Item);
        Assert.Equal("", GearText.Chest(w)); // nothing to mend
    }

    [Fact]
    public void ALeaderLooksLikeOneAndInArmourMoreSo()
    {
        var look = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), TestData.Defs);
        foreach (var race in TestData.Defs.Races)
        {
            var plain = PersonLooks.For(look, race.Id, Appearance.Masculine, 7, 3, look.Soldier("infantry"));
            var leader = PersonLooks.AsLeader(look, plain, armoured: false);
            var armoured = PersonLooks.AsLeader(look, plain, armoured: true);
            Assert.Contains(leader.Parts, p => p.Kind == "plume");
            Assert.Contains(armoured.Parts, p => p.Kind == "cuirass");
            Assert.Contains(armoured.Parts, p => p.Kind == "cloak");
            Assert.DoesNotContain(armoured.Parts, p => p.Kind == "tabard");
            Assert.Single(armoured.Parts, p => p.Kind == "helmet");
            Assert.True(armoured.HeightScale > plain.HeightScale);
            Assert.True(armoured.Parts.Count + 4 <= PersonDrawList.MaxLayers);
            Assert.Equal(armoured.Parts.OrderBy(p => p.Slot).Select(p => p.Slot), armoured.Parts.Select(p => p.Slot));
        }
    }

    // ----- Gathering -----

    [Fact]
    public void TheArmyGathersByTheBarracksAndMarchesTogether()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        men[0].Position = men[0].PreviousPosition = new(80, 20);
        var e = March(f);
        Assert.NotNull(e.Muster);
        var door = w.AccessPoint(First(w).Home)!.Value;
        Assert.InRange(e.Muster!.Value.DistanceTo(door), 0, 25);
        f.RunUntil(() => e.Marched, Day(w));
        Assert.All(men, s => Assert.InRange(s.Position.DistanceTo(e.Muster.Value), 0, 9));
        Assert.Equal(men.Count, men.Select(s => ((int)(s.Position.X * 2), (int)(s.Position.Y * 2))).Distinct().Count()); // each in their own place
        f.Run(8);
        var here = men.Where(s => w.GetSettler(s.Id) is not null).ToList();
        Assert.All(here, a => Assert.All(here, b => Assert.InRange(a.Position.DistanceTo(b.Position), 0, 14)));
        f.RunUntil(() => e.Phase == EmbassyPhase.Going, Day(w));
        Assert.Equal(6, e.People.Count);
    }

    [Fact]
    public void ItMarchesFedAndRestedAndTheRoadDoesNotStarveIt()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var food = w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed);
        foreach (var s in men) (s.Needs[food], s.Rest) = (0.15, 0.1);
        var e = March(f);
        f.RunUntil(() => e.Marched, Day(w) * 1.5);
        Assert.True(e.Marched);
        Assert.True(men.Average(s => s.Needs[food]) > 0.5, $"food {men.Average(s => s.Needs[food]):0.00}");
        Assert.True(men.Average(s => s.Rest) > 0.5, $"rest {men.Average(s => s.Rest):0.00}");
        var before = men.Select(s => (s.Needs[food], s.Rest)).ToList();
        f.Run(Day(w) * 0.05);
        Assert.Contains(men, s => w.GetSettler(s.Id) is not null);
        Assert.All(men.Zip(before), p => Assert.True(p.First.Needs[food] >= p.Second.Item1 - 1e-9 && p.First.Rest >= p.Second.Item2 - 1e-9)); // they live on what they carry, as beyond the map
    }

    [Fact]
    public void TheLeaderSpeaksToTheRanksAndTheHornSounds()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var (spoke, marched) = (0, 0);
        f.Sim.Events.Subscribe<LeaderSpoke>(_ => spoke++);
        f.Sim.Events.Subscribe<ArmyMarched>(_ => marched++);
        var e = March(f);
        var seen = false;
        f.RunUntil(() => { seen |= men.Count(s => s.Activity == SettlerActivity.SpeakingToRanks) == 1; return e.Marched; }, Day(w));
        Assert.True(seen);
        Assert.Equal((1, 1, true), (spoke, marched, e.Heartened));
        w.Weariness = 1;
        var bold = CampaignRules.Heart(w, men[0]);
        e.Heartened = false;
        Assert.True(bold > CampaignRules.Heart(w, men[0]));
    }

    [Fact]
    public void OnceTheWordIsSaidTheArmyMarchesWhoeverStrays()
    {
        // Bug (found by the end-to-end test): a man out of the ranks at the end of the speech kept the army standing there for hours.
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var e = March(f);
        f.RunUntil(() => e.SpeechEnds > 0, Day(w));
        var stray = men.First(s => s.Id != CampaignRules.Leader(w, e)!.Id);
        w.AbortPlan(stray); // he sets out for his place again, and never gets there
        var took = f.RunUntil(() =>
        {
            stray.Position = stray.PreviousPosition = e.Muster!.Value + new Vec2(25, 0);
            return e.Marched;
        }, 60);
        Assert.InRange(took, 0, w.Defs.Military.Leader.Speech.Time + 1);
        Assert.True(e.Heartened);
    }

    [Fact]
    public void ABenchFullOfIronIsClearedForTheOrder()
    {
        var f = Village(armorer: true);
        var w = f.World;
        var squad = First(w);
        var state = w.GetState(w.Buildings.First(b => b.DefId == "armorer").Id)!;
        state.StockLimit = 0; // no everyday work that would use it up
        state.Input!.Add("iron", state.Input.FreeSpace);
        foreach (var (res, n) in LeaderRules.Settings(w).Armour.Cost) w.AddToStorages(res, n, EconomyFixture.StorePos);
        f.Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, LeaderRules.Settings(w).Armour.Gear, true));
        f.RunUntil(() => LeaderRules.Wearer(w, squad) is not null, Day(w) * 4);
        Assert.True(w.StockTotal("iron") > 0);
    }

    [Fact]
    public void AWeaponIsMadeForTheLeaderToo()
    {
        var f = Village();
        var w = f.World;
        w.AddBuilding("weaponsmith", new(30, 40), 0, complete: true);
        w.AddToStorages("iron", 10, EconomyFixture.StorePos);
        w.AddToStorages("wood", 10, EconomyFixture.StorePos);
        var (squad, weapon) = (First(w), LeaderRules.Settings(w).Weapon);
        var leader = MoraleRules.Commander(w, squad)!;
        var before = w.AttackOf(leader);
        f.Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, weapon.Gear, true));
        f.Sim.StepOnce();
        Assert.Contains(weapon.Gear, squad.Orders);
        f.RunUntil(() => LeaderRules.PieceOf(leader, weapon) is not null, Day(w) * 4);
        Assert.Empty(squad.Orders);
        Assert.Equal(before * GearRules.Def(w, weapon.Gear)!.Power, w.AttackOf(leader), 0.5);
        Assert.Contains("зі своєю зброєю", LeaderText.Of(w, squad));
        // A militiaman fights with whatever is at hand: such a weapon is not for him.
        leader.Soldier = new SoldierInfo("militia", squad.Id);
        Assert.False(LeaderRules.Suits(w, leader, weapon));
        Assert.True(LeaderRules.Suits(w, leader, LeaderRules.Settings(w).Armour));
    }

    [Fact]
    public void ItDoesNotWaitForTheLastOnesForever()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var e = March(f);
        var waited = 0.0;
        while (!e.Marched && waited < Day(w))
        {
            men[0].Position = men[0].PreviousPosition = new(80, 20); // never gets there
            f.Run(0.1);
            waited += 0.1;
        }
        Assert.InRange(waited, Day(w) * w.Defs.Diplomacy.Campaign.MusterDays - 2, Day(w) * w.Defs.Diplomacy.Campaign.MusterDays + 2);
    }

    [Fact]
    public void AHandfulDoesNotGoAgainstATownAlone()
    {
        var f = Village();
        var w = f.World;
        var men = Soldiers(w);
        var e = March(f);
        f.RunUntil(() => e.Marched, Day(w));
        foreach (var s in men.Skip(2)) s.Health = 0.3; // struck down before they were out of sight
        f.RunUntil(() => w.Diplomacy.Embassies.Count == 0, Day(w) * 2);
        Assert.Empty(w.Diplomacy.Embassies);
        Assert.All(men, s => Assert.True(w.GetSettler(s.Id) is { Embassy: null }));
    }

    [Fact]
    public void ARecalledArmyGoesHome()
    {
        var f = Village();
        var w = f.World;
        var e = March(f);
        f.Run(2);
        CampaignRules.TurnBack(e);
        f.Run(2);
        Assert.Empty(w.Diplomacy.Embassies);
        Assert.All(Soldiers(w), s => Assert.Null(s.Embassy));
    }

    // ----- Charms -----

    [Fact]
    public void TheWifeGivesACharmAndHeIsBraver()
    {
        var f = Village();
        var w = f.World;
        var (man, wife) = (Soldiers(w)[2], w.Settlers.First(s => !s.IsSoldier));
        Wed(man, wife);
        var fear = MoraleRules.Fear(w, man);
        var e = March(f);
        f.RunUntil(() => e.Marched, Day(w));
        Assert.Equal(wife.Id.Value, man.Charm?.From);
        Assert.Single(w.Settlers, s => s.Charm is not null);
        Assert.Contains("оберіг", WarText.Of(w, man));
        man.Charm = null;
        man.Soldier!.Spirit = 1;
        fear = MoraleRules.Fear(w, man);
        man.Charm = new Charm(wife.Id.Value, wife.Name);
        Assert.Equal(fear * CharmRules.Settings(w).Holds, MoraleRules.Fear(w, man), 6);
        man.Soldier.Unpaid = 2;
        var with = CampaignRules.Heart(w, man);
        man.Charm = null;
        Assert.True(with > CampaignRules.Heart(w, man));
    }

    [Fact]
    public void TheCharmOfAFallenOneComesBackAndEasesTheGrief()
    {
        var w = Village().World;
        var (man, wife, other) = (Soldiers(w)[2], w.Settlers.First(s => !s.IsSoldier), Soldiers(w)[3]);
        Wed(man, wife);
        man.Charm = new Charm(wife.Id.Value, wife.Name);
        w.Die(man, "bandit", 1);
        Assert.Equal(man.Name, wife.Keepsake);
        Assert.Equal(w.Defs.Threats.Burial.GriefDays * CharmRules.Settings(w).Grief, wife.Grief, 6);
        Assert.Contains("Береже оберіг", WarText.Of(w, wife));
        // Nobody of the family is left: it goes to nobody.
        other.Charm = new Charm(9999, "Ніхто");
        w.Die(other, "bandit", 1);
        Assert.DoesNotContain(w.Settlers, s => s.Keepsake == other.Name && s != wife);
    }

    // ----- Saves -----

    [Fact]
    public void AllOfItIsSaved()
    {
        var sim = new GameSimulation(TestData.Defs, 7);
        var w = sim.World;
        var home = w.Buildings.First().Id;
        foreach (var s in w.Settlers.Take(4).ToList()) w.Enlist(s, "infantry", w.SquadFor(home));
        var (squad, men) = (First(w), Soldiers(w));
        squad.Leader = men[2].Id.Value;
        squad.Orders.Add("leader_weapon");
        men[1].Charm = new Charm(5, "Марта");
        men[3].Keepsake = "Гнат";
        men[2].Soldier!.Gear.Add(Armour(w, 0.7));
        var e = new Embassy { Id = 3, Faction = Foe, Purpose = EmbassyPurpose.Assault, Muster = new Vec2(4, 5), MusterEnds = 1.5, ReadyAt = 1.2, Marched = true, SpeechEnds = 1.3, Heartened = true };
        w.Diplomacy.Embassies.Add(e);
        var again = SaveFile.Load(w.Defs, SaveFile.Write(sim)).World;
        var q = First(again);
        Assert.Equal(men[2].Id.Value, q.Leader);
        Assert.Equal(["leader_weapon"], q.Orders);
        Assert.Equal(new Charm(5, "Марта"), again.GetSettler(men[1].Id)!.Charm);
        Assert.Equal("Гнат", again.GetSettler(men[3].Id)!.Keepsake);
        Assert.Equal(men[2].Id, LeaderRules.Wearer(again, q)!.Id);
        var army = Assert.Single(again.Diplomacy.Embassies);
        Assert.Equal((e.Muster, e.MusterEnds, e.ReadyAt, e.Marched, e.SpeechEnds, e.Heartened), (army.Muster, army.MusterEnds, army.ReadyAt, army.Marched, army.SpeechEnds, army.Heartened));
    }
}
