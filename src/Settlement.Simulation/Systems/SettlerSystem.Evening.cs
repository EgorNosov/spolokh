using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>After work (realism stage С4): supper at home, the tavern, a bonfire, tales for the children.</summary>
public sealed partial class SettlerSystem
{
    private static bool PlanEvening(SimContext c, Settler s)
    {
        var w = c.World;
        if (!EveningRules.IsEvening(w, s, c.Tick * c.Dt) || ReapsLate(w, s)) return false;
        if (FamilyRules.IsChild(w, s)) return PlanWash(c, s) || PlanListening(w, s) || PlanSupper(w, s); // a tale first: supper can wait
        if (PlanYardChores(c, s) || PlanTelling(c, s)) return true;
        // After the toloka they all sit together, whoever has had fun enough too.
        if (TolokaRules.IsToday(w) && EveningRules.GoesOut(s) && PlanBonfire(c, s)) return true;
        if (PlanWash(c, s)) return true;
        if (EveningRules.GoesOut(s) && s.Needs[w.Defs.NeedIndex(w.Defs.Population.Childhood.PlayNeed)] < EveningRules.Settings(w).OutBelow)
        {
            var fireFirst = EveningRules.IsFireDay(w);
            if (fireFirst && PlanBonfire(c, s) || PlanTavern(c, s) || !fireFirst && PlanBonfire(c, s)) return true;
        }
        return PlanSupper(w, s) || EveningRules.GoesOut(s) && PlanBonfire(c, s);
    }

    /// <summary>On the way to work with empty hands when the evening comes: what is not begun waits for the morning.</summary>
    private static bool TurnsBack(SimContext c, Settler s) =>
        s is { HasCargo: false, CurrentStep: { Kind: StepKind.MoveTo, Activity: SettlerActivity.GoingToWork } } && s.Plan.All(p => p.Kind != StepKind.Reap)
        && EveningRules.IsEvening(c.World, s, c.Tick * c.Dt) && !ReapsLate(c.World, s) && !CourtRules.WorksOff(c.World, s);

    /// <summary>Nobody goes home from a ripe field, nor a healer from the sick.</summary>
    private static bool ReapsLate(GameWorld w, Settler s)
    {
        if (s.Workplace is not { } at || !w.IsComplete(at) || w.GetBuilding(at) is not { } work || w.Defs.Building(work.DefId) is not { } def) return false;
        if (def.Healing is not null) return w.Settlers.Any(o => o.Id != s.Id && WoundRules.NeedsHealer(o));
        return def.Farming is { } farming && w.Buildings.Any(b => w.GetState(b.Id)?.Field is { Stage: FieldStage.Ripe, Claimed: false } && b.Position.DistanceTo(work.Position) <= farming.Radius);
    }

    private static TaskStep Sit(GameWorld w, SettlerActivity activity, BuildingId? at, Vec2 point, int with = 0) =>
        new(StepKind.SpendEvening) { Building = at, Point = point, Amount = with, Duration = EveningRules.Settings(w).Look, Activity = activity };

