using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.Persistence;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Tests.Simulation;

/// <summary>Wolves, robbers, murrain, the fox, hungry pigs, cocks and pups (stage С5, Х6).</summary>
public class HerdTroubleTests
{
    private static readonly DefDatabase D = TestData.Defs;
    private static readonly LivestockSettings L = D.Livestock;
    private static readonly Vec2 PenPos = new(80, 60), HomePos = new(46, 50);
    private const double Day = 300;

    private static (EconomyFixture F, BuildingId Pen) Farm(int settlers = 0, int level = 1)
    {
        var f = new EconomyFixture(settlers: settlers, wood: 0, stone: 0, forest: false);
        var w = f.World;
        w.ThreatsEnabled = false;
        w.AddToStorages("bread", 200, EconomyFixture.StorePos);
        w.AddBuilding("well", new Vec2(30, 74), 0, complete: true);
        var pen = w.AddBuilding("pen", PenPos, 0, complete: true).Id;
        w.GetState(pen)!.Level = level;
        return (f, pen);
    }

    private static double Now(EconomyFixture f) => f.Sim.GameSeconds / Day;

    private static Animal Add(EconomyFixture f, string kind, BuildingId home, Sex sex = Sex.Female, double? age = null, Vec2? at = null)
    {
        var l = f.World.Livestock;
        var def = L.Kinds.First(k => k.Id == kind);
        var a = new Animal(l.NextId, kind, sex, Now(f) - (age ?? def.AdultDays + 5), at ?? f.World.AccessPoint(home) ?? PenPos) { Pen = home, Satiety = 0.9 };
        l.Animals[l.NextId++] = a;
        return a;
    }

    private static Raid Band(EconomyFixture f, string enemy, int count, Vec2 at, Vec2? exit = null)
    {
        var w = f.World;
        var raid = w.StartRaid(D.Threats.Events.FirstOrDefault(e => e.Enemy == enemy)?.Id ?? enemy, enemy, exit ?? new Vec2(118, 60), 0, f.Sim.GameSeconds);
        for (var i = 0; i < count; i++) raid.Members.Add(w.AddEnemy(enemy, raid.Id, at + new Vec2(0, i * 1.5)).Id);
        raid.InitialCount = count;
        return raid;
    }

    private static List<AnimalLost> Losses(EconomyFixture f)
    {
        var lost = new List<AnimalLost>();
        f.Sim.Events.Subscribe<AnimalLost>(lost.Add);
        return lost;
    }

    private static void Hour(EconomyFixture f, double hour) => f.RunUntil(() => Math.Abs(f.World.DayPosition(f.Sim.GameSeconds) - hour) < 0.002, Day + 5);

    // ----- Wolves -----

    [Fact]
    public void WolvesKillAnUnguardedAnimalAndGoWhenTheyAreFull()
    {
        var (f, pen) = Farm();
        var sheep = Enumerable.Range(0, 4).Select(_ => Add(f, "sheep", pen)).ToList();
        var lost = Losses(f);
        var raid = Band(f, "wolf", 2, new Vec2(100, 60));
        f.RunUntil(() => f.World.EnemyCount == 0, Day);
        Assert.NotEmpty(lost);
        Assert.All(lost, x => Assert.Equal(AnimalLost.Beasts, x.Cause));
        Assert.InRange(sheep.Count(a => f.World.Livestock.Animals.ContainsKey(a.Id)), 1, 3); // a pack does not kill all there are
        Assert.True(raid.Fed >= L.Beasts.Fill * 2);
        Assert.Contains(f.World.EventLog, e => e.Text.Contains("Вовки задерли"));
    }

