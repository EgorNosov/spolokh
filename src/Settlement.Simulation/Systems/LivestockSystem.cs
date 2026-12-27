using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Cows and sheep (stage С5): by day they graze around their herder, by night they lie in the pen; they eat, grow, breed, grow
/// old and starve. Also the grass, and the wandering herder who sells animals every summer.
/// </summary>
public sealed class LivestockSystem : ISimulationSystem
{
    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.Defs.Livestock.Kinds.Count == 0) return;
        var state = w.Livestock;
        if (state.Day != w.Day)
        {
            state.Day = w.Day;
            HerdRules.GrowGrass(w);
            Morning(c);
        }
        foreach (var a in state.Animals.Values.ToList())
        {
            a.PreviousPosition = a.Position;
            if (a.Pen is { } pen && !w.IsComplete(pen)) Stray(c, a);
            if (Lives(c, a)) Move(c, a);
        }
        Drove(c);
    }

    private static double Now(SimContext c) => c.Tick * c.Dt / c.World.Defs.Calendar.SecondsPerDay;

    private static DeterministicRng Rng(SimContext c, int id, ulong salt) =>
        new(c.World.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)(id + 1)) ^ salt);

    // =====================================================================
    // Mornings
    // =====================================================================

    private static void Morning(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Livestock;
        var now = Now(c);
        foreach (var pen in w.Livestock.Pastures.Keys.Where(id => w.GetBuilding(new BuildingId(id)) is null).ToList()) w.Livestock.Pastures.Remove(pen);
        foreach (var a in w.Livestock.Animals.Values.ToList())
        {
            var def = HerdRules.Def(w, a);
            if (HerdRules.AgeOf(a, now) > HerdRules.LifeOf(w, a)) { Lose(c, a, AnimalLost.Age); continue; }
            if (a.Sex != Sex.Female) continue;
            var rng = Rng(c, a.Id, 0xB1_27_4UL);
            if (a.Due is { } due)
            {
                if (now < due) continue;
                a.Due = null;
                for (var i = rng.NextDouble() < def.Twins ? 2 : 1; i > 0; i--)
                {
                    var young = Create(w, def, rng.NextDouble() < 0.5 ? Sex.Female : Sex.Male, now, a.Position);
                    (young.Pen, young.StraysSince, young.Satiety, young.Health) = (a.Pen, a.StraysSince, 0.8, Math.Max(0.5, a.Health));
                    w.Livestock.Animals[young.Id] = young;
                    c.Events.Publish(new AnimalBorn(young.Id, a.Id));
                }
                continue;
            }
            // In season, fed and healthy, with a grown male in the same pen and room for the young.
            if (a.Pen is not { } pen || w.Season.Id != def.BreedSeason || !HerdRules.IsAdult(w, a, now) || a.Health < rules.BreedHealth || a.Satiety < rules.BreedSatiety) continue;
            var expected = HerdRules.HerdOf(w, pen).Where(x => x.Due is not null).Sum(x => HerdRules.Def(w, x).Room);
            if (!HerdRules.HasRoom(w, pen, def with { Room = def.Room + expected })) continue;
            if (HerdRules.HerdOf(w, pen).Any(x => x.Kind == a.Kind && x.Sex == Sex.Male && HerdRules.IsAdult(w, x, now)) && rng.NextDouble() < def.Conceive) a.Due = now + def.Gestation;
        }
    }

    private static Animal Create(GameWorld w, AnimalDef def, Sex sex, double born, Vec2 at)
    {
        var id = w.Livestock.NextId++;
        var names = sex == Sex.Male ? def.MaleNames : def.Names;
        // A name nobody bears now, while there are any.
        var taken = w.Livestock.Animals.Values.Concat(w.Livestock.Drover?.Offers.Select(o => o.Animal) ?? []).Select(a => a.Name).ToList();
        var free = names.Where(n => !taken.Contains(n)).ToList();
        if (free.Count == 0) free = names;
        return new Animal(id, def.Id, sex, born, at) { Name = free.Count == 0 ? null : free[(int)(BirthRoll.Unit(w.Seed, id, 0xC0_4A_0002UL) * free.Count)] };
    }

    private static void Lose(SimContext c, Animal a, string cause)
    {
        c.World.Livestock.Animals.Remove(a.Id);
        c.Events.Publish(new AnimalLost(a, cause));
    }

    private static void Stray(SimContext c, Animal a) => (a.Pen, a.StraysSince, a.Path) = (null, Now(c), null);

    // =====================================================================
    // Every tick
    // =====================================================================

    /// <summary>Hunger, health and a home; false = it is gone.</summary>
    private static bool Lives(SimContext c, Animal a)
    {
        var w = c.World;
        var rules = w.Defs.Livestock;
        var days = c.Dt / w.Defs.Calendar.SecondsPerDay;
        // TEMP (Х1): there is no hay yet, so in winter nobody starves (docs/STATUS.md).
        var floor = w.Season.Growth <= 0 ? Math.Min(a.Satiety, rules.WinterFloor) : 0;
        a.Satiety = Math.Max(floor, a.Satiety - days / HerdRules.Def(w, a).HungerDays);
        if (a.Satiety <= 0) a.Health -= days / rules.StarveDays;
        else if (a.Satiety > 0.2) a.Health = Math.Min(1, a.Health + days / rules.RecoverDays);
        if (a.Health <= 0) { Lose(c, a, AnimalLost.Hunger); return false; }
        if (a.Pen is not null) return true;
        a.Pen = HerdRules.PenFor(w, HerdRules.Def(w, a));
        if (a.Pen is not null) a.Path = null;
        else if (Now(c) - a.StraysSince > rules.StrayDays) { Lose(c, a, AnimalLost.Strayed); return false; }
        return true;
    }

    private static void Move(SimContext c, Animal a)
    {
        var w = c.World;
        // Something was built where it stood, or the ice went from under it: it gets out to the nearest dry ground.
        if (!w.Nav.IsWalkable(a.Position) && SettlerSystem.NearestFreeCell(w, a.Position) is { } dry) (a.Position, a.PreviousPosition, a.Path) = (dry, dry, null);
        var rules = w.Defs.Livestock;
        var seconds = c.Tick * c.Dt;
        var pasture = a.Pen is { } pen ? HerdRules.Out(w, pen, seconds) : null;
        var home = a.Pen is { } own ? w.GetBuilding(own) : null;
        // Where it should be about: by the herder, in the pen, or where it is when it has none.
        var (centre, spread) = pasture is not null ? (pasture.Place, rules.Spread) : home is null ? (a.Position, rules.Spread) : (home.Position, 0.0);
        var away = pasture is not null ? a.Position.DistanceTo(centre) > spread * 1.3 : home is not null && !home.Footprint.Contains(a.Position);
        // On its way out when the herd is called home, or the other way round: it turns.
        if (home is not null && a.Path is { Count: > 0 } way && home.Footprint.Contains(way[^1]) != (pasture is null)) (a.Path, a.Timer) = (null, 0);
        if (away) a.Timer = Math.Min(a.Timer, 1.5);
        if (a.Path is null && a.Timer <= 0) SetOut(c, a, centre, spread, away);
        if (a.Path is { } path)
        {
            var budget = HerdRules.Def(w, a).Speed * w.WalkSpeedFactor * (0.6 + 0.4 * a.Health) * (away ? 1 : 0.55) * c.Dt;
            (a.Position, a.PathIndex) = Walker.Walk(w.Nav, a.Position, path, a.PathIndex, budget);
            a.Activity = AnimalActivity.Walking;
            if (a.PathIndex < path.Count) return;
            a.Path = null;
            var rng = Rng(c, a.Id, 0x7E57UL);
            a.Timer = rules.GrazeTime[0] + (rules.GrazeTime[1] - rules.GrazeTime[0]) * rng.NextDouble();
        }

        a.Timer -= c.Dt;
        var dark = w.DayPosition(seconds) is var hour && w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day)) is var (rise, set) && (hour < rise || hour > set);
        var eats = !dark && (pasture is not null || a.Pen is null) && a.Satiety < 1;
        if (eats)
        {
            var def = HerdRules.Def(w, a);
            var unit = def.Eats * def.HungerDays * HerdRules.Size(w, a, Now(c)); // grass from empty to full
            var bite = HerdRules.Bite(w, a.Position, c.Dt / rules.FillTime * unit);
            a.Satiety = Math.Min(1, a.Satiety + bite / unit);
            if (bite <= 0) a.Timer = Math.Min(a.Timer, 1); // bare here: on it goes
        }
        a.Activity = eats ? AnimalActivity.Grazing : dark ? AnimalActivity.Lying : AnimalActivity.Standing;
    }

    /// <summary>Picks a place to go: around the herder with grass left, or a free corner of the pen.</summary>
    private static void SetOut(SimContext c, Animal a, Vec2 centre, double spread, bool away)
    {
        var w = c.World;
        var rng = Rng(c, a.Id, 0x5E70UL);
        a.Timer = 10;
        Vec2? goal = null;
        var most = -1.0;
        var pen = spread == 0 ? w.GetBuilding(a.Pen!.Value) : null;
        for (var i = 0; i < 6; i++)
        {
            Vec2 p;
            if (pen is not null)
            {
                var f = pen.Footprint;
                p = f.ToWorld(new Vec2((rng.NextDouble() - 0.5) * (f.Width - 2.5), (rng.NextDouble() - 0.5) * (f.Depth - 2.5)));
            }
            else
            {
                // A few steps further on, or over to the herder when it is far from him.
                var (angle, far) = (rng.NextDouble() * Math.Tau, away ? Math.Sqrt(rng.NextDouble()) * spread : 1.5 + 3 * rng.NextDouble());
                p = (away ? centre : a.Position) + new Vec2(Math.Cos(angle), Math.Sin(angle)) * far;
                if (p.DistanceTo(centre) > spread * 1.2) continue;
            }
            if (!w.Map.InWorldBounds(p) || !w.Nav.IsGround(p) || w.Nav.RegionOf(p) != w.Nav.RegionOf(a.Position)) continue;
            // Not on top of another one; on a meadow, where there is the most to eat.
            var near = w.Livestock.Animals.Values.Where(o => o.Id != a.Id).Select(o => (o.Path is { Count: > 0 } to ? to[^1] : o.Position).DistanceTo(p)).DefaultIfEmpty(9).Min();
            var worth = Math.Min(near, 2.5) / 2.5 + (pen is null ? HerdRules.ShareAt(w, HerdRules.SquareAt(w, p)) * 2 : 0);
            if (worth > most) (goal, most) = (p, worth);
        }
        // At home it mostly stands where it is.
        if (goal is not { } to || pen is not null && !away && rng.NextDouble() < 0.8) return;
        a.Path = Pathfinder.FindPath(w.Nav, a.Position, to);
        a.PathIndex = 0;
        // The path ends in the middle of a cell: the last step goes to the very place.
        if (a.Path is { Count: > 0 } path) path[^1] = to;
    }

    // =====================================================================
    // The wandering herder
    // =====================================================================

    private static void Drove(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Drover;
        if (w.Livestock.Drover is not { } drover)
        {
            if (c.Tick % 50 == 0) TryCome(c, rules);
            return;
        }
        drover.PreviousPosition = drover.Position;
        switch (drover.Phase)
        {
            case DroverPhase.Arriving when Walk():
                drover.Phase = DroverPhase.Staying;
                drover.LeavesAt = Now(c) + rules.StayDays;
                c.Events.Publish(new DroverArrived(drover.Position));
                break;
            case DroverPhase.Staying when Now(c) >= drover.LeavesAt || drover.Offers.Count == 0:
                drover.Phase = DroverPhase.Leaving;
                (drover.Path, drover.PathIndex) = (Pathfinder.FindPath(w.Nav, drover.Position, drover.Exit), 0);
                c.Events.Publish(new DroverLeft());
                break;
            case DroverPhase.Leaving when Walk():
                w.Livestock.Drover = null;
                return;
        }
        // His animals keep about him, each at its place.
        for (var i = 0; i < drover.Offers.Count; i++)
        {
            var a = drover.Offers[i].Animal;
            a.PreviousPosition = a.Position;
            var angle = a.Id * 2.4;
            var place = drover.Position + new Vec2(Math.Cos(angle), Math.Sin(angle)) * (2.2 + a.Id % 3);
            var way = place - a.Position;
            var step = rules.WalkSpeed * w.WalkSpeedFactor * 1.15 * c.Dt;
            var moves = way.Length > (drover.Phase == DroverPhase.Staying ? 0.05 : 1);
            if (moves) a.Position = way.Length <= step ? place : a.Position + way * (step / way.Length);
            a.Activity = moves ? AnimalActivity.Walking : drover.Phase == DroverPhase.Staying && (c.Tick / 200 + a.Id) % 3 != 0 ? AnimalActivity.Grazing : AnimalActivity.Standing;
        }

        // A new way if the old one is cut (ice that broke up, a wall); without any he is let go.
        bool Walk()
        {
            if (drover.Path is not { } path || path.Skip(drover.PathIndex).Take(2).Any(p => !w.Nav.IsWalkable(p)))
            {
                (drover.Path, drover.PathIndex) = (Pathfinder.FindPath(w.Nav, drover.Position, drover.Phase == DroverPhase.Arriving ? Halt(w) ?? drover.Exit : drover.Exit), 0);
                if (drover.Path is null) return true;
            }
            (drover.Position, drover.PathIndex) = Walker.Walk(w.Nav, drover.Position, drover.Path, drover.PathIndex, rules.WalkSpeed * w.WalkSpeedFactor * c.Dt);
            return drover.PathIndex >= drover.Path.Count;
        }
    }

    private static void TryCome(SimContext c, DroverSettings rules)
    {
        var w = c.World;
        var state = w.Livestock;
        if (rules.Offers.Count == 0 || w.SettlerCount == 0) return;
        var year = w.Day / w.Defs.Calendar.DaysPerYear;
        var day = w.Day % w.Defs.Calendar.DaysPerYear;
        // Nobody drives animals into a fight, and beginners have enough to learn.
        if (!state.DroverCalled && (state.LastDroverYear >= year || day < rules.Days[0] || day > rules.Days[1] || w.EnemyCount > 0 || w.TutorialStep is not null)) return;
        state.DroverCalled = false;
        if (Halt(w) is not { } halt || w.EdgeEntry(halt) is not { } entry || Pathfinder.FindPath(w.Nav, entry, halt) is not { } path) return;
        state.LastDroverYear = year;
        var drover = new Drover(entry, entry) { Path = path };
        state.Drover = drover;
        foreach (var o in rules.Offers)
            drover.Offers.Add(new AnimalOffer(Create(w, w.Defs.Animal(o.Kind), o.Sex == "male" ? Sex.Male : Sex.Female, Now(c) - o.AgeDays, entry), o.Coins, o.Grain));
    }

    /// <summary>Open ground by the first store, clear of buildings.</summary>
    private static Vec2? Halt(GameWorld w)
    {
        var from = w.StoragesByDistance(w.Map.StartPosition).Select(x => w.AccessPoint(x.Building.Id)).FirstOrDefault(x => x is not null) ?? w.Map.StartPosition;
        var region = w.Nav.RegionOf(from);
        for (var far = 10.0; far <= 34; far += 4)
            for (var i = 0; i < 12; i++)
            {
                var p = from + new Vec2(Math.Cos(i * Math.Tau / 12), Math.Sin(i * Math.Tau / 12)) * far;
                bool Free(Vec2 q) => w.Map.InWorldBounds(q) && w.Nav.IsGround(q) && w.Nav.RegionOf(q) == region && w.FindBuildingAt(q) is null && w.FindRoadAt(q) is null;
                if (Free(p) && Enumerable.Range(0, 6).All(k => Free(p + new Vec2(Math.Cos(k * Math.Tau / 6), Math.Sin(k * Math.Tau / 6)) * 4))) return p;
            }
        return w.Nav.IsGround(from) ? from : null;
    }
}