    /// <summary>Home, with a meal from the stores for whoever is hungry enough not to waste it.</summary>
    private static bool PlanSupper(GameWorld w, Settler s)
    {
        if (s.Home is not { } home || !w.IsComplete(home) || ReachableAccess(w, s, home) is not { } door) return false;
        var need = w.Defs.Needs[w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed)];
        if (!PlanMealAtHome(w, s, need, door) && s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.GoingHome));
        s.Plan.Add(Sit(w, SettlerActivity.HavingSupper, home, door));
        return true;
    }

    private static bool PlanMealAtHome(GameWorld w, Settler s, NeedDef need, Vec2 door)
    {
        if (LawRules.LeavesToThePoor(w, s)) return false;
        var missing = 1 - s.Needs[w.Defs.NeedIndex(need.Id)];
        var reach = EveningRules.Settings(w).Reach;
        foreach (var (b, storage) in w.StoragesByDistance(s.Position))
        {
            if (ReachableAccess(w, s, b.Id) is not { } access || access.DistanceTo(s.Position) > reach || access.DistanceTo(door) > reach) continue;
            var dish = w.Defs.Resources.Where(r => r.Needs.TryGetValue(need.Id, out var v) && v <= missing && storage.Available(r.Id) > 0 && !WorgRules.IsKept(w, r.Id, starving: false))
                .OrderByDescending(r => SpoilRules.Haste(w, r.Id)).ThenByDescending(r => r.Needs[need.Id]).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
            if (dish is null) continue;
            storage.ReserveOut(dish.Id, 1);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = dish.Id, Amount = 1 });
            s.Plan.Add(Move(access, SettlerActivity.GettingSupplies));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = b.Id, Resource = dish.Id, Amount = 1, Activity = SettlerActivity.GettingSupplies });
            s.Plan.Add(Move(door, SettlerActivity.GoingHome));
            s.Plan.Add(new TaskStep(StepKind.UseCargo) { Building = s.Home, Need = need.Id, Value = dish.Needs[need.Id], Duration = w.Defs.Population.ConsumeTime, Activity = SettlerActivity.HavingSupper });
            return true;
        }
        return false;
    }

    private static bool PlanTavern(SimContext c, Settler s)
    {
        var w = c.World;
        var reach = EveningRules.Reach(w, s, c.Tick * c.Dt);
        var rules = EveningRules.Settings(w);
        var need = w.Defs.Population.Childhood.PlayNeed;
        foreach (var b in w.Buildings.Where(b => w.Defs.Building(b.DefId).Services.ContainsKey(need) && w.IsComplete(b.Id)).OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
        {
            if (ReachableAccess(w, s, b.Id) is not { } door || door.DistanceTo(s.Position) > reach) continue;
            if (w.Settlers.Count(o => o.Id != s.Id && o.Plan.Skip(o.StepIndex).Any(p => p.Activity == SettlerActivity.AtTheTavern && p.Building == b.Id)) >= rules.TavernSeats) continue;
            s.Plan.Add(Move(door, SettlerActivity.GoingOut));
            s.Plan.Add(Sit(w, SettlerActivity.AtTheTavern, b.Id, door));
            return true;
        }
        return false;
    }

    /// <summary>To the bonfire; the first to go brings the wood from the stores.</summary>
    private static bool PlanBonfire(SimContext c, Settler s, SettlerActivity activity = SettlerActivity.ByTheFire)
    {
        var w = c.World;
        var rules = EveningRules.Settings(w);
        var kindled = EveningRules.IsKindled(w);
        if (!kindled && !EveningRules.MayBurn(w)) return false;
        if ((w.EveningFire?.Place ?? EveningRules.FirePlace(w)) is not { } place || place.DistanceTo(s.Position) > EveningRules.Reach(w, s, c.Tick * c.Dt) || w.Nav.RegionOf(place) != w.Nav.RegionOf(s.Position)) return false;
        var seat = EveningRules.SeatBy(w, place, s);
        if (!kindled)
        {
            // Alone by a fire is no company: somebody else must be free to come.
            if (w.Settlers.Count(o => o.Id != s.Id && !FamilyRules.IsChild(w, o) && EveningRules.GoesOut(o) && o.Position.DistanceTo(place) <= EveningRules.Far(w)) < rules.FireCompany - 1) return false;
            if (w.StoragesByDistance(s.Position).Select(x => (x.Building, x.Storage, Access: ReachableAccess(w, s, x.Building.Id)))
                    .FirstOrDefault(x => x.Access is not null && x.Storage.Available(rules.Fuel) >= rules.FireWood) is not { Access: { } access } store
                || access.DistanceTo(s.Position) + access.DistanceTo(place) > EveningRules.Reach(w, s, c.Tick * c.Dt)) return false;
            store.Storage.ReserveOut(rules.Fuel, rules.FireWood);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Building.Id, Resource = rules.Fuel, Amount = rules.FireWood });
            s.Plan.Add(Move(access, SettlerActivity.GettingSupplies));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Building.Id, Resource = rules.Fuel, Amount = rules.FireWood, Activity = SettlerActivity.GettingSupplies });
            s.Plan.Add(Move(seat, SettlerActivity.GoingOut));
            s.Plan.Add(new TaskStep(StepKind.Kindle) { Point = place, Duration = w.Defs.Population.ConsumeTime, Activity = SettlerActivity.Kindling });
            var seconds = c.Tick * c.Dt;
            w.EveningFire = new EveningFire(place, seconds / w.Defs.Calendar.SecondsPerDay + SleepRules.Hours(w, seconds).Bed + SleepRules.Settings(w).Spread - w.DayPosition(seconds), false);
        }
        else s.Plan.Add(Move(seat, SettlerActivity.GoingOut));
        if (activity != SettlerActivity.AtCourt) s.Plan.Add(Sit(w, activity, null, place)); // at a court everybody has a place of their own
        return true;
    }

    private static bool ExecuteKindle(SimContext c, Settler s, TaskStep step)
    {
        if (!s.HasCargo || c.World.EveningFire is not { } fire) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        c.World.Stats.Consumed(s.CargoResource!, s.CargoAmount);
        DropCargo(s, s.CargoAmount);
        c.World.EveningFire = fire with { Lit = true };
        return Advance(s);
    }

    /// <summary>An old one gathers the children of the neighbourhood: by the bonfire if there is or can be one, else at its own hearth.</summary>
    private static bool PlanTelling(SimContext c, Settler s)
    {
        var w = c.World;
        if (!AgeRules.IsOld(w, s) || !EveningRules.GoesOut(s) || EveningRules.Settings(w).TaleReach <= 0) return false;
        if ((EveningRules.IsKindled(w) || EveningRules.MayBurn(w)) && (w.EveningFire?.Place ?? EveningRules.FirePlace(w)) is { } fire && w.Settlers.Any(o => EveningRules.Listens(w, o, fire)) && PlanBonfire(c, s, SettlerActivity.TellingTales)) return true;
        if (s.Home is not { } home || !w.IsComplete(home) || ReachableAccess(w, s, home) is not { } door || !w.Settlers.Any(o => EveningRules.Listens(w, o, door))) return false;
        if (s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance) s.Plan.Add(Move(door, SettlerActivity.GoingHome));
        s.Plan.Add(Sit(w, SettlerActivity.TellingTales, home, door));
        return true;
    }

    private static bool PlanListening(GameWorld w, Settler s)
    {
        if (EveningRules.TellerFor(w, s) is not { } teller || EveningRules.TaleStep(teller) is not { } tale) return false;
        var at = tale.Building is null ? EveningRules.SeatBy(w, tale.Point, s) : tale.Point;
        if (w.Nav.RegionOf(at) != w.Nav.RegionOf(s.Position)) return false;
        s.Plan.Add(Move(at, SettlerActivity.GoingOut));
        s.Plan.Add(Sit(w, SettlerActivity.ListeningToTales, tale.Building, tale.Point, teller.Id.Value));
        return true;
    }

    /// <summary>Sits on, looking about now and then, until bedtime or until there is something better to do.</summary>
    private static bool ExecuteEvening(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        s.Timer = step.Duration;
        var rules = EveningRules.Settings(w);
        if (step.Building is { } at && !w.IsComplete(at)) return Fail(c, s);
        if (step.Activity == SettlerActivity.ListeningToTales && !w.Settlers.Any(o => o.Id.Value == step.Amount && EveningRules.TaleStep(o) is not null)) return Advance(s);
        if (step.Building is null && !EveningRules.IsKindled(w)) return Advance(s);
        var kind = EveningRules.KindOf(step.Activity);
        if (!EveningRules.HadCompany(w, s) || kind > s.Evening) // of several the best is remembered: a tale over supper
        {
            // Ale is good without company too.
            if (kind == EveningKind.Tavern && step.Building is { } tavern && s.TavernDay != w.Day)
            {
                s.TavernDay = w.Day;
                foreach (var (need, value) in w.Defs.Building(w.GetBuilding(tavern)!.DefId).Services) Satisfy(w, s, need, value);
            }
            if (EveningRules.Company(w, s).Any())
            {
                (s.Evening, s.EveningAt) = (kind, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
                if (rules.Leisure.TryGetValue(EveningRules.Key(kind), out var fun)) Satisfy(w, s, w.Defs.Population.Childhood.PlayNeed, fun);
            }
        }
        // An old one at table or by the fire begins a tale once there is somebody to listen.
        if (step.Activity is SettlerActivity.HavingSupper or SettlerActivity.ByTheFire && AgeRules.IsOld(w, s) && EveningRules.GoesOut(s) && w.Settlers.Any(o => EveningRules.Listens(w, o, step.Point))) return Advance(s);
        // A child at the table runs off once an old neighbour begins a tale.
        if (step.Activity == SettlerActivity.HavingSupper && FamilyRules.IsChild(w, s) && EveningRules.TellerFor(w, s) is not null) return Advance(s);
        return !EveningRules.IsEvening(w, s, c.Tick * c.Dt) || IsParched(w, s) ? Advance(s) : false;
    }
}