    [Fact]
    public void ARoofADogAndPeopleKeepWolvesOff()
    {
        var (f, pen) = Farm(level: 2);
        var w = f.World;
        var cow = Add(f, "cow", pen);
        Band(f, "wolf", 1, new Vec2(100, 60));
        var wolf = w.Enemies.First();
        var def = D.Enemy("wolf");
        Assert.True(HerdRules.IsUnderRoof(w, cow) == (HerdThreats.Prey(w, wolf, def, Now(f)) is null));
        cow.Position = cow.PreviousPosition = PenPos + new Vec2(14, 0);
        Assert.Same(cow, HerdThreats.Prey(w, wolf, def, Now(f)));
        // Two grown dogs of the houses within earshot, or a dog and a man.
        var home = w.AddBuilding("house", HomePos, 0, complete: true).Id;
        var dog = Add(f, "dog", home, at: cow.Position + new Vec2(8, 0));
        Assert.Same(cow, HerdThreats.Prey(w, wolf, def, Now(f)));
        var man = w.AddSettler("human", cow.Position + new Vec2(2, 2), null);
        Assert.Null(HerdThreats.Prey(w, wolf, def, Now(f)));
        w.Livestock.Animals.Remove(dog.Id);
        Assert.NotNull(HerdThreats.Prey(w, wolf, def, Now(f)));
        w.AddSettler("human", man.Position, null);
        w.AddSettler("human", man.Position, null);
        Assert.Null(HerdThreats.Prey(w, wolf, def, Now(f)));
    }

    [Fact]
    public void TheHerdRunsHomeFromWolvesThatAreSeen()
    {
        var (f, pen) = Farm(settlers: 1, level: 2);
        var w = f.World;
        w.AddBuilding("house", HomePos, 0, complete: true);
        var cows = Enumerable.Range(0, 2).Select(_ => Add(f, "cow", pen)).ToList();
        foreach (var c in cows) c.Satiety = 0.5;
        f.RunUntil(() => cows.All(a => a.Activity == AnimalActivity.Grazing && !w.GetBuilding(pen)!.Footprint.Contains(a.Position)), Day);
        Assert.NotNull(HerdRules.Out(w, pen, f.Sim.GameSeconds));
        Band(f, "wolf", 1, cows[0].Position + new Vec2(0, 30));
        Assert.True(HerdThreats.IsDanger(w, cows[0].Position));
        Assert.Null(HerdRules.Out(w, pen, f.Sim.GameSeconds));
        f.RunUntil(() => cows.All(a => HerdRules.IsUnderRoof(w, a) || !w.Livestock.Animals.ContainsKey(a.Id)), 60);
    }

    // ----- Robbers -----

    [Fact]
    public void BanditsDriveCattleAwayWhenThereIsNothingNearer()
    {
        var (f, pen) = Farm();
        var w = f.World;
        for (var i = 0; i < 5; i++) Add(f, "sheep", pen);
        var lost = Losses(f);
        var raid = Band(f, "bandit", 5, new Vec2(100, 60));
        f.RunUntil(() => w.Livestock.Animals.Values.Any(a => a.DrivenBy is not null), Day);
        var led = w.Livestock.Animals.Values.First(a => a.DrivenBy is not null);
        Assert.Contains("женуть", LivestockText.Doing(w, led));
        f.RunUntil(() => w.EnemyCount == 0, Day);
        f.Run(0.5);
        Assert.InRange(raid.Driven.Values.Sum(), 1, L.Driving.Most);
        Assert.Equal(raid.Driven.Values.Sum(), lost.Count(x => x.Cause == AnimalLost.Stolen));
        Assert.Equal(5 - lost.Count, w.Livestock.Animals.Count);
        Assert.Contains(w.EventLog, e => e.Text.Contains("Погнали з собою худобу"));
    }

    [Fact]
    public void NobodyDrivesAnAnimalOutOfAShutBarn()
    {
        var (f, pen) = Farm();
        var w = f.World;
        w.GetState(pen)!.Level = 2;
        var cow = Add(f, "cow", pen);
        var raid = Band(f, "bandit", 1, new Vec2(96, 60));
        f.Run(0.1);
        var robber = w.Enemies.Single();
        var barn = w.BarnOf(pen);
        var home = w.GetBuilding(pen)!;
        cow.Position = home.Position;
        Assert.Null(HerdThreats.Booty(w, robber, D.Enemy("bandit"), raid)); // one cow is not worth the trouble
        for (var i = 1; i < L.Driving.Least; i++) Add(f, "cow", pen).Position = home.Position - new Vec2(0, home.Footprint.Depth / 2 - barn / 2);
        Assert.Same(cow, HerdThreats.Booty(w, robber, D.Enemy("bandit"), raid));
        cow.Position = home.Position - new Vec2(0, home.Footprint.Depth / 2 - barn / 2);
        Assert.True(HerdRules.IsUnderRoof(w, cow));
        Assert.Null(HerdThreats.Booty(w, robber, D.Enemy("bandit"), raid));
    }

