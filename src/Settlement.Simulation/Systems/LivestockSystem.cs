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
/// The animals of the pens (stage С5; those of the yards are in LivestockSystem.Yard.cs): by day they graze around their herder, by night they lie in the pen; they eat, grow, breed, grow
/// old and starve. Also the grass, and the wandering herder who sells animals every summer.
/// </summary>
public sealed partial class LivestockSystem : ISimulationSystem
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
        if (c.Tick % DryTicks == 0) DryHay(c);
        FeedHorses(c);
        KeepTeams(c);
        foreach (var a in state.Animals.Values.ToList())
        {
            a.PreviousPosition = a.Position;
            if (a.Pen is { } pen && !w.IsComplete(pen)) Stray(c, a);
            if (!IsDriven(c, a) && Lives(c, a) && !(w.Livestock.Teams.Count > 0 && OxRules.IsYoked(w, a)))
            {
                if (YardRules.IsYard(w, a)) Potter(c, a);
                else Move(c, a);
            }
        }
        DriveTeams(w);
        Prowl(c);
        Drove(c);
    }

    private static double Now(SimContext c) => c.Tick * c.Dt / c.World.Defs.Calendar.SecondsPerDay;

    private static DeterministicRng Rng(SimContext c, int id, ulong salt) =>
        new(c.World.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)(id + 1)) ^ salt);

    // =====================================================================
    // Mornings
    // =====================================================================

    private const int DryTicks = 50;

    /// <summary>The cocks on the meadows dry in fair weather; rain, wet ground and snow spoil them.</summary>
    private static void DryHay(SimContext c)
    {
        var w = c.World;
        if (w.Livestock.Cocks.Count == 0) return;
        var rules = w.Defs.Livestock.Hay;
        var days = c.Dt * DryTicks / w.Defs.Calendar.SecondsPerDay;
        var wet = HayRules.IsRaining(w) || w.Climate.Wet > rules.MaxWet || HerdRules.IsSnowedIn(w);
        foreach (var cock in w.Livestock.Cocks.Values.ToList())
        {
            if (w.FindBuildingAt(cock.Place) is not null) { w.Livestock.Cocks.Remove(cock.Id); continue; } // built over
            if (!wet) { cock.Dry = Math.Min(1, cock.Dry + days / rules.DryDays); continue; }
            if (cock.Dry < 1) cock.Dry = Math.Min(cock.Dry, 0.7); // not made up yet: has to dry out again
            cock.Rotten += cock.Amount * rules.Rot * days;
            var lost = Math.Min(cock.Amount, (int)cock.Rotten);
            (cock.Rotten, cock.Amount, w.Livestock.HayRotted) = (cock.Rotten - lost, cock.Amount - lost, w.Livestock.HayRotted + lost);
            if (cock.Amount <= 0) w.Livestock.Cocks.Remove(cock.Id);
        }
    }

    /// <summary>The whole village goes to the meadows today.</summary>
    private static void CallToloka(SimContext c)
    {
        var w = c.World;
        if (!TolokaRules.IsDue(w)) return;
        w.Livestock.TolokaDay = w.Day;
        var rules = TolokaRules.Settings(w);
        var need = w.Defs.NeedIndex(rules.Need);
        foreach (var s in w.Settlers) s.Needs[need] = Math.Min(1, s.Needs[need] + rules.Value);
        var barn = TolokaRules.Barns(w).First();
        c.Events.Publish(new TolokaCalled(barn.Id, barn.Position));
    }

    /// <summary>A team without a driver or without work is let go; the oxen walk home or to the herd by themselves.</summary>
    private static void KeepTeams(SimContext c)
    {
        var w = c.World;
        if (w.Livestock.Teams.Count == 0) return;
        var rules = w.Defs.Livestock.Oxen;
        foreach (var (id, team) in w.Livestock.Teams.ToList())
        {
            var driver = w.GetSettler(new SettlerId(id));
            var busy = driver is not null && driver.Plan.Skip(driver.StepIndex).Any(p => p.Team);
            team.Idle = busy ? 0 : team.Idle + c.Dt;
            if (w.Livestock.Animals.GetValueOrDefault(team.Left) is not { } a || w.Livestock.Animals.GetValueOrDefault(team.Right) is not { } b || driver is null || team.Idle > rules.Idle)
            {
                w.Livestock.Teams.Remove(id);
                continue;
            }
            // The two learn to pull together only by pulling.
            if (busy && team.Oxen != team.PreviousOxen) a.Bond = b.Bond = Math.Min(1, a.Bond + c.Dt / w.Defs.Calendar.SecondsPerDay / rules.BondDays);
        }
    }

    private static void DriveTeams(GameWorld w)
    {
        foreach (var (id, team) in w.Livestock.Teams)
        {
            (team.PreviousOxen, team.PreviousRig) = (team.Oxen, team.Rig);
            OxRules.Follow(w, team, w.GetSettler(new SettlerId(id))!);
        }
    }

    private static void Morning(SimContext c)
    {
        var w = c.World;
        if (w.Livestock.HayRotted > 0) c.Events.Publish(new HaySpoilt(w.Livestock.HayRotted));
        w.Livestock.HayRotted = 0;
        CallToloka(c);
        var rules = w.Defs.Livestock;
        var now = Now(c);
        foreach (var pen in w.Livestock.Pastures.Keys.Where(id => w.GetBuilding(new BuildingId(id)) is null).ToList()) w.Livestock.Pastures.Remove(pen);
        foreach (var a in w.Livestock.Animals.Values.ToList())
        {
            var def = HerdRules.Def(w, a);
            if (HerdRules.AgeOf(a, now) > HerdRules.LifeOf(w, a)) { Lose(c, a, AnimalLost.Age); continue; }
            if (OxRules.HasEarnedRest(w, a, now)) { (a.Retired, a.Mate, a.Bond) = (true, null, 0); c.Events.Publish(new OxRetired(a.Id)); }
            if (a.Sex != Sex.Female) continue;
            var rng = Rng(c, a.Id, 0xB1_27_4UL);
            if (def.Yard > 0) { BreedInYard(c, a, def, rng, now); continue; }
            if (a.Due is { } due)
            {
                if (now < due) continue;
                a.Due = null;
                a.Young++;
                a.MilkUntil = now + rules.Milk.Days;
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
            if (a.Pen is not { } pen || w.Season.Id != def.BreedSeason || !HerdRules.IsAdult(w, a, now) || a.Health < rules.BreedHealth || a.Satiety < rules.BreedSatiety || MurrainRules.IsSick(a)) continue;
            var expected = HerdRules.HerdOf(w, pen).Where(x => x.Due is not null).Sum(x => HerdRules.Def(w, x).Room);
            if (!HerdRules.HasRoom(w, pen, def with { Room = def.Room + expected })) continue;
            if (HerdRules.HerdOf(w, pen).Any(x => x.Kind == a.Kind && OxRules.IsSire(w, x, now)) && rng.NextDouble() < def.Conceive) a.Due = now + def.Gestation;
        }
        Murrain(c);
        SendPup(c);
        HearCocks(c);
        OxRules.MatchUp(w); // after the old ones have left the yoke
    }

    internal static Animal Create(GameWorld w, AnimalDef def, Sex sex, double born, Vec2 at, bool ox = false)
    {
        var id = w.Livestock.NextId++;
        var names = ox && def.OxNames.Count > 0 ? def.OxNames : sex == Sex.Male ? def.MaleNames : def.Names;
        // A name nobody bears now, while there are any.
        var taken = w.Livestock.Animals.Values.Concat(w.Livestock.Drover?.Offers.Select(o => o.Animal) ?? []).Select(a => a.Name).ToList();
        var free = names.Where(n => !taken.Contains(n)).ToList();
        if (free.Count == 0) free = names;
        return new Animal(id, def.Id, sex, born, at) { Name = free.Count == 0 ? null : free[(int)(BirthRoll.Unit(w.Seed, id, 0xC0_4A_0002UL) * free.Count)] };
    }

    private static void Lose(SimContext c, Animal a, string cause)
    {
        var w = c.World;
        HerdGoods.Lose(w, a, leavesHide: cause is AnimalLost.Hunger or AnimalLost.Cold or AnimalLost.Age);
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
        var winter = w.Season.Growth <= 0;
        var yarded = YardRules.IsYard(w, a);
        a.Satiety = Math.Max(0, a.Satiety - days / HerdRules.Def(w, a).HungerDays * (winter && !yarded ? HayRules.ColdFactor(w, a.Pen) : 1));
        var freezes = winter && !yarded && rules.Cold.Weather.Contains(w.Weather.Id) && (a.Pen is not { } roof || w.BarnOf(roof) <= 0);
        // What it leaves at home gathers in the heap (Х4).
        if (!yarded && a.Satiety > 0 && a.Pen is { } yard && w.GetState(yard) is { } heap && HerdGoods.IsAtHome(w, a)) heap.Dung = Math.Min(w.Defs.Building(w.GetBuilding(yard)!.DefId).Herding!.Heap, heap.Dung + days * OxRules.DungPerDay(w, a, Now(c)));
        if (freezes) a.Health -= days * rules.Cold.Harm;
        if (a.Satiety <= 0) a.Health -= days / rules.StarveDays;
        if (MurrainRules.IsSick(a)) Ail(c, a, days);
        else if (a.Satiety > 0.2 && !freezes) a.Health = Math.Min(1, a.Health + days / rules.RecoverDays);
        if (a.Health <= 0) { Lose(c, a, a.Sick > 0 || a.ImmuneUntil > Now(c) + MurrainRules.Settings(w).ImmuneDays - 0.01 ? AnimalLost.Murrain : freezes && a.Satiety > 0 ? AnimalLost.Cold : AnimalLost.Hunger); return false; }
        if (a.Satiety > 0.2 && HerdRules.IsAdult(w, a, Now(c)))
        {
            // Milk by how well it is fed; an udder that is not emptied holds no more.
            if (HerdGoods.InMilk(w, a, Now(c))) a.Milk = Math.Min(HerdGoods.Udder(w, a), a.Milk + days * HerdRules.Def(w, a).Milk * a.Satiety);
            if (HerdRules.Def(w, a).Wool > 0) a.Fleece = Math.Min(1, a.Fleece + days / rules.Wool.Days);
        }
        if (a.Pen is not null) return true;
        a.Pen = HerdRules.PlaceFor(w, HerdRules.Def(w, a), a.Position);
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
        var (centre, spread) = pasture is not null ? (pasture.Place, HerdRules.Helper(w, home!.Id) ? rules.Spread * rules.Helper.Spread : rules.Spread) : home is null ? (a.Position, rules.Spread) : (home.Position, 0.0);
        var dark = w.DayPosition(seconds) is var hour && w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day)) is var (rise, set) && (hour < rise || hour > set);
        // Under the roof by night and in the cold and wet; before it, by the trough, at other times.
        var barn = home is null ? 0 : w.BarnOf(home.Id);
        var flees = home is not null && (HerdThreats.IsDanger(w, a.Position) || HerdThreats.IsDanger(w, home.Position));
        var inside = barn > 0 && (dark || flees || rules.IndoorWeather.Contains(w.Weather.Id) || rules.Cold.Weather.Contains(w.Weather.Id));
        var away = pasture is not null ? a.Position.DistanceTo(centre) > spread * 1.3 : home is not null && (!home.Footprint.Contains(a.Position) || barn > 0 && HerdRules.IsUnderRoof(w, a) != inside);
        // On its way out when the herd is called home, or the other way round: it turns.
        if (home is not null && a.Path is { Count: > 0 } way && home.Footprint.Contains(way[^1]) != (pasture is null)) (a.Path, a.Timer) = (null, 0);
        if (away) a.Timer = Math.Min(a.Timer, 1.5);
        if (a.Path is null && a.Timer <= 0) SetOut(c, a, centre, spread, away, inside);
        if (a.Path is { } path)
        {
            var budget = HerdRules.Def(w, a).Speed * w.WalkSpeedFactor * (0.6 + 0.4 * a.Health) * (away ? (flees ? w.Defs.Livestock.Beasts.Panic : 1) * (pasture is null && home is not null && HerdRules.HasBell(w, home.Id) ? rules.Bell.Speed : 1) : 0.55) * c.Dt;
            var stood = w.Nav.CellOf(a.Position);
            (a.Position, a.PathIndex) = Walker.Walk(w.Nav, a.Position, path, a.PathIndex, budget);
            a.Activity = AnimalActivity.Walking;
            // The way to the meadow and home is trodden by many hoofs; strolling about it wears nothing.
            if (away && w.Nav.CellOf(a.Position) is var now && now != stood) w.Tread(now.X, now.Y, w.Defs.Trails.Hoof);
            if (a.PathIndex < path.Count) return;
            a.Path = null;
            var rng = Rng(c, a.Id, 0x7E57UL);
            a.Timer = rules.GrazeTime[0] + (rules.GrazeTime[1] - rules.GrazeTime[0]) * rng.NextDouble();
        }

        a.Timer -= c.Dt;
        var eats = !dark && (pasture is not null || a.Pen is null) && a.Satiety < 1;
        if (eats)
        {
            var def = HerdRules.Def(w, a);
            var unit = def.Eats * def.HungerDays * HerdRules.Size(w, a, Now(c)); // grass from empty to full
            var bite = HerdRules.Bite(w, a.Position, c.Dt / rules.FillTime * unit);
            a.Satiety = Math.Min(1, a.Satiety + bite / unit);
            if (bite <= 0) a.Timer = Math.Min(a.Timer, 1); // bare here: on it goes
        }
        else if (home is not null && pasture is null && a.Satiety < (dark ? 0.6 : 0.95) && home.Footprint.Contains(a.Position)) eats = EatsHay(c, a, home.Id) && !dark;
        a.Activity = eats ? AnimalActivity.Grazing : dark || MurrainRules.IsSick(a) && (c.Tick / 100 + a.Id) % 4 != 0 ? AnimalActivity.Lying : AnimalActivity.Standing;
    }

    /// <summary>Eats of the hay in the trough of its pen, if there is any.</summary>
    private static bool EatsHay(SimContext c, Animal a, BuildingId pen)
    {
        var w = c.World;
        var hay = HayRules.Resource(w);
        if (w.GetState(pen)?.Input is not { } trough || trough.Amount(hay) <= 0) return false;
        var def = HerdRules.Def(w, a);
        var share = Math.Min(1 - a.Satiety, c.Dt / w.Defs.Livestock.FillTime);
        var eaten = w.Livestock.Nibbled.GetValueOrDefault(pen.Value) + share * def.Eats * def.HungerDays * HerdRules.Size(w, a, Now(c)) * w.Defs.Livestock.Hay.PerGrass;
        a.Satiety += share;
        if (eaten >= 1)
        {
            var taken = trough.TakeUnreserved(hay, (int)eaten);
            w.Stats.Consumed(hay, taken);
            eaten -= (int)eaten;
        }
        w.Livestock.Nibbled[pen.Value] = eaten;
        return true;
    }

    /// <summary>Horses eat from the stores while no grass grows: hay, or else grain that is not kept for sowing. With neither they die one by one.</summary>
    private static void FeedHorses(SimContext c)
    {
        var w = c.World;
        var (state, rules) = (w.Livestock, w.Defs.Livestock.Horses);
        if (rules.Resource.Length == 0 || !HayRules.IsFeedingTime(w) || w.StockTotal(rules.Resource) is var stabled && HayRules.Horses(w) is var horses && horses == 0) { state.HorsesHungry = 0; return; }
        var days = c.Dt / w.Defs.Calendar.SecondsPerDay;
        state.HorsesAte += horses * rules.Hay * days;
        if (state.HorsesAte < 1) return;
        state.HorsesAte -= 1;
        var hay = HayRules.Resource(w);
        if (w.TakeFromStorages(hay, 1, w.Map.StartPosition) > 0) { w.Stats.Consumed(hay, 1); state.HorsesHungry = 0; return; }
        // A unit of hay is so much of a day for one horse; grain is given in whole units, now and then.
        var grain = rules.Feed;
        var spare = w.Storages().Sum(x => x.Storage.Available(grain)) - SoilRules.SeedKept(w, grain);
        if (spare > 0)
        {
            state.HorsesHungry = 0;
            if (Rng(c, 0, 0x60_25UL).NextDouble() < rules.Grain / rules.Hay && w.TakeFromStorages(grain, 1, w.Map.StartPosition) > 0) w.Stats.Consumed(grain, 1);
            return;
        }
        state.HorsesHungry += 1 / (horses * rules.Hay);
        if (state.HorsesHungry < rules.StarveDays) return;
        state.HorsesHungry = 0;
        if (stabled > 0 && w.TakeFromStorages(rules.Resource, 1, w.Map.StartPosition) > 0) c.Events.Publish(new HorseLost());
    }

    /// <summary>Picks a place to go: around the herder with grass left, or a free corner of the pen.</summary>
    private static void SetOut(SimContext c, Animal a, Vec2 centre, double spread, bool away, bool inside)
    {
        var w = c.World;
        var rng = Rng(c, a.Id, 0x5E70UL);
        a.Timer = 10;
        Vec2? goal = null;
        var most = -1.0;
        var pen = spread == 0 ? w.GetBuilding(a.Pen!.Value) : null;
        var barn = pen is null ? 0 : w.BarnOf(pen.Id);
        for (var i = 0; i < 6; i++)
        {
            Vec2 p;
            if (pen is not null)
            {
                var f = pen.Footprint;
                var (back, front) = barn <= 0 ? (1.25 - f.Depth / 2, f.Depth / 2 - 1.25) : inside ? (1.2 - f.Depth / 2, barn - 1.2 - f.Depth / 2) : (barn + 0.6 - f.Depth / 2, f.Depth / 2 - 1.25);
                p = f.ToWorld(new Vec2((rng.NextDouble() - 0.5) * (f.Width - 2.5), back + (front - back) * rng.NextDouble()));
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
        a.Path = away && Lane(w, a, to, outward: pen is null) is { } lane ? lane : Pathfinder.FindPath(w.Nav, a.Position, to);
        a.PathIndex = 0;
        // The path ends in the middle of a cell: the last step goes to the very place.
        if (a.Path is { Count: > 0 } path) path[^1] = to;
    }

    /// <summary>Cattle go one after another: by the same way between the gate and the pasture, so that they tread a path. Null for a short way or a hurried one.</summary>
    private static List<Vec2>? Lane(GameWorld w, Animal a, Vec2 to, bool outward)
    {
        if (a.Pen is not { } pen || !w.Livestock.Pastures.TryGetValue(pen.Value, out var pasture) || w.AccessPoint(pen) is not { } gate) return null;
        var length = gate.DistanceTo(pasture.Place);
        if (length < 8 || a.Position.DistanceTo(outward ? gate : pasture.Place) > length / 2 || HerdThreats.IsDanger(w, a.Position)) return null;
        if (Pathfinder.FindPath(w.Nav, gate, pasture.Place) is not { Count: > 0 } lane) return null;
        if (!outward) lane.Reverse();
        // It joins the way and leaves it where that is nearest: whoever is past the gate already does not turn back to it.
        int Nearest(Vec2 at) => Enumerable.Range(0, lane.Count).MinBy(i => lane[i].DistanceTo(at));
        var (from, turn) = (Nearest(a.Position), Nearest(to));
        if (turn <= from) return null;
        lane = lane.GetRange(from, turn - from + 1);
        if (Pathfinder.FindPath(w.Nav, a.Position, lane[0]) is not { } first || Pathfinder.FindPath(w.Nav, lane[^1], to) is not { } last) return null;
        return [.. first, .. lane.Skip(1), .. last];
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
            case DroverPhase.Arriving or DroverPhase.Staying when QuarantineRules.IsClosed(w): // nobody is let in (С6, Б4)
                Depart();
                break;
            case DroverPhase.Arriving when Walk():
                drover.Phase = DroverPhase.Staying;
                drover.LeavesAt = Now(c) + rules.StayDays;
                c.Events.Publish(new DroverArrived(drover.Position));
                break;
            case DroverPhase.Staying when Now(c) >= drover.LeavesAt || drover.Offers.Count == 0:
                Depart();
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

        void Depart()
        {
            drover.Phase = DroverPhase.Leaving;
            (drover.Path, drover.PathIndex) = (Pathfinder.FindPath(w.Nav, drover.Position, drover.Exit), 0);
            c.Events.Publish(new DroverLeft());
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
        if (rules.Offers.Count == 0 || w.SettlerCount == 0 || QuarantineRules.IsClosed(w)) return;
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
        {
            var a = Create(w, w.Defs.Animal(o.Kind), o.Sex == "male" ? Sex.Male : Sex.Female, Now(c) - o.AgeDays, entry, o.Trained is not null);
            (a.Ox, a.Trained) = (o.Trained is not null, o.Trained ?? 0);
            drover.Offers.Add(new AnimalOffer(a, o.Coins, o.Grain));
        }
        foreach (var o in drover.Offers) o.Animal.Fleece = 0.5;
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
