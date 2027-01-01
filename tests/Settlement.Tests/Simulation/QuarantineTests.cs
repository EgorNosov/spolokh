using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>The sick in bed, neighbours who feed them, the house for the sick, the closed settlement and outbreaks (stage С6, Б4).</summary>
public class QuarantineTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly QuarantineSettings Q = D.Threats.Sickness.Quarantine;
    private static readonly int Food = D.NeedIndex("food"), Water = D.NeedIndex("water"), Warmth = D.NeedIndex("warmth");
    private const double Day = 300;

    /// <summary>Two houses, a well and bread; nobody falls sick by itself.</summary>
    private static EconomyFixture Village(int settlers, DefDatabase? defs = null)
    {
        var f = new EconomyFixture(settlers, wood: 0, stone: 0, forest: false, defs: defs);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 200, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 74), 0, complete: true);
        w.AddBuilding("house", new Vec2(46, 84), 0, complete: true);
        w.AddBuilding("house", new Vec2(64, 84), 0, complete: true);
        ClimateTests.SetClimate(w, "summer", "clear");
        f.RunUntil(() => w.Settlers.All(s => s.Home is not null), 30);
        return f;
    }

    private static BuildingId SickHouse(EconomyFixture f) => f.World.AddBuilding("sickhouse", new Vec2(74, 60), 0, complete: true).Id;
    private static void Ail(Settler s, string id = "fever", double days = 9) => (s.Disease, s.DiseaseLeft) = (id, days);

    [Fact]
    public void TheSickLieAtHomeAndDoNoWork()
    {
        var f = Village(3);
        var w = f.World;
        var s = w.Settlers.First();
        Ail(s, "flux");
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) == s.Home, 60);
        w.AddBuilding("house", new Vec2(20, 90), 0);
        w.AddToStorages("wood", 100, EconomyFixture.StorePos);
        var worked = false;
        f.RunUntil(() => { worked |= s.Activity is SettlerActivity.Building or SettlerActivity.DeliveringMaterials or SettlerActivity.FetchingMaterials; return false; }, Day / 2, fail: false);
        Assert.False(worked);
        Assert.Contains("Лежить удома", CareText.Of(w, s));
    }

    [Fact]
    public void NeighboursBringFoodAndWaterToTheBed()
    {
        var f = Village(4);
        var w = f.World;
        var s = w.Settlers.First();
        Ail(s, "flux");
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) is not null, 60);
        (s.Needs[Food], s.Needs[Water]) = (0.35, 0.35);
        var rose = false;
        f.RunUntil(() =>
        {
            rose |= s.Activity is SettlerActivity.Eating or SettlerActivity.GettingSupplies or SettlerActivity.Visiting;
            return s.Needs[Food] > 0.6 && s.Needs[Water] > 0.6;
        }, 150);
        Assert.False(rose);
        Assert.Equal(2, w.Settlers.Sum(x => x.SickServed));
        Assert.All(w.Settlers, x => Assert.DoesNotContain(x.Reservations, r => r.Kind == ReservationKind.Care && x.Plan.Count == 0));
        Assert.Equal(w.Buildings.First(b => b.DefId == "well").Id, s.DrankAt);
    }

    /// <summary>Those in bed would freeze otherwise, and get up to fetch the wood.</summary>
    [Fact]
    public void NeighboursKeepTheHearthOfTheSickBurning()
    {
        var f = Village(3);
        var w = f.World;
        w.AddToStorages("firewood", 40, EconomyFixture.StorePos);
        var s = w.Settlers.First();
        Ail(s, "flux");
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) == s.Home, 60);
        s.Needs[Warmth] = 0.38;
        f.RunUntil(() => s.Needs[Warmth] > 0.6, Day / 2);
        Assert.Contains(w.Settlers, o => o.Id != s.Id && o.SickServed > 0);
        Assert.True(w.GetState(s.Home!.Value)!.HearthUntil > f.Sim.Clock.CurrentTick);
    }

    [Fact]
    public void OnePotFeedsTheWholeRoom()
    {
        var f = Village(6);
        var w = f.World;
        var ward = SickHouse(f);
        var sick = w.Settlers.Take(3).ToList();
        foreach (var s in sick) Ail(s);
        f.RunUntil(() => sick.All(s => QuarantineRules.LiesAt(w, s) == ward), 90);
        foreach (var s in w.Settlers) s.Needs[Food] = s.Needs[Water] = 1;
        foreach (var s in sick) s.Needs[Food] = 0.3;
        f.RunUntil(() => sick.All(s => s.Needs[Food] > 0.6), 150);
        Assert.Equal(3, w.Settlers.Max(x => x.SickServed));
    }

    [Fact]
    public void WithNobodyToHelpTheSickOneGetsUp()
    {
        var f = Village(1);
        var s = f.World.Settlers.Single();
        Ail(s, "flux");
        f.RunUntil(() => QuarantineRules.LiesAt(f.World, s) is not null, 60);
        s.Needs[Food] = (Q.RisesBelow + Q.NeighbourBelow) / 2;
        s.Needs[Water] = 1;
        f.Run(10);
        Assert.Equal(SettlerActivity.Recovering, s.Activity);
        s.Needs[Food] = Q.RisesBelow - 0.01;
        f.RunUntil(() => s.Needs[Food] > 0.5, 90);
        Assert.Equal(0, s.SickServed);
    }

    [Fact]
    public void WithoutAnyBedTheSickWorkOnSlowly()
    {
        var f = new EconomyFixture(settlers: 2, stone: 0, forest: false);
        f.World.ThreatsEnabled = false;
        foreach (var s in f.World.Settlers) Ail(s, "chill");
        Assert.All(f.World.Settlers, s => Assert.Contains("Лягти ніде", CareText.Of(f.World, s)));
        var site = f.World.AddBuilding("house", new Vec2(50, 80), 0).Id;
        f.RunUntil(() => f.World.IsComplete(site), Day * 3);
        foreach (var s in f.World.Settlers) Ail(s, "chill");
        f.RunUntil(() => f.World.Settlers.All(s => QuarantineRules.LiesAt(f.World, s) == site), 60);
    }

    [Fact]
    public void NobodyComesTwiceForTheSame()
    {
        var f = Village(3);
        var w = f.World;
        var s = w.Settlers.First();
        Ail(s, "flux");
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) is not null, 60);
        s.Needs[Water] = 0.35;
        f.RunUntil(() => w.Settlers.Any(x => x.Reservations.Any(r => r.Kind == ReservationKind.Care)), 60);
        Assert.True(QuarantineRules.IsServed(w, s.Home!.Value, "water"));
        Assert.Contains("несе", CareText.Of(w, s));
        w.Cure(s);
        f.RunUntil(() => !w.Settlers.Any(x => x.Reservations.Any(r => r.Kind == ReservationKind.Care)), 60); // it has got well: nothing is held for it
    }

    // ----- The house for the sick -----

    [Fact]
    public void TheSickGoToTheHouseForThemAndGoHomeWell()
    {
        var f = Village(3);
        var w = f.World;
        var ward = SickHouse(f);
        var s = w.Settlers.First();
        Ail(s);
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) == ward, 90);
        Assert.Contains("1 із 6", CareText.Ward(w, ward));
        Assert.Contains("рідних не заражає", CareText.Of(w, s));
        w.Cure(s);
        Assert.Null(s.Ward);
        Assert.Contains("0 із 6", CareText.Ward(w, ward));
    }

    [Fact]
    public void ItsBedsAreForTheHomelessFirstThenForTheMostCatching()
    {
        var f = Village(8);
        var w = f.World;
        var people = w.Settlers.ToList();
        foreach (var s in people.Take(5)) Ail(s, "chill");
        Ail(people[5]);
        Ail(people[6], "chill");
        Ail(people[7], "chill");
        w.GetState(people[7].Home!.Value)!.Residents.Remove(people[7].Id);
        people[7].Home = null;
        foreach (var h in w.Buildings.Where(b => b.DefId == "house").ToList()) w.GetState(h.Id)!.Residents.AddRange(Enumerable.Range(900, 9).Select(i => new SettlerId(i))); // no bed free
        var ward = SickHouse(f);
        f.Run(2);
        Assert.Equal(D.Building("sickhouse").SickBeds, QuarantineRules.PatientsIn(w, ward).Count());
        Assert.Equal(ward, people[5].Ward);
        Assert.Equal(ward, people[7].Ward);
    }

    [Fact]
    public void WithoutTheHouseTheyLieAtHomeAgain()
    {
        var f = Village(2);
        var w = f.World;
        var ward = SickHouse(f);
        var s = w.Settlers.First();
        Ail(s);
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) == ward, 90);
        w.RemoveBuilding(ward);
        f.RunUntil(() => QuarantineRules.LiesAt(w, s) == s.Home, 120);
        Assert.Null(s.Ward);
    }

    // ----- Contagion -----

    [Fact]
    public void BehindTheDoorItIsCaughtOnlyByThoseOfTheHouse()
    {
        var f = Village(8);
        var w = f.World;
        var sick = w.Settlers.First();
        var mate = w.Settlers.First(s => s.Id != sick.Id && s.Home == sick.Home);
        var other = w.Settlers.First(s => s.Home != sick.Home);
        Ail(sick);
        other.Position = sick.Position;
        Assert.True(QuarantineRules.Meets(w, sick, other, 6)); // still about
        f.RunUntil(() => QuarantineRules.LiesAt(w, sick) is not null, 60);
        other.Position = sick.Position;
        w.AbortPlan(other);
        Assert.False(QuarantineRules.Meets(w, sick, other, 6));
        Assert.True(QuarantineRules.Meets(w, sick, mate, 6));
        // Whoever comes in to serve is in danger for as long as it stays.
        other.Plan.Add(new TaskStep(StepKind.Serve) { Building = sick.Home });
        (other.StepIndex, other.StepStarted) = (0, true);
        Assert.True(QuarantineRules.Meets(w, sick, other, 6));
        w.AbortPlan(other);
        // In the house for the sick it is no danger to its family.
        var ward = SickHouse(f);
        f.RunUntil(() => QuarantineRules.LiesAt(w, sick) == ward, 90);
        mate.Position = sick.Position;
        w.AbortPlan(mate);
        Assert.False(QuarantineRules.Meets(w, sick, mate, 6));
    }

    // ----- Shut off -----

    [Fact]
    public void AClosedSettlementTakesNoNewcomers()
    {
        var f = Village(3);
        var w = f.World;
        w.LastArrivalDay = -100;
        w.AddToStorages("bread", 400, EconomyFixture.StorePos);
        f.Sim.Enqueue(new SetClosedCommand(true));
        f.Run(Day / 2);
        Assert.Equal(3, w.SettlerCount);
        Assert.Contains(w.EventLog, e => e.EventId == "closed");
        Assert.False(Settlement.Simulation.Systems.EventSystem.CanHappen(w, D.Threats.Events.First(e => e.Kind == ThreatKind.Migrants)));
        f.Sim.Enqueue(new SetClosedCommand(false));
        f.RunUntil(() => w.SettlerCount > 3, Day);
    }

    [Fact]
    public void MerchantsTurnRoundAndComeAgainWhenItIsOpen()
    {
        var f = new EconomyFixture(settlers: 0, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.Diplomacy.Factions.Clear();
        w.CompleteResearch("commerce");
        w.AddBuilding("trading_post", new Vec2(70, 80), 0, complete: true);
        w.LastCaravanDay = -100;
        ClimateTests.SetClimate(w, "summer");
        f.Run(5);
        var caravan = Assert.Single(w.Caravans);
        f.Sim.Enqueue(new SetClosedCommand(true));
        f.Run(1);
        Assert.Equal(CaravanPhase.Leaving, caravan.Phase);
        Assert.Contains(w.EventLog, e => e.EventId == "turned_back");
        f.RunUntil(() => w.Caravans.Count == 0, 200);
        w.LastCaravanDay = -100;
        f.Run(20);
        Assert.Empty(w.Caravans);
        f.Sim.Enqueue(new SetClosedCommand(false));
        f.Run(1);
        Assert.Single(w.Caravans);
    }

    private static EconomyFixture Quiet() => new(settlers: 0, defs: TestData.With(s => s with { Diplomacy = s.Diplomacy with { RequestChancePerDay = 0, OfferChancePerDay = 0, FactionWarChancePerDay = 0 } }));

    [Fact]
    public void AnEnvoyTurnedAwayIsOffendedAndHisMessageUnheard()
    {
        var f = Quiet();
        var w = f.World;
        var faction = w.Diplomacy.Get("lypova")!;
        var envoy = PartyRules.Spawn(w, faction, PartyKind.Envoy, 1);
        envoy.Request = new DiplomaticRequest { Faction = faction.Id, Kind = RequestKind.Goods, Resource = "bread", Amount = 10 };
        f.Sim.Enqueue(new SetClosedCommand(true));
        f.RunUntil(() => envoy.Phase == PartyPhase.Returning, 600);
        f.Run(1);
        Assert.Empty(w.Diplomacy.Requests);
        var deed = Assert.Single(faction.Deeds, d => d.Kind == DeedKind.TurnedAway);
        Assert.Equal(w.Defs.Diplomacy.TurnedAwayAttitude, deed.Change);
        Assert.Contains("не впустили", FactionWords.Deed(w, deed));
    }

    [Fact]
    public void ADoorShutToTheTributeCollectorsIsARefusal()
    {
        var f = Quiet();
        var w = f.World;
        w.ThreatsEnabled = true;
        var horde = w.Diplomacy.Get("orda")!;
        var envoy = PartyRules.Spawn(w, horde, PartyKind.Envoy, 1);
        envoy.Request = new DiplomaticRequest { Faction = horde.Id, Kind = RequestKind.Tribute, Resource = "bread", Amount = 10 };
        w.ClosedSince = 0;
        f.RunUntil(() => envoy.Phase == PartyPhase.Returning, 600);
        Assert.Contains(horde.Deeds, d => d.Kind == DeedKind.TributeRefused);
        Assert.True(w.Diplomacy.Journeys.Any(j => j.Faction == horde.Id && j.Kind == PartyKind.Band), $"{horde.Strength} {w.ThreatsEnabled} {w.Difficulty.RaidSize}");
    }

    [Fact]
    public void OnlyAGuestWhoHealsIsLetIn()
    {
        var f = Quiet();
        var w = f.World;
        w.ClosedSince = 0;
        foreach (var def in w.Defs.Factions.Where(x => x.Specialist is not null))
            Assert.Equal(def.Specialist is { Treats: <= 0, Herbalist: false }, DiplomacyRules.TurnedAway(w, new Party { Faction = def.Id, Kind = PartyKind.Guest }));
        Assert.Contains(w.Defs.Factions, x => x.Specialist is { Treats: > 0 });
    }

    [Fact]
    public void TheWanderingHerderGoesAway()
    {
        var f = Village(2);
        var w = f.World;
        w.Livestock.DroverCalled = true;
        f.RunUntil(() => w.Livestock.Drover is not null, 30);
        f.Run(5);
        w.ClosedSince = w.Day;
        f.Run(1);
        Assert.Equal(DroverPhase.Leaving, w.Livestock.Drover!.Phase);
        f.RunUntil(() => w.Livestock.Drover is null, 300);
        w.Livestock.DroverCalled = true;
        f.Run(20);
        Assert.Null(w.Livestock.Drover);
    }

    // ----- Outbreaks, the chronicle, nicknames, saves -----

    [Fact]
    public void AnOutbreakIsRememberedAndNamesTheYear()
    {
        var f = Village(8);
        var w = f.World;
        var people = w.Settlers.ToList();
        foreach (var s in people.Take(Q.OutbreakLeast - 1)) Ail(s);
        f.Run(2);
        Assert.Null(w.Outbreak);
        Ail(people[Q.OutbreakLeast - 1]);
        f.Run(2);
        Assert.Equal("fever", w.Outbreak!.Disease);
        Assert.Contains(w.EventLog, e => e is { EventId: "plague:fever", Major: true, Bad: true });
        Assert.DoesNotContain(Advisor.All(w), a => a.Building == "sickhouse"); // nobody caught it from another
        people[0].SickFrom = SicknessCause.Neighbour;
        Assert.Contains(Advisor.All(w), a => a.Building == "sickhouse");
        for (var i = 0; i < Q.Deadly; i++) w.Die(people[i], "fever", 0);
        foreach (var s in people.Skip(Q.Deadly)) w.Cure(s);
        f.Run(2);
        Assert.Null(w.Outbreak);
        Assert.Contains(w.EventLog, e => e.EventId == "plague_dead" && e.Text.Contains($"померло: {Q.Deadly}"));
        var look = Presentation.InterfaceTests.Catalog.Interface;
        Assert.Equal("Рік пошесті", YearBook.NameOf(w, 1, look.YearNames, look.QuietYear));
    }

    [Fact]
    public void WhoeverCaredForTheSickOftenGetsAName()
    {
        var f = Village(2);
        var s = f.World.Settlers.First();
        var def = D.Population.Nicknames.First(n => n.Id == "nurse");
        s.SickServed = (int)def.From - 1;
        Assert.False(NicknameRules.Fits(f.World, s, def));
        s.SickServed++;
        Assert.True(NicknameRules.Fits(f.World, s, def));
    }

    [Fact]
    public void TheAdvisorSpeaksOfTheClosedSettlement()
    {
        var f = Village(2);
        var w = f.World;
        w.ClosedSince = w.Day - 5;
        Assert.Contains(Advisor.All(w), a => a.Id == "open");
        Ail(w.Settlers.First());
        Assert.DoesNotContain(Advisor.All(w), a => a.Id == "open");
        Assert.True(CareText.OffersClosing(w));
        w.ClosedSince = null;
        w.Cure(w.Settlers.First());
        Assert.False(CareText.OffersClosing(w));
    }

    [Fact]
    public void ItIsAllSaved()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 5);
        var w = sim.World;
        var at = w.Map.StartPosition;
        var spot = Enumerable.Range(0, 400).Select(i => at + new Vec2(Math.Cos(i * 0.7), Math.Sin(i * 0.7)) * (14 + i * 0.15)).First(p => w.CheckBuildingPlacement("sickhouse", p, 0) == PlacementError.None);
        var ward = w.AddBuilding("sickhouse", spot, 0, complete: true).Id;
        w.Day = 1;
        var ill = w.Settlers.Take(Q.OutbreakLeast).ToList();
        foreach (var x in ill) Ail(x, "flux");
        void Run(int ticks) { for (var i = 0; i < ticks; i++) sim.StepOnce(); }
        for (var i = 0; i < 1200 && !ill.All(x => QuarantineRules.LiesAt(w, x) == ward); i++) sim.StepOnce();
        foreach (var x in ill) x.Needs[Food] = 0.3;
        for (var i = 0; i < 1200 && !w.Settlers.Any(x => x.Reservations.Any(r => r.Kind == ReservationKind.Care)); i++) sim.StepOnce();
        Assert.Contains(w.Settlers, x => x.Reservations.Any(r => r.Kind == ReservationKind.Care));
        w.ClosedSince = w.Day;
        w.Settlers.Last().SickServed += 7;
        var copy = SaveFile.Load(D, SaveFile.Write(sim));
        var v = copy.World;
        Assert.Equal((w.ClosedSince, "flux", w.Outbreak!.Sick), (v.ClosedSince, v.Outbreak!.Disease, v.Outbreak.Sick));
        Assert.Equal(ill.Count, QuarantineRules.PatientsIn(v, ward).Count());
        Run(900);
        for (var i = 0; i < 900; i++) copy.StepOnce();
        Assert.Equal(w.Settlers.Select(x => (x.Position, x.Needs[Food], x.SickServed)), v.Settlers.Select(x => (x.Position, x.Needs[Food], x.SickServed)));
        Assert.Contains(w.Settlers, x => x.SickServed is > 0 and not 7);
    }
}