    [Fact]
    public void AnAnimalComesHomeWhenItsRobberIsKilled()
    {
        var (f, pen) = Farm();
        var w = f.World;
        for (var i = 0; i < L.Driving.Least; i++) Add(f, "cow", pen);
        Band(f, "bandit", 1, new Vec2(96, 60));
        f.RunUntil(() => w.Livestock.Animals.Values.Any(a => a.DrivenBy is not null && a.Position.DistanceTo(PenPos) > 20), Day);
        var cow = w.Livestock.Animals.Values.First(a => a.DrivenBy is not null);
        w.RemoveEnemy(cow.DrivenBy!.Value);
        f.RunUntil(() => cow.DrivenBy is null && w.GetBuilding(pen)!.Footprint.Contains(cow.Position), 90);
        Assert.Equal(L.Driving.Least, w.Livestock.Animals.Count);
    }

    [Fact]
    public void AThiefLeavesWhatStandsUnderARoof()
    {
        var (f, pen) = Farm(level: 2);
        var w = f.World;
        var sheep = Add(f, "sheep", pen, at: PenPos);
        f.RunUntil(() => HerdRules.IsUnderRoof(w, sheep), Day * 1.2);
        for (var i = 1; i < L.Driving.Least; i++) Add(f, "sheep", pen, at: sheep.Position + new Vec2(-1, 0));
        var raid = Band(f, "thief", 1, new Vec2(100, 60));
        var thief = w.Enemies.First();
        Assert.Null(HerdThreats.Booty(w, thief, D.Enemy("thief"), raid));
        w.GetState(pen)!.Level = 1;
        Assert.Same(sheep, HerdThreats.Booty(w, thief, D.Enemy("thief"), raid));
        raid.Driven["sheep"] = L.Driving.Most;
        Assert.Null(HerdThreats.Booty(w, thief, D.Enemy("thief"), raid));
    }

    // ----- The murrain -----

    [Fact]
    public void MurrainComesOfCrowdingAndDirt()
    {
        var (f, pen) = Farm();
        var w = f.World;
        var heap = D.Building("pen").Herding!.Heap;
        Add(f, "cow", pen);
        Assert.Equal(0, MurrainRules.ChancePerDay(w, pen));
        Assert.Null(LivestockText.Murrain(w, pen));
        w.GetState(pen)!.Dung = heap;
        var dirty = MurrainRules.ChancePerDay(w, pen);
        Assert.True(dirty > 0);
        Assert.Contains("брудно", LivestockText.Murrain(w, pen));
        for (var i = 1; i < (int)w.PlacesOf(pen); i++) Add(f, "cow", pen);
        Assert.True(MurrainRules.ChancePerDay(w, pen) > dirty);
        Assert.Equal(L.Murrain.Chance, MurrainRules.ChancePerDay(w, pen), 6);
    }

    [Fact]
    public void TheSickInfectOthersSomeDieAndTheRestAreImmune()
    {
        var (f, pen) = Farm(settlers: 1);
        var w = f.World;
        w.AddBuilding("house", HomePos, 0, complete: true);
        for (var i = 0; i < 8; i++) Add(f, "cow", pen, i == 0 ? Sex.Male : Sex.Female);
        var first = w.Livestock.Animals.Values.First();
        (first.Sick, first.Milk, first.MilkUntil) = (L.Murrain.Days, 0, 1e6);
        w.GetState(pen)!.Dung = 80;
        Assert.False(HerdGoods.InMilk(w, first, Now(f)));
        Assert.Contains("мор", LivestockText.Of(w, first, Now(f)));
        var most = 0;
        for (var d = 0; d < 20; d++) { f.Run(Day); most = Math.Max(most, MurrainRules.SickIn(w, pen)); }
        Assert.True(most >= 2, $"{most}");
        var left = w.Livestock.Animals.Values.Where(a => a.Pen == pen).ToList();
        Assert.Contains(left, a => a.ImmuneUntil > Now(f));
    }

