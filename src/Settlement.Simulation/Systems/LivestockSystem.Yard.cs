using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Pigs, hens and dogs about the houses (stage С5, Х5).</summary>
public sealed partial class LivestockSystem
{
    /// <summary>In season a grown female has young if there is a male anywhere in the village (nobody shuts them in) and room by some house.</summary>
    private static void BreedInYard(SimContext c, Animal a, AnimalDef def, DeterministicRng rng, double now)
    {
        var w = c.World;
        if (a.Due is { } due)
        {
            if (now < due) return;
            a.Due = null;
            for (var i = 1 + (int)(rng.NextDouble() * def.Litter); i > 0 && HerdRules.PlaceFor(w, def, a.Position) is { } home; i--)
            {
                a.Young++;
                var young = Create(w, def, rng.NextDouble() < 0.5 ? Sex.Female : Sex.Male, now, a.Position);
                (young.Pen, young.Satiety, young.Health) = (home, 0.8, Math.Max(0.5, a.Health));
                w.Livestock.Animals[young.Id] = young;
                c.Events.Publish(new AnimalBorn(young.Id, a.Id));
                if (def.Guards > 0 && ChildForPup(w, a.Position, young.Id) is { } child) Give(c, young, child, null);
            }
            return;
        }
        var rules = w.Defs.Livestock;
        if (a.Pen is null || w.Season.Id != def.BreedSeason || !HerdRules.IsAdult(w, a, now) || a.Health < rules.BreedHealth || a.Satiety < rules.BreedSatiety || HerdRules.PlaceFor(w, def, a.Position) is null) return;
        if (YardRules.All(w).Any(x => x.Kind == a.Kind && x.Sex == Sex.Male && HerdRules.IsAdult(w, x, now)) && rng.NextDouble() < def.Conceive) a.Due = now + def.Gestation;
    }

