using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Core.Randomness;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Random and contextual events (threats.json). Once a day: with <c>dailyChance</c> one event is
/// drawn, weighted, among those whose conditions hold (day, cooldown, season, weather, population,
/// something to hit). After any event come <c>minDaysBetween</c> quiet days. The draw depends only
/// on the seed and the day.
/// </summary>
public sealed class EventSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.ForcedEvents.Count > 0)
        {
            var forced = new DeterministicRng(w.Seed ^ (0x94D049BB133111EBUL * (ulong)(c.Tick + 1)) ^ 0xF0CEUL);
            foreach (var id in w.ForcedEvents.ToList())
                if (!Trigger(c, w.Defs.Threats.Events.First(e => e.Id == id), forced))
                    c.Events.Publish(new ThreatImpossible(id));
            w.ForcedEvents.Clear();
        }
        if (w.NightEvent is { } planned && w.Night && w.DayPosition(c.Tick * c.Dt) is var hour && (hour >= w.NightEventAt || hour < 0.5))
        {
            w.NightEvent = null;
            if (w.ThreatsEnabled && w.Defs.Threats.Events.FirstOrDefault(e => e.Id == planned) is { } due && CanHappen(w, due))
                Trigger(c, due, new DeterministicRng(w.Seed ^ (0x9FB21C651E98DF25UL * (ulong)(w.Day + 1)) ^ 0x4167UL), quiet: true);
        }
        if (w.Omen is { } omen && w.Day >= omen.Due)
        {
            w.Omen = null;
            // The cooldown was counted from the omen, so only what it needs on the day is asked for.
            if (w.ThreatsEnabled && w.Defs.Threats.Events.FirstOrDefault(e => e.Id == omen.Event) is { } come)
                Trigger(c, come, new DeterministicRng(w.Seed ^ (0xD1B54A32D192ED03UL * (ulong)(w.Day + 1)) ^ 0x03E4UL), place: omen.Place);
        }
        if (w.LastEventRollDay == w.Day) return;
        w.LastEventRollDay = w.Day;
        if (!w.ThreatsEnabled || w.Day == 0) return;
        var threats = w.Defs.Threats;
        if (w.Day - w.LastThreatDay <= threats.MinDaysBetween) return;

        var rng = new DeterministicRng(w.Seed ^ (0xD1B54A32D192ED03UL * (ulong)(w.Day + 1)) ^ 0xE7E47UL);
        if (rng.NextDouble() >= threats.DailyChance * w.Difficulty.ThreatChance) return;
        var options = threats.Events.Where(e => !e.OnDemand && CanHappen(w, e)).ToList();
        if (options.Count == 0) return;
        var roll = rng.NextDouble() * options.Sum(e => e.Weight);
        var chosen = options[^1];
        foreach (var e in options)
        {
            roll -= e.Weight;
            if (roll < 0) { chosen = e; break; }
        }
        if (chosen.Omen is not null) { Foretell(w, chosen); return; }
        // Some come by night (С4), at any time in its first half; if it can no longer happen then, nothing does.
        if (WatchRules.Settings(w).Enabled && SleepRules.Settings(w).Enabled && BirthRoll.Unit(w.Seed, (int)w.Day, 0x5_1EE_0010UL) < chosen.NightChance)
        {
            w.NightEvent = chosen.Id;
            w.NightEventAt = 0.92 + 0.07 * BirthRoll.Unit(w.Seed, (int)w.Day, 0x5_1EE_0011UL);
            return;
        }
        Trigger(c, chosen, rng);
    }

    /// <summary>It is seen or heard before it comes (Д5).</summary>
    private static void Foretell(GameWorld w, EventDef e)
    {
        var place = LairOf(w, e) is { } lair ? LurkerRules.FindLair(w, lair) : null;
        w.Omen = new Omen(e.Id, w.Day + e.Omen!.Days, place);
        w.LastThreatDay = w.Day;
        w.Log("omen_" + e.Id, e.Omen.Message, place is { } at ? new EventPlace(at) : null, bad: true, major: true);
    }

    private static LairDef? LairOf(GameWorld w, EventDef e) => e.Enemy is { } enemy ? w.Defs.Enemy(enemy).Lair : null;

    /// <summary>Whether the event's conditions hold today (cooldown included).</summary>
    public static bool CanHappen(GameWorld w, EventDef e)
    {
        if (w.Day < e.MinDay || w.SettlerCount < e.MinPopulation) return false;
        if (w.EventLastDay.TryGetValue(e.Id, out var last) && w.Day - last < e.CooldownDays) return false;
        if (e.Seasons.Count > 0 && !e.Seasons.Contains(w.Season.Id)) return false;
        if (e.Weather.Count > 0 && !e.Weather.Contains(w.Weather.Id)) return false;
        if (w.Omen is { } omen && omen.Event == e.Id || LairOf(w, e) is { } lair && (w.Raids.Any(r => r.Enemy == e.Enemy) || LurkerRules.FindLair(w, lair) is null)) return false;
        return e.Kind switch
        {
            ThreatKind.Risen => RisenRules.Possible(w) && RisenRules.Walking(w) is null && w.Bodies.Any(b => b.Bearer is null && RisenRules.MayRise(w, b)),
            // With the brotherhood fallen there is nobody left to come.
            ThreatKind.Raid => !(e.Brigands && w.Diplomacy.Fallen.Any(f => DiplomacyRules.Def(w, f).Brigands)) && !(e.Brigands && w.Diplomacy.Factions.FirstOrDefault(f => DiplomacyRules.Def(w, f).Brigands) is { } gang && !DealRules.Prowls(w, gang)) && w.Buildings.Any() && w.EdgeEntry(Heart(w)) is not null,
            ThreatKind.Disease => w.Settlers.Any(s => s.Disease is null),
            ThreatKind.Fire => FireTargets(w).Any(),
            ThreatKind.Hail => GrowingFields(w).Any(),
            ThreatKind.Migrants => !QuarantineRules.IsClosed(w) && FreeBeds(w) > 0 && w.EdgeEntry(Heart(w)) is not null && FoodOutlookRules.AllowsNewcomers(w, e.Count),
            _ => false,
        };
    }

    /// <summary>Makes the event happen now. Returns false if nothing could be done.</summary>
    internal static bool Trigger(SimContext c, EventDef e, DeterministicRng rng, bool quiet = false, Vec2? place = null)
    {
        var w = c.World;
        var text = e.Message;
        EventPlace? where = null;
        var done = e.Kind switch
        {
            ThreatKind.Raid => SpawnRaid(c, e, quiet, place, out where),
            ThreatKind.Disease => Infect(c, e, rng),
            ThreatKind.Fire => Lightning(c, rng, out where),
            ThreatKind.Hail => Hail(w, e),
            ThreatKind.Migrants => Migrants(c, e),
            ThreatKind.Risen => Raise(c, e),
            _ => false,
        };
        if (!done) return false;
        w.EventLastDay[e.Id] = w.Day;
        w.LastThreatDay = w.Day;
        // What nobody has noticed yet is told when somebody does (WatchSystem).
        if (e.Kind == ThreatKind.Risen || where is { Raid: { } came } && w.Raids.Any(r => r.Id == came && r.Unseen) || where is { Building: { } lit } && w.GetState(lit) is { FireUnseen: true }) return true;
        if (where?.Building is { } struck && w.GetBuilding(struck) is { } b) text += $" ({w.Defs.Building(b.DefId).Name})";
        w.Log(e.Id, text, where, bad: e.Kind != ThreatKind.Migrants);
        c.Events.Publish(new ThreatStarted(e.Id, e.Message));
        return true;
    }

    private static Vec2 Heart(GameWorld w) => w.SettlementHeart();

    private static IEnumerable<World.BuildingState> GrowingFields(GameWorld w) =>
        w.Buildings.Select(b => w.GetState(b.Id)!).Where(s => s.Field is { Stage: FieldStage.Growing });

    private static IEnumerable<Buildings.Building> FireTargets(GameWorld w) =>
        w.Buildings.Where(b => w.Defs.Building(b.DefId) is { Flammable: true, Walkable: false, Wall: false } && !w.GetState(b.Id)!.Burning);

    private static int FreeBeds(GameWorld w) =>
        w.Buildings.Where(b => w.IsComplete(b.Id)).Sum(b => Math.Max(0, w.BedsOf(b.Id) - w.GetState(b.Id)!.Residents.Count));

    /// <summary>The one longest unburied gets up: now, or tonight if it is day.</summary>
    private static bool Raise(SimContext c, EventDef e)
    {
        var w = c.World;
        if (!CanHappen(w, e)) return false;
        if (!w.Night)
        {
            (w.NightEvent, w.NightEventAt) = (e.Id, 0.93);
            return true;
        }
        RisenRules.Rise(w, c.Events, w.Bodies.Where(b => b.Bearer is null && RisenRules.MayRise(w, b)).OrderBy(b => b.DiedAt).ThenBy(b => b.Id.Value).First(), c.Tick * c.Dt);
        return true;
    }

    private static bool SpawnRaid(SimContext c, EventDef e, bool quiet, Vec2? foretold, out EventPlace? place)
    {
        var w = c.World;
        place = null;
        if (LairOf(w, e) is { } lair)
        {
            if ((foretold is { } at && w.EnemyNav.IsGround(at) ? at : LurkerRules.FindLair(w, lair)) is not { } den) return false;
            var lurks = w.StartRaid(e.Id, e.Enemy!, den, 1, c.Tick * c.Dt);
            lurks.Unseen = true; // till somebody comes near, by day too
            if (w.GetEnemy(lurks.Members[0]) is { } one) one.Position = one.PreviousPosition = den;
            place = new EventPlace(den, Raid: lurks.Id);
            c.Events.Publish(new EnemySpawned(w.GetEnemy(lurks.Members[0])!));
            c.Events.Publish(new RaidArrived(lurks.Id, e.Id, e.Enemy!, 1));
            return true;
        }
        if (w.EdgeEntry(Heart(w)) is not { } entry) return false;
        var count = e.Count + (e.CountPerSettlers > 0 ? w.SettlerCount / e.CountPerSettlers : 0);
        count = Math.Max(1, (int)Math.Round(count * w.Difficulty.RaidSize, MidpointRounding.AwayFromZero));
        var from = quiet && w.Night ? WatchRules.OutOfTheDark(w, entry, WatchRules.Settings(w).From) : entry;
        var kinds = Enumerable.Repeat(e.Enemy!, count).ToList();
        if (e.Along is { } other && count >= e.AlongFrom) kinds[^1] = other;
        var raid = w.StartRaid(e.Id, e.Enemy!, from, kinds, c.Tick * c.Dt, e.Brigands ? w.Diplomacy.Factions.FirstOrDefault(f => DiplomacyRules.Def(w, f).Brigands)?.Id : null, quiet);
        raid.Exit = entry;
        place = new EventPlace(entry, Raid: raid.Id);
        foreach (var id in raid.Members) c.Events.Publish(new EnemySpawned(w.GetEnemy(id)!));
        c.Events.Publish(new RaidArrived(raid.Id, e.Id, e.Enemy!, count));
        return true;
    }

    private static bool Infect(SimContext c, EventDef e, DeterministicRng rng)
    {
        var w = c.World;
        var disease = w.Defs.Disease(e.Disease!);
        var healthy = w.Settlers.Where(s => SicknessRules.MayCatch(w, s, disease.Id)).ToList();
        var infected = 0;
        while (infected < e.Count && healthy.Count > 0)
        {
            var s = healthy[rng.NextInt(0, healthy.Count)];
            healthy.Remove(s);
            c.Events.Publish(SicknessRules.FallSick(w, s, disease, SicknessCause.Sent));
            infected++;
        }
        return infected > 0;
    }

    private static bool Lightning(SimContext c, DeterministicRng rng, out EventPlace? place)
    {
        var w = c.World;
        place = null;
        var targets = FireTargets(w).ToList();
        if (targets.Count == 0) return false;
        var b = targets[rng.NextInt(0, targets.Count)];
        if (!w.Ignite(b.Id)) return false;
        place = new EventPlace(b.Position, b.Id);
        c.Events.Publish(new LightningStruck(b.Id));
        if (w.GetState(b.Id) is not { FireUnseen: true }) c.Events.Publish(new FireStarted(b.Id));
        return true;
    }

    private static bool Hail(GameWorld w, EventDef e)
    {
        var hit = false;
        foreach (var state in GrowingFields(w).ToList())
        {
            state.Field!.Health = Math.Max(0, state.Field.Health - e.Amount);
            hit = true;
        }
        return hit;
    }

    private static bool Migrants(SimContext c, EventDef e)
    {
        var w = c.World;
        if (QuarantineRules.IsClosed(w) || FreeBeds(w) <= 0 || w.EdgeEntry(Heart(w)) is not { } entry) return false;
        // Often a couple with children, sometimes people who only share the road.
        var rng = new DeterministicRng(w.Seed ^ (0xA0761D6478BD642FUL * (ulong)(w.Day + 1)) ^ 0x3A1UL);
        var family = e.Count > 1 && FamilyRules.Settings(w).Enabled && rng.NextDouble() < w.Defs.NeedSettings.Immigration.FamilyChance;
        List<Settler> come = family ? NewcomerRules.AddFamily(w, entry, e.Count, rng) : [.. Enumerable.Range(0, e.Count).Select(_ => w.AddSettler(DiplomacyRules.MigrantRace(w), entry))];
        foreach (var s in come)
        {
            c.Events.Publish(new SettlerSpawned(s));
            c.Events.Publish(new SettlerArrived(s));
            if (SicknessRules.MaybeBrings(w, s) is { } sick) c.Events.Publish(sick);
        }
        if (family) c.Events.Publish(new FamilyArrived([.. come.Select(s => s.Id)]));
        w.Stats.Arrived(e.Count);
        return true;
    }
}