    [Fact]
    public void ASickAnimalWeakensAndDiesOnlyIfItWasWeak()
    {
        var (f, pen) = Farm();
        var (strong, weak) = (Add(f, "cow", pen), Add(f, "cow", pen));
        (strong.Sick, weak.Sick, weak.Health) = (L.Murrain.Days, L.Murrain.Days, 0.3);
        var lost = Losses(f);
        for (var d = 0; d < L.Murrain.Days + 1; d++) { f.Run(Day); foreach (var a in f.World.Livestock.Animals.Values) a.Satiety = 0.9; }
        Assert.Contains(lost, x => x.Animal == weak && x.Cause == AnimalLost.Murrain);
        Assert.True(f.World.Livestock.Animals.ContainsKey(strong.Id) ? strong.ImmuneUntil > Now(f) && strong.Sick == 0 : lost.Any(x => x.Animal == strong && x.Cause == AnimalLost.Murrain));
    }

    [Fact]
    public void TheHerderKillsTheSickWhenToldTo()
    {
        var (f, pen) = Farm(settlers: 1);
        var w = f.World;
        w.AddBuilding("house", HomePos, 0, complete: true);
        var (sick, well) = (Add(f, "cow", pen), Add(f, "cow", pen));
        sick.Sick = L.Murrain.Days;
        f.Sim.Enqueue(new SetCullSickCommand(pen, true));
        f.Run(0.2);
        Assert.True(HerdGoods.IsCulled(w, sick));
        Assert.Equal((0, 0), (HerdGoods.Yield(w, sick, Now(f)).Meat, HerdGoods.Yield(w, sick, Now(f)).Tallow));
        f.RunUntil(() => !w.Livestock.Animals.ContainsKey(sick.Id), Day * 1.5);
        Assert.True(w.Livestock.Animals.ContainsKey(well.Id));
        Assert.Equal(0, w.StockTotal("meat"));
    }

    [Fact]
    public void WithoutFieldsTheHerderThrowsTheDungOut()
    {
        var (f, pen) = Farm(settlers: 1);
        var w = f.World;
        w.AddBuilding("house", HomePos, 0, complete: true);
        Add(f, "cow", pen);
        w.GetState(pen)!.Dung = 75;
        f.RunUntil(() => MurrainRules.Dirt(w, pen) <= L.Murrain.Dirt + 0.05, Day * 3);
    }

    // ----- The fox -----

    private static (EconomyFixture F, BuildingId Home, Animal Hen) HenHouse()
    {
        var (f, _) = Farm();
        var home = f.World.AddBuilding("house", new Vec2(70, 90), 0, complete: true).Id;
        var hen = Add(f, "hen", home);
        Hour(f, 0.1);
        return (f, home, hen);
    }

    [Fact]
    public void AFoxTakesAHenByNight()
    {
        var (f, _, hen) = HenHouse();
        var w = f.World;
        var lost = Losses(f);
        Assert.True(Settlement.Simulation.Systems.LivestockSystem.StartFox(w, hen));
        f.RunUntil(() => w.Livestock.Fox is { Carries: true }, 120);
        Assert.Equal((hen, AnimalLost.Fox), (lost.Single().Animal, lost.Single().Cause));
        f.RunUntil(() => w.Livestock.Fox is null, 120);
        Assert.Contains(w.EventLog, e => e.Text.Contains("Лис украв"));
    }

    [Fact]
    public void ADogDrivesTheFoxAway()
    {
        var (f, home, hen) = HenHouse();
        var w = f.World;
        Add(f, "dog", home);
        Assert.True(Settlement.Simulation.Systems.LivestockSystem.StartFox(w, hen));
        f.RunUntil(() => w.Livestock.Fox is null, 120);
        Assert.True(w.Livestock.Animals.ContainsKey(hen.Id));
        Assert.Contains(w.EventLog, e => e.Text.Contains("прогнано лиса"));
    }

    [Fact]
    public void FoxesComeOfThemselvesNowAndThenAndNeverWithoutThreats()
    {
        int Visits(bool threats)
        {
            var (f, home, _) = HenHouse();
            var w = f.World;
            w.ThreatsEnabled = threats;
            var nights = 0;
            var there = false;
            for (var i = 0; i < 40 * Day; i += 5)
            {
                f.Run(5);
                foreach (var e in w.Enemies.ToList()) w.RemoveEnemy(e.Id);
                w.GetState(home)!.Scraps = 5;
                if (w.Livestock.Fox is not null && !there) nights++;
                there = w.Livestock.Fox is not null;
                if (!YardRules.All(w).Any()) Add(f, "hen", home);
            }
            return nights;
        }
        Assert.InRange(Visits(true), 1, 14);
        Assert.Equal(0, Visits(false));
    }