    /// <summary>Goes about the house by day, eats what is left there, and comes to the door for the night and in bad weather.</summary>
    private static void Potter(SimContext c, Animal a)
    {
        var w = c.World;
        if (!w.Nav.IsWalkable(a.Position) && SettlerSystem.NearestFreeCell(w, a.Position) is { } dry) (a.Position, a.PreviousPosition, a.Path) = (dry, dry, null);
        var rules = w.Defs.Livestock;
        var def = HerdRules.Def(w, a);
        var seconds = c.Tick * c.Dt;
        var home = a.Pen is { } id ? w.GetBuilding(id) : null;
        var hour = w.DayPosition(seconds);
        var (rise, set) = w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day));
        var rests = hour < rise || hour > set || rules.IndoorWeather.Contains(w.Weather.Id) || w.Season.Growth <= 0 && rules.Cold.Weather.Contains(w.Weather.Id);
        // A hungry pig goes for the fields, a dog about with its child (Х6).
        var field = Rooted(c, a, def, home, rests);
        var friend = !rests && a.Owner is { } child && w.GetSettler(new Population.SettlerId(child)) is { Sheltered: false } pal && home is not null && pal.Position.DistanceTo(home.Position) <= rules.Pup.Follow && FamilyRules.IsChild(w, pal) && w.Nav.RegionOf(pal.Position) == w.Nav.RegionOf(a.Position) ? pal : null;
        var (about, range) = field is not null ? (field.Position, 3.0) : friend is not null ? (friend.Position, 2.5) : (home?.Position ?? a.Position, rules.Yard.Range);
        var door = home is null ? a.Position : w.AccessPoint(home.Id) ?? a.Position;
        var away = home is not null && (rests ? a.Position.DistanceTo(door) > 2.2 : field is not null ? !field.Footprint.Contains(a.Position) : a.Position.DistanceTo(about) > range * 1.4);
        if (a.Path is { Count: > 0 } way && home is not null && rests && way[^1].DistanceTo(door) > 2.2) (a.Path, a.Timer) = (null, 0);
        if (away) a.Timer = Math.Min(a.Timer, 1.5);
        if (a.Path is null && a.Timer <= 0) Wander(c, a, home is null ? a.Position : rests || away && field is null && friend is null ? door : about, rests ? 1.8 : away && field is null && friend is null ? 3 : range, rests && !away);

        if (field is not null) Root(c, a, field);
        else Feed(c, a, def, rests);
        LayEggs(c, a, def);

        if (a.Path is { } path)
        {
            var budget = def.Speed * w.WalkSpeedFactor * (0.6 + 0.4 * a.Health) * (away ? 1 : 0.6) * c.Dt;
            (a.Position, a.PathIndex) = Walker.Walk(w.Nav, a.Position, path, a.PathIndex, budget);
            a.Activity = AnimalActivity.Walking;
            if (a.PathIndex < path.Count) return;
            a.Path = null;
            var rng = Rng(c, a.Id, 0x7E57UL);
            a.Timer = rules.GrazeTime[0] + (rules.GrazeTime[1] - rules.GrazeTime[0]) * rng.NextDouble();
        }
        a.Timer -= c.Dt;
        // It pecks and roots most of the day, and now and then looks about.
        a.Activity = rests && !away ? AnimalActivity.Lying : (c.Tick / 60 + a.Id * 7) % 5 < 3 ? AnimalActivity.Grazing : AnimalActivity.Standing;
    }

    /// <summary>Finds a part of its food by itself, takes the rest from what the house has left; a hungry one gets grain that is over.</summary>
    private static void Feed(SimContext c, Animal a, AnimalDef def, bool rests)
    {
        var w = c.World;
        if (!rests) a.Satiety = Math.Min(1, a.Satiety + c.Dt / w.Defs.Calendar.SecondsPerDay / def.HungerDays * YardRules.Forage(w, def));
        if (a.Satiety > 0.95 || a.Pen is not { } home || w.GetState(home) is not { } state) return;
        var full = def.Eats * def.HungerDays * HerdRules.Size(w, a, Now(c)); // scraps from empty to full
        var share = Math.Min(Math.Min(1 - a.Satiety, c.Dt / w.Defs.Livestock.FillTime), state.Scraps / full);
        a.Satiety += share;
        state.Scraps = Math.Max(0, state.Scraps - share * full);
        var yard = YardRules.Settings(w);
        if (state.Scraps >= 0.05 || a.Satiety > 0.5 || (c.Tick + a.Id) % 50 != 0 || !YardRules.MaySpareGrain(w) || w.TakeFromStorages(yard.Grain, 1, a.Position) <= 0) return;
        w.Stats.Consumed(yard.Grain, 1);
        YardRules.AddScraps(w, home, yard.GrainWorth);
    }

    private static void LayEggs(SimContext c, Animal a, AnimalDef def)
    {
        var w = c.World;
        if (def.Eggs <= 0 || a.Sex != Sex.Female || a.Satiety < 0.3 || a.Pen is not { } home || w.GetState(home) is not { } state || !HerdRules.IsAdult(w, a, Now(c))) return;
        a.Milk = Math.Min(1.5, a.Milk + c.Dt / w.Defs.Calendar.SecondsPerDay * def.Eggs * a.Satiety * (w.Season.Growth <= 0 ? YardRules.Settings(w).WinterEggs : 1));
        if (a.Milk < 1 || YardRules.Larder(w, state) is not { FreeSpace: > 0 } nest) return;
        a.Milk -= 1;
        nest.Add(YardRules.Settings(w).Eggs, 1);
        w.Stats.Produced(YardRules.Settings(w).Eggs, 1);
    }

    /// <summary>A few steps to some place about <paramref name="centre"/>.</summary>
    private static void Wander(SimContext c, Animal a, Vec2 centre, double far, bool settled)
    {
        var w = c.World;
        a.Timer = 10;
        if (settled) return;
        var rng = Rng(c, a.Id, 0x5E70UL);
        for (var i = 0; i < 5; i++)
        {
            var angle = rng.NextDouble() * Math.Tau;
            var to = centre + new Vec2(Math.Cos(angle), Math.Sin(angle)) * (Math.Sqrt(rng.NextDouble()) * far);
            if (!w.Map.InWorldBounds(to) || !w.Nav.IsGround(to) || !w.Nav.IsWalkable(to) || w.Nav.RegionOf(to) != w.Nav.RegionOf(a.Position)) continue;
            a.Path = Pathfinder.FindPath(w.Nav, a.Position, to);
            a.PathIndex = 0;
            if (a.Path is { Count: > 0 } path) path[^1] = to;
            return;
        }
    }
}
