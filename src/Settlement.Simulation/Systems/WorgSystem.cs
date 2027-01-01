using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;
using Settlement.Simulation.Worgs;

namespace Settlement.Simulation.Systems;

/// <summary>
/// The great wolves of an orc settlement (stage "New troops", Д7): they eat meat every morning, grow, are tamed and breed; they carry riders
/// on duty and watch the village by night; hungry, they whine, then kill cattle, bite people and in the end go back to the woods.
/// </summary>
public sealed class WorgSystem : ISimulationSystem
{
    private const double Reach = 1.6;
    private const double RepathSeconds = 1.0;

    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (!WorgRules.Keeps(w)) return;
        if (w.Worgs.Day != w.Day)
        {
            w.Worgs.Day = w.Day;
            Morning(c);
        }
        Sing(c);
        foreach (var x in w.Worgs.All.Values.ToList())
        {
            if (x.HuntedDay >= 0 && x.HuntedDay < w.Day && !w.Night) x.HuntedDay = -1; // it has slept
            x.PreviousPosition = x.Position;
            x.Cooldown = Math.Max(0, x.Cooldown - c.Dt);
            Live(c, x);
        }
    }

    private static DeterministicRng Rng(SimContext c, int id, ulong salt) =>
        new(c.World.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)(id + 1)) ^ salt);

    // =====================================================================
    // Mornings
    // =====================================================================

    private static void Morning(SimContext c)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        foreach (var x in w.Worgs.All.Values.ToList())
        {
            if (x.Kennel is not { } home || !w.IsComplete(home)) x.Kennel = WorgRules.PlaceFor(w, x.Position)?.Id;
            if (x.Rider is not null) x.Bond++;
            if (x.Out || x.Leaving) continue;
            Feed(c, x);
            if (x.Leaving) continue;
            if (x.Hungry == 0) x.Health = Math.Min(1, x.Health + rules.HealPerDay);
            if (x.Hungry == 0 && x is { Tame: < 1, Kennel: { } kennel } && WorgRules.HasKeeper(w, kennel))
            {
                x.Tame = Math.Min(1, x.Tame + 1 / rules.TameDays);
                if (x.Tame > 1 - 1e-9) { x.Tame = 1; Tell(w, x, $"{x.Name}: лютововка приручено. Він слухається, і на ньому можна їздити, щойно виросте.", false); }
            }
            Breed(c, x);
        }
        // Whoever lost a wolf gets another when there is one.
        foreach (var s in w.Settlers.Where(s => s is { Soldier: { } q, Embassy: null } && w.Defs.Unit(q.Unit).Mount).ToList())
            if (WorgRules.Of(w, s) is null && WorgRules.Free(w) is { } free) free.Rider = s.Id.Value;
        Gift(c);
    }

    private static void Feed(SimContext c, Worg x)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        x.Belly -= WorgRules.IsGrown(w, x) ? rules.Eats : rules.CubEats;
        while (x.Belly < -1e-9)
        {
            if (rules.Food.FirstOrDefault(r => w.TakeFromStorages(r, 1, x.Position) > 0) is not { } eaten)
            {
                x.Belly = 0;
                x.Hungry++;
                Starve(c, x);
                return;
            }
            w.Stats.Consumed(eaten, 1);
            x.Belly += 1;
        }
        (x.Hungry, x.Hunts) = (0, false);
    }

    private static void Starve(SimContext c, Worg x)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        var grown = WorgRules.IsGrown(w, x);
        if (x.Hungry == rules.Whines)
        {
            Tell(w, x, $"{x.Name}: лютововк голодний і скиглить, м'яса немає. Завтра він може вирізати худобу.", true);
            c.Events.Publish(new WorgHeard(x.Id, x.Position, false));
        }
        if (x.Hungry >= rules.Leaves)
        {
            Tell(w, x, $"{x.Name}: лютововк утік до лісу, бо {x.Hungry} дн. не їв.", true);
            c.Events.Publish(new WorgHeard(x.Id, x.Position, false));
            WorgRules.Unseat(w, x);
            (x.Leaving, x.Path, x.Hunts, x.Timer) = (true, null, false, 0);
            return;
        }
        if (x.Hungry == rules.Bites && grown) Tell(w, x, $"{x.Name}: лютововк дуже голодний і небезпечний для людей. Дайте м'яса або риби.", true);
        x.Hunts = grown && x.Hungry >= rules.Kills;
        x.Timer = 0;
    }

    private static void Breed(SimContext c, Worg x)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        if (x.Sex != Sex.Female || x.Hungry > 0 || !WorgRules.IsGrown(w, x)) return;
        if (x.Due is { } due)
        {
            if (w.Day < due) return;
            x.Due = null;
            if (x.Kennel is null) return;
            var rng = Rng(c, x.Id, 0xC0_B5UL);
            var born = Math.Min(rng.NextInt(rules.LitterMin, rules.LitterMax + 1), WorgRules.Room(w));
            for (var i = 0; i < born; i++)
                if (WorgRules.PlaceFor(w, x.Position) is { } kennel) WorgRules.Add(w, rng.NextDouble() < 0.5 ? Sex.Female : Sex.Male, w.Day, 0, x.Position, kennel.Id);
            if (born > 0) Tell(w, x, $"{x.Name}: у псарні народилися цуценята лютововка, {born}.", false, major: true);
        }
        else if (WorgRules.Room(w) > 0 && WorgRules.DaysOfFood(w) >= rules.BreedFood && WorgRules.All(w).Any(o => o is { Sex: Sex.Male, Out: false, Leaving: false } && WorgRules.IsGrown(w, o)))
            x.Due = w.Day + rules.BreedDays;
    }

    /// <summary>The horde does not leave a friend without wolves: once a year it gives a cub or two.</summary>
    private static void Gift(SimContext c)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        var year = w.Day / w.Defs.Calendar.DaysPerYear;
        if (w.Worgs.GiftYear >= year || w.Worgs.All.Count >= 2 || WorgRules.Room(w) == 0 || w.Diplomacy.Get(rules.Faction) is not { Stance: Stance.Peace } f || f.Attitude < rules.GiftFrom) return;
        w.Worgs.GiftYear = year;
        while (w.Worgs.All.Count < 2 && WorgRules.Bring(w, WorgRules.Wanted(w)) is not null) { }
        w.Log(WorgRules.Event, $"{DiplomacyRules.Name(w, f.Id)} не лишає своїх без вовків: дарує цуценят лютововка.", w.Buildings.FirstOrDefault(b => w.Defs.Building(b.DefId).Kennel > 0) is { } k ? new EventPlace(k.Position, k.Id) : null, major: true);
    }

    private static void Tell(GameWorld w, Worg x, string text, bool bad, bool major = false) => w.Log(WorgRules.Event, text, new EventPlace(x.Position, x.Kennel), bad: bad, major: major || bad);

    // =====================================================================
    // Every tick
    // =====================================================================

    private static void Live(SimContext c, Worg x)
    {
        var w = c.World;
        if (x.Rider is not null && Carry(c, x)) return;
        if (!w.Worgs.All.ContainsKey(x.Id)) return;
        if (x.Leaving) { Leave(c, x); return; }
        if (x.Hunts && Hunt(c, x)) return;
        if (x.Mourned is not null && Mourn(c, x)) return;
        if (Defend(c, x)) return;
        if (x.Hunter is not null && Follow(c, x)) return;
        Rest(c, x);
    }

    /// <summary>True = it is with its rider, or on the way to him; off duty he leaves it in the kennel.</summary>
    private static bool Carry(SimContext c, Worg x)
    {
        var w = c.World;
        var id = new SettlerId(x.Rider!.Value);
        if (w.GetSettler(id) is not { } s)
        {
            if (w.GetAway(id) is not null)
            {
                x.Out = true; // on a campaign, or an errand, together
                return true;
            }
            // Slain or taken: in the saddle, or far from home, the wolf shares his fate.
            var lost = x.Out || x.Mounted && BirthRoll.Unit(w.Seed, x.Id * 7919 + x.Rider.Value, 0xDE_AD_0007UL) < WorgRules.Settings(w).FallsWithRider;
            var (rider, bond) = (x.Rider.Value, x.Bond);
            WorgRules.Unseat(w, x);
            x.Out = false;
            if (!lost)
            {
                if (WorgRules.Settings(w).Bond is { Mourns: > 0 } fond && bond >= fond.Days && WorgRules.Resting(w, rider) is not null)
                {
                    (x.Mourned, x.MournsUntil, x.Path, x.Timer) = (rider, w.Day + fond.Mourns, null, 0);
                    Tell(w, x, $"{x.Name}: лютововк не відходить від загиблого вершника й нікого не слухає.", false, major: true);
                }
                return false;
            }
            Tell(w, x, $"{x.Name}: лютововк загинув разом із вершником.", true);
            c.Events.Publish(new WorgDied(x.Id));
            WorgRules.Remove(w, x);
            return true;
        }
        if (x.Out) (x.Out, x.Position, x.PreviousPosition) = (false, s.Position, s.Position);
        if (s.Soldier is not { } q || !w.Defs.Unit(q.Unit).Mount) { WorgRules.Unseat(w, x); return false; }
        if (!q.OnDuty && s.Embassy is null || q.GarrisonedIn is not null || !WorgRules.Obeys(w, x)) { x.Mounted = q.Mounted = false; return false; }
        if (!x.Mounted && x.Position.DistanceTo(s.Position) > Reach) { Go(c, x, s.Position, 1.3); return true; }
        x.Mounted = q.Mounted = true;
        x.Position = s.Position;
        x.Path = null;
        x.Activity = s.Position != s.PreviousPosition ? WorgActivity.Running : s.Activity == SettlerActivity.Fighting ? WorgActivity.Fighting : WorgActivity.Lying;
        return true;
    }

    /// <summary>All fed, they sing once in the evening: the oldest begins.</summary>
    private static void Sing(SimContext c)
    {
        var w = c.World;
        if (!w.Night || w.Worgs.SongDay == w.Day || !WorgRules.Sings(w)) return;
        // One night has two dates: what was sung before midnight is not sung again after it.
        var again = w.Worgs.SongDay == w.Day - 1 && w.DayPosition(c.Tick * c.Dt) < 0.5;
        w.Worgs.SongDay = w.Day;
        if (again) return;
        foreach (var x in WorgRules.All(w).Where(x => x is { Out: false, Leaving: false, Mounted: false } && WorgRules.IsGrown(w, x)).Take(2)) c.Events.Publish(new WorgHeard(x.Id, x.Position, false));
    }

    /// <summary>Lies where its rider lies, howls by night and growls at whoever comes near; false = it has come back to itself.</summary>
    private static bool Mourn(SimContext c, Worg x)
    {
        var w = c.World;
        if (w.Day >= x.MournsUntil || WorgRules.Resting(w, x.Mourned!.Value) is not { } lies)
        {
            (x.Mourned, x.Path, x.Timer) = (null, null, 0);
            Tell(w, x, $"{x.Name}: лютововк повернувся до псарні. Він знову слухається.", false);
            return false;
        }
        if (x.Position.DistanceTo(lies) > 2.2 && w.Nav.RegionOf(lies) == w.Nav.RegionOf(x.Position)) { Go(c, x, lies, 0.8); return true; }
        (x.Path, x.Activity) = (null, WorgActivity.Lying);
        if ((x.Timer -= c.Dt) > 0) return true;
        var near = w.Settlers.Any(s => !s.Sheltered && s.Position.DistanceTo(x.Position) <= WorgRules.Settings(w).Bond.Growls);
        if (near || w.Night) c.Events.Publish(new WorgHeard(x.Id, x.Position, near));
        x.Timer = near ? 12 : 40;
        return true;
    }

    /// <summary>Beside the hunter, a little to one side; false = he hunts no more today.</summary>
    private static bool Follow(SimContext c, Worg x)
    {
        var w = c.World;
        if (w.GetSettler(new SettlerId(x.Hunter!.Value)) is not { } s || !WorgRules.Obeys(w, x) || !WorgRules.IsHunting(w, s))
        {
            (x.Hunter, x.Path) = (null, null);
            return false;
        }
        if (x.Position.DistanceTo(s.Position) > 2.5) Go(c, x, s.Position, 1);
        else (x.Path, x.Activity) = (null, WorgActivity.Lying);
        return true;
    }

    private static void Leave(SimContext c, Worg x)
    {
        var w = c.World;
        x.Timer += c.Dt;
        if (x.Path is null)
        {
            x.PathGoal = Woods(w, x);
            x.Path = Pathfinder.FindPath(w.Nav, x.Position, x.PathGoal);
            x.PathIndex = 0;
        }
        if (x.Path is null || x.PathIndex >= x.Path.Count || x.Timer > 180) { WorgRules.Remove(w, x); return; }
        Step(c, x, 1);
    }

    /// <summary>The edge of the map, on the side that is nearest.</summary>
    private static Vec2 Woods(GameWorld w, Worg x)
    {
        var best = x.Position;
        var least = double.MaxValue;
        for (var i = 0; i < 24; i++)
        {
            var way = new Vec2(Math.Cos(i * Math.Tau / 24), Math.Sin(i * Math.Tau / 24));
            for (var far = 400.0; far > 20; far -= 6)
            {
                var p = x.Position + way * far;
                if (!w.Map.InWorldBounds(p) || !w.Nav.IsWalkable(p) || w.Nav.RegionOf(p) != w.Nav.RegionOf(x.Position)) continue;
                if (far < least) (best, least) = (p, far);
                break;
            }
        }
        return best;
    }

    /// <summary>Hungry: the nearest animal it can get at; after some days without any, a person out of doors. False = there is nobody.</summary>
    private static bool Hunt(SimContext c, Worg x)
    {
        var w = c.World;
        var rules = WorgRules.Settings(w);
        var def = WorgRules.Def(w);
        var region = w.Nav.RegionOf(x.Position);
        if (w.Livestock.Animals.Values.Where(a => def.Preys.Contains(a.Kind) && a.DrivenBy is null && !HerdRules.IsUnderRoof(w, a) && !YardRules.IsIndoors(w, a) && !OxRules.IsYoked(w, a) && w.Nav.RegionOf(a.Position) == region)
                .OrderBy(a => a.Position.DistanceTo(x.Position)).ThenBy(a => a.Id).FirstOrDefault() is { } prey)
        {
            if (prey.Position.DistanceTo(x.Position) > def.Range + 0.5) { Go(c, x, prey.Position, 1); return true; }
            x.Activity = WorgActivity.Fighting;
            if (x.Cooldown > 0) return true;
            x.Cooldown = def.Cooldown;
            prey.Health -= Combat.Damage(def.Attack, 0, 1, w.Defs.Military) / (HerdRules.Def(w, prey).Hp * HerdRules.Size(w, prey, w.Day));
            if (prey.Health > 0) return true;
            HerdGoods.Lose(w, prey, leavesHide: false);
            c.Events.Publish(new AnimalLost(prey, AnimalLost.Worg));
            (x.Hunts, x.Hungry) = (false, 0);
            return true;
        }
        if (x.Hungry < rules.Bites || AlarmRules.Prey(w, w.Settlers.Where(s => !s.Sheltered && s is { IsSoldier: false, Health: > 0, Carrier: null, Embassy: null } && w.Nav.RegionOf(s.Position) == region), x.Position) is not { } victim) return false;
        if (victim.Position.DistanceTo(x.Position) > def.Range + 0.3) { Go(c, x, victim.Position, 1); return true; }
        x.Activity = WorgActivity.Fighting;
        if (x.Cooldown > 0) return true;
        x.Cooldown = def.Cooldown;
        x.Hunts = false; // one bite a day: its own people drive it off
        if (w.HurtSettler(victim, Combat.Damage(def.Attack * rules.BiteHarm, w.DefenseOf(victim), 1, w.Defs.Military), def.Id)) c.Events.Publish(new SettlerWounded(victim.Id, def.Id));
        Tell(w, x, $"{x.Name}: голодний лютововк покусав мешканця: {victim.Name}!", true);
        return true;
    }

    /// <summary>A tamed one without a rider goes for whoever comes too near: by night it hears from afar, by day only what is at the kennel.</summary>
    private static bool Defend(SimContext c, Worg x)
    {
        var w = c.World;
        if (w.EnemyCount == 0 || !WorgRules.Obeys(w, x)) return false;
        var rules = WorgRules.Settings(w);
        var def = WorgRules.Def(w);
        var post = Post(w, x);
        var hears = w.Night ? rules.Hears : rules.HearsDay;
        if (w.Enemies.Where(e => !DuelRules.IsTruce(w, e) && !WatchRules.IsUnseen(w, e) && e.Position.DistanceTo(x.Position) <= hears && e.Position.DistanceTo(post) <= rules.Post && w.Nav.RegionOf(e.Position) == w.Nav.RegionOf(x.Position))
                .OrderBy(e => e.Position.DistanceTo(x.Position)).ThenBy(e => e.Id).FirstOrDefault() is not { } foe) return false;
        var far = foe.Position.DistanceTo(x.Position);
        if (far > def.Range) { Go(c, x, foe.Position, 1); return true; }
        x.Activity = WorgActivity.Fighting;
        // The enemy strikes back at what bites it.
        var enemy = w.Defs.Enemy(foe.DefId);
        if ((x.Struck -= c.Dt) <= 0)
        {
            x.Struck = enemy.Cooldown;
            x.Health -= Combat.Damage(w.EnemyAttack(foe), def.Defense, w.CoverAt(x.Position), w.Defs.Military) / def.Hp;
            if (x.Health <= 0)
            {
                Tell(w, x, $"{x.Name}: лютововк загинув, боронячи село. Ворог: {enemy.Name}.", true);
                c.Events.Publish(new WorgDied(x.Id));
                WorgRules.Remove(w, x);
                return true;
            }
        }
        if (x.Cooldown > 0) return true;
        x.Cooldown = def.Cooldown;
        c.Events.Publish(new WorgHeard(x.Id, x.Position, true));
        if (w.HurtEnemy(foe, Combat.Damage(def.Attack, w.EnemyDefense(foe), w.CoverAt(foe.Position), w.Defs.Military))) EnemyDeaths.Kill(c, foe);
        return true;
    }

    private static Vec2 Post(GameWorld w, Worg x) => x.Kennel is { } id && w.GetBuilding(id) is { } b ? w.AccessPoint(id) ?? b.Position : w.SettlementHeart();

    /// <summary>Lies by the kennel by day and goes about it now and then; by night a tamed one goes round the village.</summary>
    private static void Rest(SimContext c, Worg x)
    {
        var w = c.World;
        if (x.Path is not null)
        {
            Step(c, x, 0.45);
            if (x.PathIndex >= x.Path!.Count) (x.Path, x.Timer) = (null, Rng(c, x.Id, 0x2E57UL).NextInt(8, 30));
            return;
        }
        x.Activity = WorgActivity.Lying;
        if ((x.Timer -= c.Dt) > 0) return;
        var rng = Rng(c, x.Id, 0x90A1UL);
        var rounds = w.Night && WorgRules.Obeys(w, x);
        var from = rounds ? w.SettlementHeart() : Post(w, x);
        var goal = from + new Vec2(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1) * (rounds ? 18 : 5);
        x.Timer = 5;
        if (!w.Map.InWorldBounds(goal) || !w.Nav.IsGround(goal) || !w.Nav.IsWalkable(goal) || w.FindBuildingAt(goal) is not null || w.Nav.RegionOf(goal) != w.Nav.RegionOf(x.Position)) return;
        (x.Path, x.PathIndex, x.PathGoal) = (Pathfinder.FindPath(w.Nav, x.Position, goal), 0, goal);
    }

    private static void Go(SimContext c, Worg x, Vec2 to, double haste)
    {
        x.Timer -= c.Dt;
        if (x.Path is null || x.PathIndex >= x.Path.Count || to.DistanceTo(x.PathGoal) > 2 && x.Timer <= 0)
        {
            (x.Path, x.PathIndex, x.PathGoal, x.Timer) = (Pathfinder.FindPath(c.World.Nav, x.Position, to), 0, to, RepathSeconds);
            if (x.Path is null) return;
        }
        Step(c, x, haste);
    }

    private static void Step(SimContext c, Worg x, double haste)
    {
        var w = c.World;
        x.Activity = haste < 0.9 ? WorgActivity.Walking : WorgActivity.Running;
        (x.Position, x.PathIndex) = Walker.Walk(w.Nav, x.Position, x.Path!, x.PathIndex, w.Defs.Population.WalkSpeed * WorgRules.Def(w).Speed * w.WalkSpeedFactor * haste * c.Dt);
    }
}