    // ----- Pigs in the fields -----

    [Fact]
    public void AHungryPigRootsUpAFieldAndAFedOneDoesNot()
    {
        double Crop(double satiety)
        {
            var (f, _) = Farm();
            var w = f.World;
            var home = w.AddBuilding("house", new Vec2(70, 90), 0, complete: true).Id;
            var field = w.AddBuilding("field", new Vec2(95, 90), 0, complete: true);
            var crop = w.GetState(field.Id)!.Field!;
            (crop.Stage, crop.Growing, crop.Health, crop.Growth) = (FieldStage.Growing, "grain", 1, 0.3);
            var pig = Add(f, "pig", home);
            pig.Satiety = satiety;
            Hour(f, 0.35);
            pig.Satiety = satiety;
            var before = crop.Health;
            f.Run(100);
            if (satiety < 0.3)
            {
                Assert.True(pig.Satiety > satiety);
                Assert.Contains(w.EventLog, e => e.Text.Contains("риє поле"));
            }
            return before - crop.Health;
        }
        Assert.True(Crop(0.05) > 0.03);
        Assert.True(Crop(0.95) < 0.01);
    }

    // ----- Cocks and pups -----

    [Fact]
    public void ACockGetsItsNeighboursUpEarlier()
    {
        var (f, _) = Farm(settlers: 1);
        var w = f.World;
        var home = w.AddBuilding("house", HomePos, 0, complete: true).Id;
        Add(f, "hen", home, Sex.Male);
        f.Run(Day * 1.2);
        var s = w.Settlers.Single();
        Assert.Equal(home, s.Home);
        Assert.True(w.GetState(home)!.HearsCock);
        double Slept()
        {
            var at = Math.Floor(f.Sim.GameSeconds / Day) * Day;
            return Enumerable.Range(0, 3000).Count(i => SleepRules.IsBedtime(w, s, at + i * 0.1)) / 3000.0;
        }
        var early = Slept();
        w.GetState(home)!.HearsCock = false;
        Assert.Equal(L.Crow.Earlier, Slept() - early, 3);
    }

    [Fact]
    public void AChildGetsAPupOfTheVillageLitter()
    {
        var (f, _) = Farm();
        var w = f.World;
        var home = w.AddBuilding("house", HomePos, 0, complete: true).Id;
        var other = w.AddBuilding("house", new Vec2(60, 40), 0, complete: true).Id;
        w.AddBuilding("house", new Vec2(74, 90), 0, complete: true);
        w.AddBuilding("house", new Vec2(90, 90), 0, complete: true);
        w.AddBuilding("house", new Vec2(106, 90), 0, complete: true);
        w.AddBuilding("house", new Vec2(40, 96), 0, complete: true);
        var mother = w.AddSettler("human", HomePos + new Vec2(0, 8), null, [28, 28]);
        var child = w.AddSettler("human", HomePos + new Vec2(0, 8), null, [8, 8]);
        foreach (var s in new[] { mother, child }) { s.Home = home; w.GetState(home)!.Residents.Add(s.Id); }
        var dam = Add(f, "dog", other); // the village may have two
        (dam.Due, dam.Young) = (Now(f) + 0.1, 1);
        child.Needs[D.NeedIndex(L.Pup.Need)] = 0.2;
        f.RunUntil(() => w.Livestock.Animals.Values.Any(a => a.Owner == child.Id.Value), Day * 3);
        var pup = w.Livestock.Animals.Values.First(a => a.Owner == child.Id.Value);
        Assert.Equal(home, pup.Pen);
        Assert.Contains(child.Name, LivestockText.Of(w, pup, Now(f)));
        Assert.Contains(w.EventLog, e => e.Text.Contains("ростимуть разом"));
    }

