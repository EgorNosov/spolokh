using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The herder's day (stage С5): out with the herd to the best grass, on when it is grazed off.</summary>
public sealed partial class SettlerSystem
{
    private const double HerdLook = 15;

    private static void PlanHerding(SimContext c, Settler s, Building pen, BuildingState state, HerdingDef herding)
    {
        var w = c.World;
        var seconds = c.Tick * c.Dt;
        if (!HerdRules.HerdOf(w, pen.Id).Any())
        {
            if (state.Output is { Total: > 0 } && ReachableAccess(w, s, pen.Id) is { } door && PlanCarryOut(c, s, pen, state, door)) return;
            state.Status = WorkStatus.NoHerd; Wait(c, s, SettlerActivity.Waiting);
            return;
        }
        if (PlanFodder(c, s, pen, state)) { state.Status = WorkStatus.Ok; return; }
        // At home the herd is milked, shorn and thinned out; the others wait with the way out till that is done.
        var atHome = HerdRules.Out(w, pen.Id, seconds) is null;
        var busy = YardIsBusy(w, s, pen.Id);
        if (atHome && !busy && PlanYard(c, s, pen, state)) return;
        // The herd waits for nothing but the bucket: the morning is for grazing. A full load goes to the stores at any time (the herd stays out alone for a while), the rest when there is nothing else to do.
        var minded = state.Workers.Any(id => id != s.Id && w.GetSettler(id)?.CurrentStep is { Kind: StepKind.Herd });
        if (state.Output is { } larder && (minded || !HerdRules.MayGraze(w, seconds) || larder.Contents.Any(kv => larder.Available(kv.Key) >= w.CarryCapacityOf(pen.Id)))
            && ReachableAccess(w, s, pen.Id) is { } yard && PlanCarryOut(c, s, pen, state, yard)) { state.Status = WorkStatus.Ok; return; }
        if (minded || atHome && busy) { state.Status = WorkStatus.Ok; Wait(c, s, SettlerActivity.Waiting); return; }
        var trough = state.Input?.Amount(HayRules.Resource(w)) ?? 0;
        if (HerdThreats.IsDanger(w, pen.Position)) { state.Status = WorkStatus.Ok; Wait(c, s, SettlerActivity.Waiting); return; } // the herd stays in
        if (!HerdRules.MayGraze(w, seconds))
        {
            state.Status = trough == 0 && HayRules.IsFeedingTime(w) ? WorkStatus.NoHay : HerdRules.IsSnowedIn(w) ? WorkStatus.OutOfSeason : WorkStatus.Ok;
            PlanIdle(c, s);
            return;
        }
        var now = HerdRules.Out(w, pen.Id, seconds)?.Place;
        var place = now is { } here && HerdRules.IsWorthStaying(w, here) && w.Nav.RegionOf(here) == w.Nav.RegionOf(s.Position) ? here : HerdRules.BestPasture(w, pen.Position, herding.Radius);
        if (place is not { } to || w.Nav.RegionOf(to) != w.Nav.RegionOf(s.Position) || HerdThreats.IsDanger(w, to))
        {
            state.Status = trough > 0 || w.EnemyCount > 0 ? WorkStatus.Ok : HayRules.IsFeedingTime(w) ? WorkStatus.NoHay : WorkStatus.NoGrass;
            Wait(c, s, SettlerActivity.Waiting);
            return;
        }
        state.Status = WorkStatus.Ok;
        if (to != now)
        {
            // From the pen they go together; from one meadow to the next the herd follows him.
            if (now is null && ReachableAccess(w, s, pen.Id) is { } gate && s.Position.DistanceTo(gate) > pen.Footprint.Width) s.Plan.Add(Move(gate, SettlerActivity.GoingToWork));
        }
        s.Plan.Add(new TaskStep(StepKind.Herd) { Building = pen.Id, Point = to, Duration = HerdLook, Activity = SettlerActivity.Herding });
    }

