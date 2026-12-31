using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Enemies who yield (stage С7, К3): they lay down arms, wait to be led to a stockade, eat, heal or starve there, may break out by night, ask to stay,
/// and go home when let go. Leading and feeding them is work of the settlers (<see cref="SettlerSystem"/>). Stolen cattle bought or won back is driven home here as well.
/// </summary>
public sealed class CaptiveSystem : ISimulationSystem
{
    private const double Behind = 1.3;

    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        if (w.Diplomacy.CattleHome.Count > 0) Cattle(c, now);
        if (w.EnemyCount > 0)
            foreach (var e in w.Enemies.Where(e => e.Leaving).ToList())
                if (CaptiveRules.Yields(w, e)) Yield(c, e, now);
        for (var i = 0; i < w.Captives.Count; i++)
        {
            var x = w.Captives[i];
            x.PreviousPosition = x.Position;
            if (!Live(c, x, now)) continue;
            w.Captives.RemoveAt(i--);
        }
    }

    private static void Yield(SimContext c, Enemy e, double now)
    {
        var w = c.World;
        var raid = w.Raids.First(r => r.Id == e.Raid);
        var most = w.EnemyMaxHp(e);
        if (!w.RemoveEnemy(e.Id)) return;
        raid.Captured++;
        if (e.LootResource is { } res && e.LootAmount > 0) w.AddToStorages(res, e.LootAmount, e.Position);
        if (raid.Faction is { } id && w.Diplomacy.Get(id) is { } faction) faction.Strength = Math.Max(0, faction.Strength - w.Defs.Diplomacy.StrengthPerKill * TroopRules.Worth(w, e.DefId));
        var chief = MoraleRules.IsChief(raid, e);
        GearRules.DropOf(w, e, chief, now);
        CaptiveRules.TakeBanner(w, c.Events, raid, e);
        var def = w.Defs.Enemy(e.DefId);
        var race = (raid.Faction is { } home ? PartyRules.RaceOf(w, home) : null) ?? w.Defs.Races[0];
        var captive = new Captive
        {
            Id = e.Id, Kind = e.DefId, Race = race.Id, Sex = Sex.Male, Faction = raid.Faction, Chief = chief, Name = w.FreeName(race.NamesOf(Sex.Male), e.Id),
            Position = e.Position, PreviousPosition = e.Position, Since = now, Health = Math.Clamp(e.Hp / most, 0.05, 1), Food = 0.7, Exit = raid.Exit,
        };
        w.Captives.Add(captive);
        c.Events.Publish(new EnemyRemoved(e.Id));
        c.Events.Publish(new EnemyYielded(captive.Id));
    }

    /// <summary>One tick of a captive's life; true = it is gone.</summary>
    private static bool Live(SimContext c, Captive x, double now)
    {
        var w = c.World;
        var rules = CaptiveRules.Settings(w);
        switch (x.State)
        {
            case CaptiveState.Yielded:
                if (x.Taker is null && !CaptiveRules.IsOver(w, x.Position)) x.Since = now; // nobody can come for him yet
                if (x.Taker is not null || now - x.Since <= rules.WaitDays) return false;
                CaptiveRules.Go(w, x, CaptiveState.Leaving);
                c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Untaken));
                return false;
            case CaptiveState.Led:
                x.Since = now; // should he be left standing, he waits anew
                if (x.Taker is not { } by || w.GetSettler(new Population.SettlerId(by)) is not { } leader) { (x.State, x.Taker, x.Prison) = (CaptiveState.Yielded, null, null); return false; }
                var way = leader.Position - x.Position;
                if (way.Length > Behind) x.Position += way * Math.Min(1 - Behind / way.Length, 2 * w.Defs.Population.WalkSpeed * c.Dt / way.Length);
                return false;
            case CaptiveState.Held:
                return Sit(c, x, rules, now);
            default:
                return Walk(c, x, rules, now);
        }
    }

    private static bool Sit(SimContext c, Captive x, CaptiveSettings rules, double now)
    {
        var w = c.World;
        if (x.Prison is not { } prison || !w.IsComplete(prison)) { BreakOut(c, x); return false; } // the walls are down
        x.Position = CaptiveRules.Place(w, x);
        var days = c.Dt / w.Defs.Calendar.SecondsPerDay;
        var food = w.Defs.NeedSettings.FoodNeed;
        x.Food = Math.Max(0, x.Food - w.Defs.NeedPerDay(food) * w.RaceNeedFactor(x.Race, food) * days);
        if (x.Food <= 0) (x.Health, x.Starved) = (x.Health - rules.StarvePerDay * days, true);
        else if (x.Food > rules.Hungry) x.Health = Math.Min(1, x.Health + rules.HealPerDay * days);
        if (x.Health <= 0)
        {
            CaptiveRules.Told(w, x, DeedKind.CaptiveStarved, TaleKind.CaptiveStarved, rules.Starved);
            c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Starved));
            return true;
        }
        if (CaptiveRules.IsAtWork(w, x))
        {
            x.Stone += rules.LabourPerDay * days;
            if (x.Stone >= 1 && w.AddToStorages(rules.LabourResource, 1, x.Position) == 0) { x.Stone -= 1; w.Stats.Produced(rules.LabourResource, 1); }
            x.Stone = Math.Min(1, x.Stone);
        }
        if (x.AnswerDay is { } day && w.Day >= day && Answer(c, x)) return false;
        if (!x.Asks && !x.Chief && !x.Laboured && !x.Starved && x.AnswerDay is null && now - x.HeldSince >= rules.AsksAfterDays && x.Health > 0.5 && CaptiveRules.Roll(w, x.Id, 0xA5C5) < rules.Asks)
        {
            x.Asks = true;
            c.Events.Publish(new CaptiveAsksToStay(x.Id));
        }
        // Once a night, after midnight, each at his own time. Who asks to stay does not run.
        if (!w.Night || x.Night == w.Day || x.Asks || x.Health < rules.Hurt / 2 || w.DayPosition(c.Tick * c.Dt) is var hour && (hour > 0.5 || hour < 0.12 * CaptiveRules.Roll(w, x.Id, 0x40)))
            return false;
        x.Night = w.Day;
        if (CaptiveRules.Roll(w, x.Id, 0xE5CA + (ulong)w.Day) < CaptiveRules.EscapeChance(w, x)) BreakOut(c, x);
        return false;
    }

    private static void BreakOut(SimContext c, Captive x)
    {
        var w = c.World;
        if (x.Prison is { } prison && w.AccessPoint(prison) is { } door) x.Position = x.PreviousPosition = door;
        CaptiveRules.Go(w, x, CaptiveState.Fleeing);
        c.Events.Publish(new CaptiveBrokeOut(x.Id, x.Name, x.Position));
    }

    /// <summary>The messenger is back: coins and he goes, or his people will not or cannot pay.</summary>
    private static bool Answer(SimContext c, Captive x)
    {
        var w = c.World;
        x.AnswerDay = null;
        var price = CaptiveRules.Ransom(w, x);
        if (CaptiveRules.Of(w, x) is not { } f || f.Wealth < price)
        {
            x.Refused = true;
            w.Log(LogEntry.Diplomacy, $"Викупу не буде: {x.Name}. {(x.Faction is { } id && w.Diplomacy.Get(id) is not null ? DiplomacyRules.Name(w, id) + " не має стільки монет." : "Платити вже нікому.")}", bad: true);
            return false;
        }
        f.Wealth -= price;
        var coins = w.Defs.Trade.Currency;
        if (w.AddToStorages(coins, price, w.Map.StartPosition) is > 0 and var lost) w.LogLost(coins, lost, w.Map.StartPosition);
        w.Stats.Produced(coins, price);
        CaptiveRules.Release(w, x);
        c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Ransomed));
        return true;
    }

    /// <summary>Walks to the end of the road. A runaway is caught by a soldier beside his way.</summary>
    private static bool Walk(SimContext c, Captive x, CaptiveSettings rules, double now)
    {
        var w = c.World;
        var flees = x.State == CaptiveState.Fleeing;
        if (flees && w.Settlers.Any(s => s is { Soldier: { Broken: false, GarrisonedIn: null, Resting: false }, Health: > 0 } && !SleepRules.IsAsleep(s) && s.Position.DistanceTo(x.Position) <= rules.Catch))
        {
            (x.State, x.Since, x.Path) = (CaptiveState.Yielded, now, null);
            c.Events.Publish(new CaptiveCaught(x.Id, x.Name, x.Position));
            return false;
        }
        x.Path ??= Pathfinder.FindPath(w.Nav, x.Position, x.Exit);
        if (x.Path is not null) // no way: slips away through the bushes
        {
            if (x.PathIndex < x.Path.Count && !w.Nav.IsWalkable(x.Path[x.PathIndex])) { (x.Path, x.PathIndex) = (null, 0); return false; }
            var budget = w.Defs.Population.WalkSpeed * w.Defs.Race(x.Race).SpeedMultiplier * w.WalkSpeedFactor * (flees ? rules.RunSpeed : 1) * c.Dt;
            (x.Position, x.PathIndex) = Walker.Walk(w.Nav, x.Position, x.Path, x.PathIndex, budget);
            if (x.PathIndex < x.Path.Count) return false;
        }
        // Back among his own he takes up arms again.
        if (CaptiveRules.Of(w, x) is { } f) f.Strength += w.Defs.Diplomacy.StrengthPerKill * TroopRules.Worth(w, x.Kind);
        if (flees) c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Escaped));
        return true;
    }

    /// <summary>Stolen cattle comes back by the road of those who had it.</summary>
    private static void Cattle(SimContext c, double now)
    {
        var w = c.World;
        foreach (var back in w.Diplomacy.CattleHome.Where(b => now >= b.Day).ToList())
        {
            w.Diplomacy.CattleHome.Remove(back);
            var (def, at) = (w.Defs.Animal(back.Kind), w.Diplomacy.Find(back.Faction)?.Home ?? w.Map.StartPosition);
            for (var i = 0; i < back.Heads; i++)
            {
                var a = LivestockSystem.Create(w, def, Sex.Female, now - 1.5 * w.Defs.Calendar.DaysPerYear, at);
                (a.Pen, a.StraysSince) = (HerdRules.PlaceFor(w, def, at), now);
                w.Livestock.Animals[a.Id] = a;
            }
            w.Log(LogEntry.Diplomacy, $"Крадену худобу повернуто: {def.Name.ToLowerInvariant()} ×{back.Heads}.", new EventPlace(at), major: true);
        }
    }
}