    [Fact]
    public void AFriendlyFactionSendsAPupOnceAYear()
    {
        var (f, _) = Farm();
        var w = f.World;
        var home = w.AddBuilding("house", HomePos, 0, complete: true).Id;
        var mother = w.AddSettler("human", HomePos + new Vec2(0, 8), null, [28, 28]);
        var child = w.AddSettler("human", HomePos + new Vec2(0, 8), null, [8, 8]);
        foreach (var s in new[] { mother, child }) { s.Home = home; w.GetState(home)!.Residents.Add(s.Id); }
        var friend = w.Diplomacy.Factions.First(x => x.Stance == Stance.Peace);
        for (var d = 0; d < 46 && !w.Livestock.Animals.Any(); d++) { friend.Attitude = 80; f.Run(Day); w.AddToStorages("bread", 10, EconomyFixture.StorePos); }
        var pup = Assert.Single(w.Livestock.Animals.Values);
        Assert.Equal(("dog", child.Id.Value), (pup.Kind, pup.Owner));
        Assert.Contains(w.EventLog, e => e.Text.Contains("дарує цуценя"));
    }

    [Fact]
    public void AStrongAnimalMostlyGetsOverTheMurrain()
    {
        var (f, pen) = Farm(level: 2);
        for (var i = 0; i < 40; i++) Add(f, "sheep", pen).Sick = L.Murrain.Days;
        for (var d = 0; d < L.Murrain.Days + 1; d++) { f.Run(Day); foreach (var a in f.World.Livestock.Animals.Values) a.Satiety = 0.9; }
        Assert.InRange(f.World.Livestock.Animals.Count, 26, 39);
    }

    [Fact]
    public void WrongTroublesAreRefused()
    {
        void Refused(LivestockSettings l, string part) => Assert.Contains(part, Assert.ThrowsAny<Exception>(() => TestData.With(s => s with { Livestock = l })).Message);
        Refused(L with { Beasts = L.Beasts with { Fill = 0 } }, "beasts");
        Refused(L with { Murrain = L.Murrain with { Chance = 2 } }, "murrain");
        Refused(L with { Fox = L.Fox with { Kind = "cow" } }, "fox");
        Refused(L with { Pup = L.Pup with { Need = "never" } }, "pup");
        Refused(L with { Kinds = [.. L.Kinds.Select(k => k.Id == "sheep" ? k with { Roots = true } : k)] }, "root");
    }

    // ----- Saves -----

    [Fact]
    public void TroublesSurviveASave()
    {
        var sim = new Settlement.Simulation.Engine.GameSimulation(D, 7);
        var w = sim.World;
        for (var i = 0; i < 600; i++) sim.StepOnce();
        var tries = Enumerable.Range(0, 6000).Select(i => w.Map.StartPosition + new Vec2(i % 100 - 50, i / 100 - 30)).ToList();
        BuildingId Put(string def) => w.AddBuilding(def, tries.First(p => w.CheckBuildingPlacement(def, p, 0) == PlacementError.None), 0, complete: true).Id;
        Animal Add(string kind, BuildingId home) { var l = w.Livestock; return l.Animals[l.NextId] = new Animal(l.NextId++, kind, Sex.Female, -90, w.AccessPoint(home)!.Value) { Pen = home, Satiety = 0.9 }; }
        var (pen, home) = (Put("pen"), Put("house"));
        var (cow, hen) = (Add("cow", pen), Add("hen", home));
        (cow.ImmuneUntil, w.GetState(pen)!.CullSick) = (3, true);
        for (var i = 0; i < 3000 && !w.Night; i++) sim.StepOnce();
        Assert.True(Settlement.Simulation.Systems.LivestockSystem.StartFox(w, hen));
        var raid = w.StartRaid("bandits", "bandit", cow.Position + new Vec2(4, 0), 1, sim.GameSeconds);
        var robber = w.Enemies.First(e => e.Raid == raid.Id);
        (robber.Driving, robber.Leaving, cow.DrivenBy) = (cow.Id, true, robber.Id);
        for (var i = 0; i < 20; i++) sim.StepOnce();
        w.Livestock.Fox ??= new Fox(hen.Position, hen.Id) { Leaving = true, Carries = true };
        hen.Sick = 1;
        raid.Driven["sheep"] = 1;
        var json = SaveFile.ToJson(Snapshot.Capture(sim));
        var copy = SaveFile.Load(D, SaveFile.Write(sim, "t"));
        Assert.Equal(json, SaveFile.ToJson(Snapshot.Capture(copy)));
        for (var i = 0; i < 600; i++) { sim.StepOnce(); copy.StepOnce(); }
        Assert.Equal(SaveFile.ToJson(Snapshot.Capture(sim)), SaveFile.ToJson(Snapshot.Capture(copy)));
    }
}