    /// <summary>
    /// Fills the trough from the nearest hay barn: a day's hay in winter, and whenever the meadows are bare or the herd comes home hungry.
    /// </summary>
    private static bool PlanFodder(SimContext c, Settler s, Building pen, BuildingState state)
    {
        var w = c.World;
        var hay = HayRules.Resource(w);
        if (state.Input is not { } trough || !HayRules.IsFeedingTime(w) && state.Status is not (WorkStatus.NoGrass or WorkStatus.NoHay) && !HayRules.IsHungry(w, pen.Id)) return false;
        var day = Math.Min(trough.Capacity, HayRules.PerDay(w, pen.Id, w.Day));
        var have = trough.Amount(hay) + Incoming(w, pen.Id, hay);
        var amount = Math.Min(w.CarryCapacityOf(pen.Id), trough.FreeSpace);
        if (have >= Math.Min(day, trough.Capacity * 0.6) || amount <= 0 || ReachableAccess(w, s, pen.Id) is not { } gate) return false;
        foreach (var (store, storage) in w.StoragesByDistance(pen.Position))
        {
            amount = Math.Min(amount, storage.Available(hay));
            if (amount <= 0) { amount = Math.Min(w.CarryCapacityOf(pen.Id), trough.FreeSpace); continue; }
            if (ReachableAccess(w, s, store.Id) is not { } door) continue;
            storage.ReserveOut(hay, amount);
            trough.ReserveIn(amount);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Id, Resource = hay, Amount = amount });
            s.Reservations.Add(new Reservation(ReservationKind.StorageIn) { Building = pen.Id, Resource = hay, Amount = amount, Buffer = BufferKind.Input });
            s.Plan.Add(Move(door, SettlerActivity.FetchingInputs));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Id, Resource = hay, Amount = amount, Activity = SettlerActivity.FetchingInputs });
            s.Plan.Add(Move(gate, SettlerActivity.FetchingInputs));
            s.Plan.Add(new TaskStep(StepKind.Store) { Building = pen.Id, Resource = hay, Amount = amount, Buffer = BufferKind.Input, Activity = SettlerActivity.FetchingInputs });
            return true;
        }
        return false;
    }

    // ----- Mowing -----

    private static void PlanMowing(SimContext c, Settler s, Building barn, BuildingState state, HarvestDef harvest)
    {
        if (PlanHay(c, s, barn, harvest) is { } hindrance) { state.Status = hindrance; Wait(c, s, SettlerActivity.Waiting); }
        else state.Status = WorkStatus.Ok;
    }

    /// <summary>Carries in a dry cock or, when there is none, mows; returns what stands in the way, null = there is work.</summary>
    private static WorkStatus? PlanHay(SimContext c, Settler s, Building barn, HarvestDef harvest)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Hay;
        // Nobody loads in the rain, but wet ground hinders only the scythe.
        if (!HayRules.IsRaining(w) && HayRules.Ready(w, barn.Position, harvest.Radius, s.Position) is { } cock)
        {
            var space = w.StoragesFor(harvest.Resource, barn.Position).Select(x => x.Storage.FreeSpace).DefaultIfEmpty(0).Max();
            if (space < cock.Amount) return WorkStatus.StorageFull;
            // Rain has eaten into the cocks: a load is made up of several that lie near each other.
            var most = Math.Min(space, w.CarryCapacityOf(barn.Id));
            var load = new List<HayCock>();
            for (var next = cock; next is not null && (load.Count == 0 || load.Sum(x => x.Amount) + next.Amount <= most);)
            {
                load.Add(next);
                var last = next.Place;
                next = HayRules.Ready(w, barn.Position, harvest.Radius, last, load) is { } near && near.Place.DistanceTo(last) <= rules.GatherNear ? near : null;
            }
            foreach (var x in load)
            {
                var (cx, cy) = w.Map.CellOf(x.Place);
                w.Map.Deposits.Reserve(cx, cy);
                s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = cx, CellY = cy });
                s.Plan.Add(Move(x.Place, SettlerActivity.GoingToWork));
                s.Plan.Add(new TaskStep(StepKind.GatherHay) { Building = barn.Id, CellX = cx, CellY = cy, Resource = harvest.Resource, Amount = x.Id, Duration = rules.GatherTime, Activity = SettlerActivity.GatheringHay });
            }
            return null;
        }
        if (w.IsHarvestBlocked(harvest.Resource)) return WorkStatus.OutOfSeason;
        // What lies drying counts as made.
        var enough = w.AutoLimitOf(barn.Id, harvest.Resource) ?? w.GetState(barn.Id)?.StockLimit;
        if (enough is { } limit && w.StockTotal(harvest.Resource) + HayRules.Drying(w) >= limit) return WorkStatus.Ok;
        if (w.Climate.Wet > rules.MaxWet || HayRules.IsRaining(w)) return WorkStatus.TooWet;
        var swath = Math.Min(harvest.AmountPerTrip, w.CarryCapacityOf(barn.Id));
        if (w.StoragesFor(harvest.Resource, barn.Position).Sum(x => x.Storage.FreeSpace) < HayRules.Drying(w) + swath) return WorkStatus.StorageFull;
        if (HayRules.Meadow(w, barn.Position, s.Position, harvest.Radius, swath) is not { } cell) return WorkStatus.NoGrass;
        w.Map.Deposits.Reserve(cell.X, cell.Y);
        s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = cell.X, CellY = cell.Y });
        s.Plan.Add(Move(w.Map.CellCenter(cell.X, cell.Y), SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.Mow) { Building = barn.Id, CellX = cell.X, CellY = cell.Y, Resource = harvest.Resource, Amount = swath, Duration = harvest.WorkTime, Activity = SettlerActivity.Mowing });
        return null;
    }

    private static bool ExecuteMow(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, step.Building);
        if (s.Timer > 1e-9) return false;
        var at = w.Map.CellCenter(step.CellX, step.CellY);
        var hay = HayRules.Mow(w, HerdRules.SquareAt(w, at), step.Amount);
        Consume(w, s, ReservationKind.Deposit, null, null, x: step.CellX, y: step.CellY);
        if (hay > 0)
        {
            var id = w.Livestock.NextCock++;
            w.Livestock.Cocks[id] = new HayCock(id, HayRules.PlaceFor(w, at), hay);
        }
        return Advance(s);
    }

    private static bool ExecuteGatherHay(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, step.Building);
        if (s.Timer > 1e-9) return false;
        Consume(w, s, ReservationKind.Deposit, null, null, x: step.CellX, y: step.CellY);
        if (w.Livestock.Cocks.GetValueOrDefault(step.Amount) is not { } cock) return Advance(s);
        w.Livestock.Cocks.Remove(cock.Id);
        s.CargoResource = step.Resource;
        s.CargoAmount += cock.Amount;
        w.Stats.Produced(step.Resource!, cock.Amount);
        return Advance(s);
    }

    /// <summary>On the day of the toloka everybody whose work can wait makes hay; false = nothing to do there now.</summary>
    private static bool PlanToloka(SimContext c, Settler s)
    {
        var w = c.World;
        if (!TolokaRules.IsToday(w) || w.EnemyCount > 0 || !TolokaRules.Joins(w, s) || ReapsLate(w, s)) return false;
        foreach (var barn in TolokaRules.Barns(w).OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
            if (PlanHay(c, s, barn, w.Defs.Building(barn.DefId).Harvest!) is null) return true;
        return false;
    }

    // ----- Children by the herd -----

    /// <summary>A child goes to a herd that is out not far from home and minds it for a while.</summary>
    private static bool PlanMindHerd(SimContext c, Settler s)
    {
        var w = c.World;
        var rules = w.Defs.Livestock.Helper;
        if (rules.Time <= 0 || s.Home is not { } home || w.GetBuilding(home) is not { } house || AlarmRules.BeastSeason(w)) return false;
        var seconds = c.Tick * c.Dt;
        foreach (var id in w.Livestock.Pastures.Keys)
        {
            var pen = new BuildingId(id);
            if (HerdRules.Out(w, pen, seconds) is not { } pasture || pasture.Place.DistanceTo(house.Position) > rules.Radius || w.Nav.RegionOf(pasture.Place) != w.Nav.RegionOf(s.Position)) continue;
            if (w.Settlers.Any(o => o.Id != s.Id && o.Plan.Any(p => p.Kind == StepKind.MindHerd && p.Building == pen))) continue;
            var angle = s.Id.Value * 2.4;
            var spot = pasture.Place + new Core.Geometry.Vec2(Math.Cos(angle), Math.Sin(angle)) * 3;
            s.Plan.Add(Move(w.Nav.IsGround(spot) && w.Nav.RegionOf(spot) == w.Nav.RegionOf(s.Position) ? spot : pasture.Place, SettlerActivity.Herding));
            s.Plan.Add(new TaskStep(StepKind.MindHerd) { Building = pen, Duration = rules.Time, Activity = SettlerActivity.Herding });
            return true;
        }
        return false;
    }

    /// <summary>Keeps the herd out while the herder is away, as long as there is grass here.</summary>
    private static bool ExecuteMindHerd(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var seconds = c.Tick * c.Dt;
        if (step.Building is not { } pen || HerdRules.Out(w, pen, seconds) is not { } pasture) return Advance(s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        if (pasture.Until < seconds + 10 && HerdRules.IsWorthStaying(w, pasture.Place)) w.Livestock.Pastures[pen.Value] = pasture with { Until = seconds + 10 };
        s.Timer -= c.Dt;
        return s.Timer <= 1e-9 && Advance(s);
    }

    /// <summary>Leads the herd to the place and stands by it.</summary>
    private static bool ExecuteHerd(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (step.Building is not { } pen || !w.IsComplete(pen)) return Fail(c, s);
        if (s.Position.DistanceTo(step.Point) > 1.5)
        {
            if (s.Path is null || NextWaypointBlocked(w.Nav, s))
            {
                (s.Path, s.PathIndex, s.StepStarted) = (Navigation.Pathfinder.FindPath(w.Nav, s.Position, step.Point), 0, false);
                if (s.Path is null) return Fail(c, s);
            }
            if (HerdThreats.IsDanger(w, step.Point)) return Fail(c, s);
            Pasture(c, pen, step);
            var budget = Math.Min(w.Defs.Population.WalkSpeed, 1.2) * w.WalkSpeedFactor * WoundRules.WalkSpeed(w, s) * AgeRules.WalkSpeed(w, s) * c.Dt; // at the pace of the herd
            var stood = w.Nav.CellOf(s.Position);
            (s.Position, s.PathIndex) = Navigation.Walker.Walk(w.Nav, s.Position, s.Path, s.PathIndex, budget);
            if (w.Nav.CellOf(s.Position) is var now && now != stood) w.Tread(now.X, now.Y);
            if (s.PathIndex < s.Path.Count) return false;
        }
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        if (HerdThreats.IsDanger(w, step.Point)) return Advance(s);
        Pasture(c, pen, step);
        s.Timer -= WorkProgress(c, s, pen);
        return s.Timer <= 1e-9 && Advance(s);
    }

    private static void Pasture(SimContext c, BuildingId pen, TaskStep step)
    {
        var w = c.World;
        var state = w.Livestock;
        var seconds = c.Tick * c.Dt;
        var first = HerdRules.Out(w, pen, seconds) is null;
        state.Pastures[pen.Value] = new Pasture(step.Point, seconds + w.Defs.Livestock.HerderLeaves);
        var feast = w.Defs.Livestock.Outing;
        var year = w.Day / w.Defs.Calendar.DaysPerYear;
        if (!first || feast.Heads <= 0 || state.LastOutingYear >= year || w.Season.Id != feast.Season || !HerdRules.MayGraze(w, seconds) || HerdRules.HerdOf(w, pen).Count() < feast.Heads) return;
        state.LastOutingYear = year;
        var need = w.Defs.NeedIndex(feast.Need);
        foreach (var s in w.Settlers) s.Needs[need] = Math.Min(1, s.Needs[need] + feast.Value);
        c.Events.Publish(new SpringOuting(pen, step.Point));
    }
}
