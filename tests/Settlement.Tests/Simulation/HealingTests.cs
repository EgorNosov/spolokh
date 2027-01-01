using System.Text.Json.Nodes;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Herbs, care that takes days, whoever stands in for the healer, sick beasts, soup, the fox trap and the leader's bell (stage С6, Б3).</summary>
public class HealingTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly HealingDef H = D.Building("healer").Healing!;
    private static readonly Vec2 HutPos = new(60, 60), HomePos = new(46, 84);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Hut) Village(int settlers, bool hired = true)
    {
        var f = new EconomyFixture(settlers, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 150, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 74), 0, complete: true);
        w.AddBuilding("house", HomePos, 0, complete: true);
        var hut = w.AddBuilding("healer", HutPos, 0, complete: true).Id;
        if (hired) f.RunUntil(() => w.GetState(hut)!.Workers.Count == 1, 60);
        return (f, hut);
    }

    private static Settler Healer(EconomyFixture f, BuildingId hut) => f.World.GetSettler(f.World.GetState(hut)!.Workers[0])!;
    private static Settler Other(EconomyFixture f, BuildingId hut) => f.World.Settlers.First(s => s.Workplace != hut);

    private static void Ail(Settler s, string id = "chill") => (s.Disease, s.DiseaseLeft) = (id, D.Disease(id).DurationDays);

    private static void Season(EconomyFixture f, string id) => f.World.Climate.Season = D.Seasons.ToList().FindIndex(s => s.Id == id);

    [Fact]
    public void TheHealerGathersHerbsForTheShelfAndTheStoresUntilThereAreEnough()
    {
        var (f, hut) = Village(3);
        var w = f.World;
        ClimateTests.SetClimate(w, "summer", "clear");
        f.RunUntil(() => Healer(f, hut).Activity == SettlerActivity.GatheringHerbs, Day);
        f.RunUntil(() => HealingRules.Stock(w) >= HealingRules.Wanted(w), Day * 3);
        Assert.True(w.GetState(hut)!.Input!.Amount("herbs") > 0);
        f.Run(60);
        Assert.InRange(HealingRules.Stock(w), HealingRules.Wanted(w) - 1, HealingRules.Wanted(w) + H.PerTrip);
        Assert.Contains($"із {HealingRules.Wanted(w)}", CareText.Hut(w, hut));
    }

    [Fact]
    public void NoHerbsGrowInWinter()
    {
        var (f, hut) = Village(2);
        Season(f, "winter");
        Assert.False(HealingRules.IsSeason(f.World));
        Assert.Contains("навесні", CareText.Hut(f.World, hut));
        Season(f, "summer");
        Assert.True(HealingRules.IsSeason(f.World));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CareTakesDaysAndHerbsMakeItQuicker(bool herbs)
    {
        var (f, hut) = Village(2);
        var w = f.World;
        if (herbs) w.AddToStorages("herbs", 10, EconomyFixture.StorePos);
        else Season(f, "winter");
        var s = Other(f, hut);
        Ail(s, "fever");
        f.RunUntil(() => s.CareLeft > 0, Day);
        Assert.Equal(herbs, s.CareHerbs);
        Assert.NotNull(s.Disease);
        Assert.False(WoundRules.NeedsHealer(s)); // till the next dose
        var (cure, harm) = HealingRules.Care(w, s);
        Assert.Equal(herbs ? (H.Cure, H.Harm) : (H.BareCure, H.BareHarm), (cure, harm));
        Assert.Contains(herbs ? "дала трави" : "трав бракує", CareText.Of(w, s));
        var left = s.DiseaseLeft;
        var from = f.Sim.GameSeconds;
        f.Run(20);
        Assert.Equal(cure, (left - s.DiseaseLeft) / ((f.Sim.GameSeconds - from) / Day), 1);
    }

    [Fact]
    public void ACureEndsTheCareToo()
    {
        var (f, hut) = Village(2);
        var s = Other(f, hut);
        Ail(s);
        (s.CareLeft, s.CareHerbs, s.CareQuality, s.Cared, s.SoupLeft) = (0.5, true, 1, true, 0.5);
        Assert.True(f.World.Cure(s));
        Assert.Equal((0, false, false, 0), (s.CareLeft, s.CareHerbs, s.Cared, s.SoupLeft));
    }

    [Fact]
    public void AWoundDressedWithoutHerbsClosesHalfAsMuchFaster()
    {
        var rules = D.Threats.Wounds;
        var full = rules.HealDays / rules.TreatedHealDays;
        Assert.Equal(1, WoundRules.HealingPace(rules, new Wound { Cause = "x" }));
        Assert.Equal(full, WoundRules.HealingPace(rules, new Wound { Cause = "x", Treated = true, Herbs = true }));
        Assert.Equal((1 + full) / 2, WoundRules.HealingPace(rules, new Wound { Cause = "x", Treated = true }));
    }

    [Fact]
    public void AnIllHealerTreatsNobodyButHerself()
    {
        var (f, hut) = Village(2);
        var w = f.World;
        w.AddToStorages("herbs", 10, EconomyFixture.StorePos);
        var (healer, other) = (Healer(f, hut), Other(f, hut));
        Ail(healer, "fever");
        Assert.Null(HealingRules.HealerAt(w, hut));
        Assert.Null(HealingRules.StandIn(w, hut));
        Assert.False(HealingRules.IsStaffed(w, hut));
        Ail(other);
        f.RunUntil(() => healer.CareLeft > 0, Day);
        Assert.Equal(0, other.CareLeft);
        Assert.Contains("лікувати нікому", CareText.Hut(w, hut));
    }

    [Fact]
    public void WhoeverKnowsTheHerbsStandsInAndDoesItLessWell()
    {
        var (f, hut) = Village(3);
        var w = f.World;
        w.AddToStorages("herbs", 10, EconomyFixture.StorePos);
        var healer = Healer(f, hut);
        var free = w.Settlers.Where(s => s.Id != healer.Id).ToList();
        var treated = new List<SettlerTreated>();
        f.Sim.Events.Subscribe<SettlerTreated>(treated.Add);
        free[0].Herbalist = true;
        Ail(healer, "fever");
        f.Sim.Events.Publish(new SettlerFellSick(healer.Id, "fever", SicknessCause.Strangers));
        f.Run(0.2);
        Assert.Contains(w.EventLog, e => e.EventId == "healer_sick" && e.Text.Contains(free[0].Name));
        Assert.Equal(free[0].Id, HealingRules.StandIn(w, hut)!.Id);
        Ail(free[1]);
        f.RunUntil(() => free[1].CareLeft > 0, Day);
        Assert.Equal(H.StandIn, free[1].CareQuality);
        Assert.Equal(1 + (H.Cure - 1) * H.StandIn, HealingRules.Care(w, free[1]).Cure, 6);
        Assert.Contains(treated, t => t.Id == free[1].Id && t.By == free[0].Id && t.Herbs);
    }

    [Fact]
    public void TheHealerGivesHerbsToSickBeasts()
    {
        var (f, hut) = Village(1);
        var w = f.World;
        w.AddToStorages("herbs", 10, EconomyFixture.StorePos);
        var pen = w.AddBuilding("pen", new Vec2(90, 60), 0, complete: true).Id;
        var cows = new[] { Cow(f, pen), Cow(f, pen) };
        foreach (var c in cows) c.Sick = D.Livestock.Murrain.Days;
        f.RunUntil(() => cows.All(c => c.CareLeft > 0), Day);
        Assert.Contains(w.EventLog, e => e.EventId == "beasts_treated");
        var (left, from) = (cows[0].Sick, f.Sim.GameSeconds);
        f.Run(20);
        Assert.Equal(H.BeastCure, (left - cows[0].Sick) / ((f.Sim.GameSeconds - from) / Day), 1);
        Assert.Contains("дала їй трави", LivestockText.Of(w, cows[0], f.Sim.GameSeconds / Day));
    }

    private static Animal Cow(EconomyFixture f, BuildingId pen, Vec2? at = null)
    {
        var l = f.World.Livestock;
        var a = new Animal(l.NextId, "cow", Sex.Female, f.Sim.GameSeconds / Day - 60, at ?? f.World.AccessPoint(pen)!.Value) { Pen = pen, Satiety = 0.9 };
        l.Animals[l.NextId++] = a;
        return a;
    }

    [Fact]
    public void HotSoupHelpsAgainstACold()
    {
        var (f, hut) = Village(2);
        var w = f.World;
        w.AddToStorages("meat", 5, EconomyFixture.StorePos);
        var s = Other(f, hut);
        f.RunUntil(() => s.Home is not null, 60);
        Ail(s);
        (s.CareLeft, s.CareQuality, s.Cared) = (3, 1, true); // no need of the healer just now
        for (var i = 0; i < s.Needs.Length; i++) s.Needs[i] = 0.95;
        s.Needs[D.NeedIndex(D.NeedSettings.FoodNeed)] = 0.7;
        s.Rest = 1;
        f.RunUntil(() => s.SoupLeft > 0, Day);
        Assert.Equal(4, w.StockTotal("meat"));
        Assert.Equal(D.Threats.Sickness.Soup.Cure, HealingRules.Soup(w, s));
        Assert.Contains("юшка", CareText.Of(w, s));
        s.Disease = "flux";
        Assert.Equal(1, HealingRules.Soup(w, s));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1e-9)]
    public void AFoxMayFallIntoATrapAndItsFurMakesAHat(double chance)
    {
        var defs = TestData.With(s => s with { Buildings = s.Buildings.Select(b => b.Trap is null ? b : b with { Trap = b.Trap with { Chance = chance } }).ToList() });
        var f = new EconomyFixture(2, wood: 0, stone: 0, forest: false, defs: defs);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddBuilding("house", HomePos, 0, complete: true);
        var home = w.AddBuilding("house", new Vec2(70, 90), 0, complete: true).Id;
        var trap = w.AddBuilding("fox_trap", new Vec2(70, 80), 0, complete: true).Id;
        var l = w.Livestock;
        var hen = new Animal(l.NextId, "hen", Sex.Female, -60, w.AccessPoint(home)!.Value) { Pen = home, Satiety = 0.9 };
        l.Animals[l.NextId++] = hen;
        f.RunUntil(() => Math.Abs(w.DayPosition(f.Sim.GameSeconds) - 0.1) < 0.002, Day + 5);
        Assert.True(Settlement.Simulation.Systems.LivestockSystem.StartFox(w, hen));
        l.Fox!.Position = new Vec2(70, 82);
        f.Run(0.3);
        Assert.Equal(w.Day, w.GetState(trap)!.SprungDay); // one try a night
        Assert.Equal(chance < 1, l.Fox is not null);
        if (chance < 1) { Assert.DoesNotContain(w.Settlers, s => s.FurHat); return; }
        Assert.Equal(1, w.GetState(trap)!.Caught);
        var owner = w.Settlers.Single(s => s.FurHat);
        Assert.True(w.NeedFactor(owner, "warmth") < w.NeedFactor(w.Settlers.First(s => !s.FurHat), "warmth"));
        Assert.Contains(w.EventLog, e => e.EventId == "fox_trapped" && e.Text.Contains(owner.Name));
    }

    [Fact]
    public void ABellCostsIronAndBringsTheHerdHomeFaster()
    {
        double Home(bool bell)
        {
            var (f, _) = Village(0, hired: false);
            var w = f.World;
            var pen = w.AddBuilding("pen", new Vec2(90, 60), 0, complete: true).Id;
            var cow = Cow(f, pen, new Vec2(40, 100));
            if (bell)
            {
                f.Sim.Enqueue(new HangBellCommand(pen));
                f.Run(0.2);
                Assert.False(HerdRules.HasBell(w, pen)); // no iron
                w.AddToStorages("iron", 2, EconomyFixture.StorePos);
                f.Sim.Enqueue(new HangBellCommand(pen));
                f.Run(0.2);
                Assert.True(HerdRules.HasBell(w, pen));
                Assert.Equal(1, w.StockTotal("iron"));
                Assert.Equal(cow, HerdRules.LeaderOf(w, pen));
                Assert.Contains("дзвіночок", LivestockText.Of(w, cow, 1));
            }
            ClimateTests.SetClimate(w, "summer", "storm");
            return f.RunUntil(() => cow.Position.DistanceTo(w.AccessPoint(pen)!.Value) < 8, 200);
        }
        Assert.True(Home(true) < Home(false) * 0.85);
    }

    [Fact]
    public void AllOfItIsSavedAndOlderGamesGetAShelf()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 5);
        var w = sim.World;
        var hut = w.AddBuilding("healer", w.Map.StartPosition + new Vec2(0, 24), 0, complete: true).Id;
        w.GetState(hut)!.Input!.Add("herbs", 4);
        (w.GetState(hut)!.LeaderBell, w.GetState(hut)!.SprungDay, w.GetState(hut)!.Caught) = (true, 3, 2);
        var s = w.Settlers.First();
        Ail(s);
        (s.CareLeft, s.CareHerbs, s.CareQuality, s.Cared, s.SoupLeft, s.FurHat) = (0.4, true, 0.7, true, 0.6, true);
        var back = SaveFile.Load(D, SaveFile.Write(sim)).World;
        var r = back.GetSettler(s.Id)!;
        Assert.Equal((0.4, true, 0.7, true, 0.6, true), (r.CareLeft, r.CareHerbs, r.CareQuality, r.Cared, r.SoupLeft, r.FurHat));
        var state = back.GetState(hut)!;
        Assert.Equal((4, true, 3L, 2), (state.Input!.Amount("herbs"), state.LeaderBell, state.SprungDay, state.Caught));

        w.GetState(hut)!.Input = null;
        w.GetState(hut)!.Output = null;
        Assert.Equal(H.Shelf, SaveFile.Load(D, SaveFile.Write(sim)).World.GetState(hut)!.Input!.Capacity);

        var old = JsonNode.Parse("""{"World":{"Settlers":[{"Wound":{"Treated":true}},{"Wound":{"Treated":false}},{"Wound":null}]}}""")!.AsObject();
        SaveFile.Migrate(43, old);
        Assert.True(old["World"]!["Settlers"]![0]!["Wound"]!["Herbs"]!.GetValue<bool>());
        Assert.Null(old["World"]!["Settlers"]![1]!["Wound"]!["Herbs"]);
    }

    [Fact]
    public void TheSickCoughNowAndThenAndTheWellDoNot()
    {
        var coughs = new Coughs { Every = 8, Lasts = 0.5, Of = new() { ["chill"] = ["sneeze", "cough"] } };
        var turns = new HashSet<long>();
        var (loud, sounds) = (0, new HashSet<string>());
        for (var t = 0.0; t < 800; t += 0.1)
        {
            Assert.Null(coughs.At(null, 7, t));
            Assert.Null(coughs.At("flux", 7, t));
            if (coughs.At("chill", 7, t) is not { } c) continue;
            loud++;
            turns.Add(c.Turn);
            sounds.Add(c.Sound);
            Assert.InRange(c.Through, 0, 1);
        }
        Assert.InRange(turns.Count, 97, 102);
        Assert.InRange(loud / 8000.0, 0.05, 0.075);
        Assert.Equal(2, sounds.Count);
    }

    [Fact]
    public void AWarningBeforeWinterWhenHerbsAreFew()
    {
        var (f, hut) = Village(3);
        var w = f.World;
        w.ThreatsEnabled = true;
        w.GetState(hut)!.Input!.TakeUnreserved("herbs", 99);
        w.TakeFromStorages("herbs", 99, HutPos);
        bool Told() => Advisor.All(w).Any(a => a.Id == "herbs");
        var ahead = HayRules.Of(w).DaysToWinter;
        Assert.Equal(ahead is > 0 and <= 12, Told());
        w.AddToStorages("herbs", 10, EconomyFixture.StorePos);
        Assert.False(Told());
    }

    [Fact]
    public void BadValuesAreRefused()
    {
        void Refused(Func<BuildingDef, BuildingDef> change, string word)
        {
            Assert.Contains(word, Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Buildings = s.Buildings.Select(change).ToList() })).Message);
        }
        Refused(b => b.Healing is null ? b : b with { Healing = b.Healing with { Herb = "grass" } }, "herb");
        Refused(b => b.Trap is null ? b : b with { Trap = new TrapDef { Reach = 5, Chance = 0 } }, "trap");
    }
}
