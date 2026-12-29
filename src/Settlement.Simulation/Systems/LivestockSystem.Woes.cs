using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>What befalls the animals (stage С5, Х6): the murrain, robbers who drive them away, the fox; also pups for children and cocks that wake people.</summary>
public sealed partial class LivestockSystem
{
    // ----- The murrain -----

    /// <summary>Once a morning in every pen: it breaks out where it is crowded and dirty, and goes from one to another.</summary>
    private static void Murrain(SimContext c)
    {
        var w = c.World;
        var rules = MurrainRules.Settings(w);
        if (rules.Chance <= 0) return;
        var now = Now(c);
        foreach (var pen in w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null).ToList())
        {
            var well = HerdRules.HerdOf(w, pen.Id).Where(a => !MurrainRules.IsSick(a) && a.ImmuneUntil <= now).ToList();
            if (well.Count == 0) continue;
            var sick = MurrainRules.SickIn(w, pen.Id);
            var danger = MurrainRules.Danger(w, pen.Id);
            var rng = Rng(c, pen.Id.Value, 0x30_55A1UL);
            if (sick == 0)
            {
                // A drawn-out calamity, not one a day: the draw is made even when the odds are nil, so that they do not shift other draws.
                if (rng.NextDouble() >= MurrainRules.ChancePerDay(w, pen.Id)) continue;
                var first = well[rng.NextInt(0, well.Count)];
                first.Sick = rules.Days;
                c.Events.Publish(new MurrainBroke(pen.Id, first.Id, MurrainRules.IsCrowded(w, pen.Id), MurrainRules.IsDirty(w, pen.Id)));
                continue;
            }
            var catches = 1 - Math.Pow(1 - rules.Spread * (0.4 + 0.6 * danger), sick);
            foreach (var a in well)
                if (rng.NextDouble() < catches) a.Sick = rules.Days;
        }
    }

    /// <summary>A sick one wastes away for some days, one more and another less; it dies of it or is safe for long.</summary>
    private static void Ail(SimContext c, Animal a, double days)
    {
        var rules = MurrainRules.Settings(c.World);
        var herbs = a.CareLeft > 0 ? HealingRules.Settings(c.World) : null;
        a.CareLeft = Math.Max(0, a.CareLeft - days);
        a.Health -= days * rules.Harm * (herbs?.BeastHarm ?? 1) * (0.7 + 0.6 * BirthRoll.Unit(c.World.Seed, a.Id, 0xC0_4A_0006UL));
        a.Sick -= days * (herbs?.BeastCure ?? 1);
        if (a.Sick <= 0) (a.Sick, a.CareLeft, a.ImmuneUntil) = (0, 0, Now(c) + rules.ImmuneDays);
    }

    // ----- Robbers -----

    /// <summary>Follows whoever drives it; false = it is free (he is dead or has let it go).</summary>
    private static bool IsDriven(SimContext c, Animal a)
    {
        var w = c.World;
        if (a.DrivenBy is not { } id) return false;
        if (w.GetEnemy(id) is not { } robber || robber.Driving != a.Id) { (a.DrivenBy, a.Path, a.Timer) = (null, null, 0); return false; }
        var way = robber.Position - a.Position;
        var step = Math.Max(HerdRules.Def(w, a).Speed, 1.4) * w.WalkSpeedFactor * c.Dt;
        if (way.Length > 1.3)
        {
            var to = a.Position + way * (Math.Min(step, way.Length - 1.2) / way.Length);
            if (w.Nav.IsGround(to)) a.Position = to;
            else a.Position = robber.Position; // through a ford or a breach at his heels
        }
        a.Activity = a.Position == a.PreviousPosition ? AnimalActivity.Standing : AnimalActivity.Walking;
        return true;
    }

    // ----- The fox -----

    private static void Prowl(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Fox;
        if (w.Livestock.Fox is not { } fox)
        {
            if (rules.Kind.Length > 0 && w.Night && w.ThreatsEnabled && w.Livestock.FoxDay != w.Day && w.DayPosition(c.Tick * c.Dt) is < 0.5 and > 0.03) SendFox(c, rules);
            return;
        }
        fox.PreviousPosition = fox.Position;
        var prey = w.Livestock.Animals.GetValueOrDefault(fox.Prey);
        if (!fox.Leaving)
        {
            var dog = YardRules.Guard(w, fox.Position, Now(c));
            if (dog is not null || w.Settlers.Any(s => !s.Sheltered && !SleepRules.IsAsleep(s) && s.Position.DistanceTo(fox.Position) <= rules.Fears))
            {
                if (dog is not null) c.Events.Publish(new DogBarked(dog.Id, dog.Position));
                c.Events.Publish(new FoxScared(dog?.Id, fox.Position));
                Turn();
            }
            else if (prey?.Pen is null || !w.Night) Turn();
        }
        if (fox.Path is { } path && fox.PathIndex < path.Count)
            (fox.Position, fox.PathIndex) = Walker.Walk(w.Nav, fox.Position, path, fox.PathIndex, rules.Speed * w.WalkSpeedFactor * (fox.Leaving ? 1.4 : 1) * c.Dt);
        else if (fox.Leaving || fox.Path is null) { w.Livestock.Fox = null; return; }
        else if ((fox.Timer += c.Dt) >= rules.Time && prey is not null)
        {
            fox.Carries = true;
            Lose(c, prey, AnimalLost.Fox);
            Turn();
        }
        if (!fox.Leaving) Trap(c, fox);

        void Turn() => (fox.Leaving, fox.Path, fox.PathIndex) = (true, Pathfinder.FindPath(w.Nav, fox.Position, fox.Exit), 0);
    }

    /// <summary>A trap near its way may catch it, once a night each; the fur goes to somebody of the hen's house.</summary>
    private static void Trap(SimContext c, Fox fox)
    {
        var w = c.World;
        foreach (var b in w.Buildings)
        {
            if (w.Defs.Building(b.DefId).Trap is not { } trap || !w.IsComplete(b.Id) || w.GetState(b.Id) is not { } state || state.SprungDay == w.Day || b.Position.DistanceTo(fox.Position) > trap.Reach) continue;
            state.SprungDay = w.Day; // tried its luck tonight, and set again tomorrow
            if (BirthRoll.Unit(w.Seed, b.Id.Value * 1009 + (int)w.Day, 0xF0_7A_0001UL) >= trap.Chance) continue;
            var house = w.Livestock.Animals.GetValueOrDefault(fox.Prey)?.Pen;
            var cold = w.Settlers.Where(s => !s.FurHat && !FamilyRules.IsChild(w, s)).OrderBy(s => s.Home == house && house is not null ? 0 : 1).ThenBy(s => s.Position.DistanceTo(b.Position)).ThenBy(s => s.Id.Value).FirstOrDefault();
            if (cold is not null) cold.FurHat = true;
            state.Caught++;
            w.Livestock.Fox = null;
            c.Events.Publish(new FoxTrapped(b.Id, fox.Position, cold?.Id));
            return;
        }
    }

    /// <summary>Some nights one comes out of the dark for a hen, from the side away from the village.</summary>
    private static void SendFox(SimContext c, FoxSettings rules)
    {
        var w = c.World;
        w.Livestock.FoxDay = w.Day;
        var rng = Rng(c, 0, 0xF0_0CUL);
        if (rng.NextDouble() >= rules.Chance) return;
        var hens = YardRules.All(w).Where(a => a.Kind == rules.Kind).ToList();
        if (hens.Count == 0) return;
        StartFox(w, hens[rng.NextInt(0, hens.Count)]);
    }

    internal static bool StartFox(GameWorld w, Animal hen)
    {
        if (hen.Pen is not { } home || w.GetBuilding(home) is not { } house || w.AccessPoint(home) is not { } door) return false;
        var away = house.Position - w.SettlementHeart();
        var start = away.Length < 1 ? 0 : Math.Atan2(away.Y, away.X);
        for (var i = 0; i < 12; i++)
        {
            var angle = start + (i + 1) / 2 * (i % 2 == 0 ? 1 : -1) * Math.Tau / 12;
            var from = house.Position + new Vec2(Math.Cos(angle), Math.Sin(angle)) * w.Defs.Livestock.Fox.From;
            if (!w.Map.InWorldBounds(from) || !w.Nav.IsGround(from) || !w.Nav.IsWalkable(from) || w.FindBuildingAt(from) is not null || Pathfinder.FindPath(w.Nav, from, door) is not { Count: > 0 } path) continue;
            w.Livestock.Fox = new Fox(from, hen.Id) { Path = path };
            return true;
        }
        return false;
    }

    // ----- Hungry pigs -----

    /// <summary>The field a hungry pig is after, if it still is.</summary>
    private static Building? Rooted(SimContext c, Animal a, AnimalDef def, Building? home, bool rests)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Rooting;
        if (!def.Roots || home is null) return null;
        if (a.Rooting is { } id)
        {
            if (!rests && a.Satiety < 0.8 && w.GetBuilding(id) is { } field && w.GetState(id)?.Field is { Stage: FieldStage.Growing }) return field;
            (a.Rooting, a.Path, a.Timer) = (null, null, 0);
        }
        if (rests || a.Satiety >= rules.Below || (c.Tick + a.Id) % 50 != 0) return null;
        var near = w.Buildings.Where(b => w.GetState(b.Id)?.Field is { Stage: FieldStage.Growing } && b.Position.DistanceTo(home.Position) <= rules.Reach && w.Nav.RegionOf(b.Position) == w.Nav.RegionOf(a.Position))
            .OrderBy(b => b.Position.DistanceTo(a.Position)).ThenBy(b => b.Id.Value).FirstOrDefault();
        if (near is null) return null;
        (a.Rooting, a.Path, a.Timer) = (near.Id, null, 0);
        c.Events.Publish(new FieldRooted(a.Id, near.Id));
        return near;
    }

    private static void Root(SimContext c, Animal a, Building field)
    {
        var w = c.World;
        if (!field.Footprint.Contains(a.Position) || w.GetState(field.Id)?.Field is not { } crop) return;
        var share = Math.Min(1 - a.Satiety, c.Dt / w.Defs.Livestock.FillTime);
        a.Satiety += share;
        crop.Health = Math.Max(0, crop.Health - share * w.Defs.Livestock.Rooting.Harm);
    }

    // ----- Pups and cocks -----

    /// <summary>A house where a child has no dog: the child that helps about the house first, the eldest.</summary>
    internal static Settler? ChildForPup(GameWorld w, Vec2 near, int? pup = null) => w.Defs.Livestock.Pup.Need.Length == 0 ? null : w.Settlers
        .Where(s => FamilyRules.IsChild(w, s) && !s.Nursed && s.Home is { } home && w.IsComplete(home) && !HerdRules.HerdOf(w, home).Any(a => a.Id != pup && HerdRules.Def(w, a).Guards > 0))
        .OrderByDescending(s => w.AgeOf(s) >= ChildhoodRules.Settings(w).HelpAge).ThenBy(s => w.GetBuilding(s.Home!.Value)!.Position.DistanceTo(near)).ThenBy(s => s.Id.Value).FirstOrDefault();

    private static void Give(SimContext c, Animal pup, Settler child, string? faction)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Pup;
        (pup.Owner, pup.Pen) = (child.Id.Value, child.Home);
        var need = w.Defs.NeedIndex(rules.Need);
        child.Needs[need] = Math.Min(1, child.Needs[need] + rules.Value);
        c.Events.Publish(new PupGiven(pup.Id, child.Id.Value, faction));
    }

    /// <summary>A faction that likes us sends a pup to a child, once a year.</summary>
    private static void SendPup(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Pup;
        var year = w.Day / w.Defs.Calendar.DaysPerYear;
        if (rules.Need.Length == 0 || w.Livestock.PupYear >= year || w.Defs.Livestock.Yarded.FirstOrDefault(k => k.Guards > 0) is not { } kind) return;
        var friend = w.Diplomacy.Factions.Where(f => f.Stance == Stance.Peace && f.Attitude >= rules.Attitude && !DiplomacyRules.Def(w, f).Brigands).OrderByDescending(f => f.Attitude).ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();
        if (friend is null || Rng(c, 1, 0x9_0B5UL).NextDouble() >= rules.Chance || ChildForPup(w, w.Map.StartPosition) is not { } child || YardRules.HomeFor(w, kind, w.Map.StartPosition) is null || w.AccessPoint(child.Home!.Value) is not { } door) return;
        w.Livestock.PupYear = year;
        var pup = Create(w, kind, Rng(c, 2, 0x9_0B5UL).NextDouble() < 0.5 ? Sex.Female : Sex.Male, Now(c) - 2, door);
        w.Livestock.Animals[pup.Id] = pup;
        Give(c, pup, child, friend.Id);
    }

    /// <summary>Which houses hear a cock this year's mornings.</summary>
    private static void HearCocks(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Crow;
        var cocks = rules.Earlier <= 0 ? [] : YardRules.Cocks(w, Now(c)).Select(a => w.GetBuilding(a.Pen!.Value)!.Position).ToList();
        foreach (var b in w.Buildings)
            if (w.Defs.Building(b.DefId).Beds > 0) w.GetState(b.Id)!.HearsCock = cocks.Any(at => at.DistanceTo(b.Position) <= rules.Reach);
    }
}
