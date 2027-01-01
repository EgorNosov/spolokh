using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Law;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Order in the community (stage С8): remembers hunger, sends the desperate out by night, sees who notices them, and tells of it in the morning.</summary>
public sealed class LawSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (LawRules.Settings(w).FromDay <= 0) return;
        var law = w.Law;
        Hunger(w, c.Dt * Interval / w.Defs.Calendar.SecondsPerDay);
        if (law.Thief is { } id)
        {
            if (w.GetSettler(new SettlerId(id)) is { } thief) Watch(c, thief);
            else LawRules.GiveUp(w);
        }
        if (w.Night)
        {
            // Once, after midnight.
            law.Dawned = false;
            if (law.Tempted || w.DayPosition(c.Tick * c.Dt) >= 0.5) return;
            law.Tempted = true;
            if (law.Thief is null) Tempt(w);
        }
        else if (!law.Dawned && law.Thief is null)
        {
            (law.Dawned, law.Tempted) = (true, false);
            Morning(w);
        }
    }

    private static void Hunger(GameWorld w, double days)
    {
        var food = w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed);
        foreach (var s in w.Settlers)
        {
            var want = LawRules.WantOf(w, s) + (s.Needs[food] <= 0 ? days : -days * LawRules.Settings(w).WantEases);
            if (want > 0) w.Law.Want[s.Id.Value] = want;
            else w.Law.Want.Remove(s.Id.Value);
        }
        foreach (var gone in w.Law.Want.Keys.Where(x => w.GetSettler(new SettlerId(x)) is null).ToList()) w.Law.Want.Remove(gone);
        foreach (var gone in w.Law.Hoards.Keys.Where(x => w.GetBuilding(new BuildingId(x)) is null).ToList()) w.Law.Hoards.Remove(gone);
    }

    private static void Tempt(GameWorld w)
    {
        var rules = LawRules.Settings(w).Theft;
        if (LawRules.Desperate(w) is not [var s, ..]) return;
        var chance = Math.Min(rules.MostChance, rules.Chance * LawRules.Drive(w, s) / rules.Want);
        if (BirthRoll.Unit(w.Seed, s.Id.Value, 0x1A_0001UL + (ulong)w.Day * 0x9E37UL) < chance) (w.Law.Thief, w.Law.Begun) = (s.Id.Value, false);
    }

    /// <summary>Whoever is about sees the thief with the load; the watch stops them, a neighbour remembers, a dog wakes somebody.</summary>
    private static void Watch(SimContext c, Settler thief)
    {
        var w = c.World;
        if (LawRules.Open(w) is not { Witness: null } theft || !thief.HasCargo) return;
        Settler? by = null;
        foreach (var o in w.Settlers)
        {
            if (o.Id == thief.Id || o.Home == thief.Home || o.Embassy is not null) continue;
            var sight = WatchRules.Sight(w, o);
            if (sight <= WatchRules.Settings(w).Asleep || o.Position.DistanceTo(thief.Position) > w.InSight(sight)) continue;
            by = o;
            if (Guards(w, o)) break;
        }
        if (by is null && Barks(c, thief))
            by = w.Settlers.Where(o => o.Home != thief.Home && !o.Nursed && !FamilyRules.IsChild(w, o) && o.Embassy is null && o.Position.DistanceTo(thief.Position) <= LawRules.Settings(w).Theft.BarkWakes)
                .OrderBy(o => o.Position.DistanceTo(thief.Position)).ThenBy(o => o.Id.Value).FirstOrDefault();
        if (by is null) return;
        (theft.Witness, theft.WitnessName) = (by.Id.Value, ClanRules.KnownAs(w, by));
        if (!Guards(w, by)) return;
        LawRules.GiveUp(w);
        w.AbortPlan(thief); // the food goes back to the stores
    }

    private static bool Guards(GameWorld w, Settler s) => WatchRules.IsOnWatch(w, s) || s.Soldier is { OnDuty: true, Resting: false };

    private static bool Barks(SimContext c, Settler thief)
    {
        var w = c.World;
        if (YardRules.Guard(w, thief.Position, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay) is { } dog && dog.Pen != thief.Home)
        {
            c.Events.Publish(new Livestock.DogBarked(dog.Id, dog.Position));
            return true;
        }
        if (WorgRules.Guard(w, thief.Position) is not { } wolf) return false;
        c.Events.Publish(new Worgs.WorgHeard(wolf.Id, wolf.Position, true));
        return true;
    }

    private static void Morning(GameWorld w)
    {
        var known = w.Law.Cases.Where(x => x.Told).ToList();
        foreach (var x in w.Law.Cases.Where(x => !x.Told))
        {
            x.Told = true;
            var what = $"{w.Defs.Resource(x.Resource).Name} {x.Amount}";
            var place = new EventPlace(w.GetBuilding(new BuildingId(x.House))?.Position ?? w.SettlementHeart());
            if (x.Witness is null) w.Log(LogEntry.FoodTheft, $"Уночі зі складу зникла їжа: {what}. Ніхто нічого не бачив.", bad: true);
            else if (x.Stopped) w.Log(LogEntry.FoodTheft, $"Нічний злодій не доніс краденого: {x.ThiefName}. Їжу повернули: {what}. Свідок: {x.WitnessName}.", place, bad: true);
            else w.Log(LogEntry.FoodTheft, $"Уночі зі складу винесли їжу: {what}. Злодія впізнали: {x.ThiefName}. Свідок: {x.WitnessName}.", place, bad: true);
        }
        var rules = LawRules.Settings(w).Theft;
        if (LawRules.FoodDays(w) >= rules.ScarceDays) return;
        // It is seen that somebody eats while the others go hungry.
        foreach (var x in known)
        {
            var house = new BuildingId(x.House);
            if (x is not { Witness: null, Hidden: true } || LawRules.HoardIn(w, house).Count == 0 || w.GetBuilding(house) is not { } at) continue;
            if (BirthRoll.Unit(w.Seed, x.Id, 0x1A_0002UL + (ulong)w.Day * 0x9E37UL) >= rules.Noticed) continue;
            var by = w.Settlers.Where(o => o.Home is { } home && home != house && !FamilyRules.IsChild(w, o) && w.GetBuilding(home) is { } b && b.Position.DistanceTo(at.Position) <= rules.Neighbours)
                .OrderBy(o => w.GetBuilding(o.Home!.Value)!.Position.DistanceTo(at.Position)).ThenBy(o => o.Id.Value).FirstOrDefault();
            if (by is null) continue;
            (x.Witness, x.WitnessName) = (by.Id.Value, ClanRules.KnownAs(w, by));
            w.Log(LogEntry.FoodTheft, $"Сусіди помітили, що в одній хаті їдять, коли в інших порожньо. Їжу зі складу взяв злодій: {x.ThiefName}. Свідок: {x.WitnessName}.", new EventPlace(at.Position, at.Id), bad: true);
        }
    }
}
