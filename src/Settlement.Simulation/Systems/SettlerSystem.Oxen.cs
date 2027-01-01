using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Work with oxen (stage С5, Х4): the yoke, the plough, the cart, and the dung brought to the fields.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>
    /// Steps to have a pair in the yoke, none if one is there already; false = there is no free pair within reach.
    /// </summary>
    private static bool PlanYoke(GameWorld w, Settler s, bool cart, double reach)
    {
        if (OxRules.TeamOf(w, s) is { } own && (own.Cart == cart || cart)) return true;
        if (OxRules.TeamOf(w, s) is not null) w.Livestock.Teams.Remove(s.Id.Value); // from the cart to the plough: a new start
        if (OxRules.Free(w, s, reach) is not var (a, _)) return false;
        s.Plan.Add(Move(a.Position, SettlerActivity.Yoking));
        s.Plan.Add(new TaskStep(StepKind.Yoke) { Amount = a.Id, Duration = OxRules.Settings(w).YokeTime, Activity = SettlerActivity.Yoking });
        return true;
    }

    private static bool ExecuteYoke(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (w.Livestock.Animals.GetValueOrDefault(step.Amount) is not { } a || OxRules.MateOf(w, a) is not { } b || OxRules.IsYoked(w, a) || OxRules.IsYoked(w, b)) return Fail(c, s);
        if (!s.StepStarted)
        {
            if (s.Position.DistanceTo(a.Position) > 4)
            {
                // It has grazed on meanwhile.
                s.Plan.Insert(s.StepIndex, Move(a.Position, step.Activity));
                s.Path = null;
                return false;
            }
            (s.Timer, s.StepStarted) = (step.Duration, true);
        }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var middle = (a.Position + b.Position) * 0.5;
        if (middle.DistanceTo(a.Position) > 3) middle = a.Position;
        w.Livestock.Teams[s.Id.Value] = new OxTeam(a.Id, b.Id) { Oxen = middle, PreviousOxen = middle, Rig = middle + new Vec2(0, 1), PreviousRig = middle + new Vec2(0, 1) };
        return Advance(s);
    }

    // ----- Dung -----

    /// <summary>
    /// The way from the heap of a pen to the weakest field that lies fallow, with as much as can be carried; false = nothing to bring.
    /// </summary>
    private static bool PlanDung(SimContext c, Settler s, int load, Vec2? near, double radius, SettlerActivity walk)
    {
        var w = c.World;
        foreach (var field in w.Buildings.Where(b => w.GetState(b.Id)?.Field is { Claimed: false } f && (near is not { } at || b.Position.DistanceTo(at) <= radius) && OxRules.DungWanted(w, f) > 0)
            .OrderBy(b => w.GetState(b.Id)!.Field!.Soil).ThenBy(b => b.Id.Value))
        {
            if (ReachableAccess(w, s, field.Id) is not { } edge) continue;
            var wanted = Math.Min(load, OxRules.DungWanted(w, w.GetState(field.Id)!.Field!));
            var least = Math.Min(wanted, w.Defs.Livestock.Dung.Least);
            foreach (var pen in w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null && OxRules.DungReady(w, b.Id) >= least)
                .OrderBy(b => b.Position.DistanceTo(field.Position)).ThenBy(b => b.Id.Value))
            {
                if (ReachableAccess(w, s, pen.Id) is not { } gate) continue;
                var amount = Math.Min(wanted, OxRules.DungReady(w, pen.Id));
                w.GetState(field.Id)!.Field!.Claimed = true;
                s.Reservations.Add(new Reservation(ReservationKind.FieldWork) { Building = field.Id });
                var time = w.Defs.Livestock.Dung.Time * amount;
                s.Plan.Add(Move(gate, walk));
                s.Plan.Add(new TaskStep(StepKind.TakeDung) { Building = pen.Id, Amount = amount, Duration = time, Activity = SettlerActivity.SpreadingDung });
                s.Plan.Add(Move(edge, walk == SettlerActivity.Driving ? walk : SettlerActivity.CarryingDung));
                s.Plan.Add(new TaskStep(StepKind.SpreadDung) { Building = field.Id, Amount = amount, Duration = time, Activity = SettlerActivity.SpreadingDung });
                return true;
            }
        }
        return false;
    }

    private static bool ExecuteDung(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (step.Building is not { } id || w.GetState(id) is not { } state) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, s.Workplace);
        if (s.Timer > 1e-9) return false;
        var team = OxRules.TeamOf(w, s);
        if (step.Kind == StepKind.TakeDung)
        {
            if (state.Dung < step.Amount) return Fail(c, s);
            state.Dung -= step.Amount;
            if (team is not null) team.Dung = step.Amount;
            return Advance(s);
        }
        if (team is not null) team.Dung = 0;
        if (state.Field is { Stage: FieldStage.Fallow } field) field.Soil = Math.Min(1, field.Soil + step.Amount * w.Defs.Livestock.Dung.Strength * 100 / field.AreaM2);
        Consume(w, s, ReservationKind.FieldWork, id, null);
        return Advance(s);
    }

    // ----- The cart -----

    /// <summary>The carter: big loads only; what one can carry on the back is left to others.</summary>
    private static void PlanCarting(SimContext c, Settler s, Building shed, BuildingState state)
    {
        var w = c.World;
        var load = w.Defs.Livestock.Cart.Load;
        var small = w.CarryCapacityOf(shed.Id);
        // Dung on the cart from a way that was broken off.
        if (OxRules.TeamOf(w, s) is { Dung: > 0 } laden) laden.Dung = 0;
        if (w.Defs.Livestock.IndoorWeather.Contains(w.Weather.Id)) { state.Status = WorkStatus.NoLoads; Wait(c, s, SettlerActivity.Waiting); return; }
        // The plough comes first: with a single pair the cart waits while somebody sows by hand.
        if (OxRules.Pairs(w).Count() < 2 && w.Settlers.Any(o => o.Id != s.Id && OxRules.TeamOf(w, o) is null && o.Plan.Skip(o.StepIndex).Any(p => p.Kind == StepKind.Sow))) { state.Status = WorkStatus.NoOxen; Wait(c, s, SettlerActivity.Waiting); return; }

        var ready = OxRules.TeamOf(w, s) is not null || OxRules.Free(w, s, double.MaxValue) is not null;
        if (!ready) { state.Status = WorkStatus.NoOxen; Wait(c, s, SettlerActivity.Waiting); return; }
        if (ReachableAccess(w, s, shed.Id) is not { } gate || !PlanLoad()) { state.Status = WorkStatus.NoLoads; Wait(c, s, SettlerActivity.Waiting); return; }

        // The load is found; before it come the oxen and the cart.
        state.Status = WorkStatus.Ok;
        var work = s.Plan.ToList();
        s.Plan.Clear();
        PlanYoke(w, s, cart: true, double.MaxValue);
        if (OxRules.TeamOf(w, s) is not { Cart: true })
        {
            s.Plan.Add(Move(gate, SettlerActivity.Driving));
            s.Plan.Add(new TaskStep(StepKind.Harness) { Building = shed.Id, Duration = OxRules.Settings(w).YokeTime, Activity = SettlerActivity.Yoking });
        }
        s.Plan.AddRange(work);
        for (var i = 0; i < s.Plan.Count; i++) s.Plan[i] = s.Plan[i] with { Team = true };

        bool PlanLoad() => PlanMaterials(w, s, load, small) || PlanCocks(w, s, shed, load, small) || PlanGoods(w, s, load, small)
            || PlanDung(c, s, load, null, 0, SettlerActivity.Driving);
    }

    /// <summary>A carter with oxen at hand looks for a load right now: he will take what is more than this in a moment; no limit without one.</summary>
    private static int CartWaits(GameWorld w, Settler builder) => w.Settlers.FirstOrDefault(o => o.Workplace is { } at && w.GetBuilding(at) is { } shed && w.Defs.Building(shed.DefId).Carting
        && w.GetState(at) is { Status: WorkStatus.NoLoads, Paused: false } && o.CurrentStep is { Kind: StepKind.Wait, Activity: SettlerActivity.Waiting }
        && !w.Defs.Livestock.IndoorWeather.Contains(w.Weather.Id) && w.Nav.RegionOf(o.Position) == w.Nav.RegionOf(builder.Position)) is { } carter ? w.CarryCapacityOf(carter.Workplace!.Value) : int.MaxValue;

    /// <summary>Materials for a building site, when more is wanting than one can carry.</summary>
    private static bool PlanMaterials(GameWorld w, Settler s, int load, int small)
    {
        foreach (var (building, site) in w.ConstructionSites().OrderByDescending(x => GameWorld.SiteRank(w.GetState(x.Building.Id)!)).ThenBy(x => x.Building.Position.DistanceTo(s.Position)).ThenBy(x => x.Building.Id.Value))
        {
            var state = w.GetState(building.Id)!;
            if (state.Burning && site == state.Repair || ReachableAccess(w, s, building.Id) is not { } at) continue;
            foreach (var resource in site.Required.Keys)
            {
                var wanted = Math.Min(site.Unclaimed(resource), load);
                if (wanted <= small) continue;
                foreach (var (store, storage) in w.StoragesByDistance(building.Position))
                {
                    var amount = Math.Min(wanted, storage.Available(resource));
                    if (amount <= small || ReachableAccess(w, s, store.Id) is not { } door) continue;
                    storage.ReserveOut(resource, amount);
                    site.ReserveDelivery(resource, amount);
                    s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Id, Resource = resource, Amount = amount });
                    s.Reservations.Add(new Reservation(ReservationKind.SiteDelivery) { Building = building.Id, Resource = resource, Amount = amount });
                    s.Plan.Add(Move(door, SettlerActivity.Driving));
                    s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Id, Resource = resource, Amount = amount, Activity = SettlerActivity.Driving });
                    s.Plan.Add(Move(at, SettlerActivity.Driving));
                    s.Plan.Add(new TaskStep(StepKind.Deliver) { Building = building.Id, Resource = resource, Amount = amount, Activity = SettlerActivity.Driving });
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Dry cocks from the meadows, one after the other; the way to a barn is planned when they are on the cart.</summary>
    private static bool PlanCocks(GameWorld w, Settler s, Building shed, int load, int small)
    {
        if (w.Livestock.Cocks.Count < 2) return false;
        var hay = HayRules.Resource(w);
        var room = w.StoragesFor(hay, shed.Position).Where(x => ReachableAccess(w, s, x.Building.Id) is not null).Select(x => w.RoomFor(x.Storage, hay)).DefaultIfEmpty(0).Max();
        load = Math.Min(load, room);
        var chosen = new List<HayCock>();
        var (from, sum) = (s.Position, 0);
        while (HayRules.Ready(w, from, chosen.Count == 0 ? double.MaxValue : 30, from, chosen) is { } next && sum + next.Amount <= load)
        {
            chosen.Add(next);
            (from, sum) = (next.Place, sum + next.Amount);
        }
        if (sum <= small) return false;
        foreach (var cock in chosen)
        {
            var (x, y) = w.Map.CellOf(cock.Place);
            w.Map.Deposits.Reserve(x, y);
            s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = x, CellY = y });
            s.Plan.Add(Move(cock.Place, SettlerActivity.Driving));
            s.Plan.Add(new TaskStep(StepKind.GatherHay) { Building = shed.Id, CellX = x, CellY = y, Resource = hay, Amount = cock.Id, Duration = w.Defs.Livestock.Hay.GatherTime, Activity = SettlerActivity.GatheringHay });
        }
        return true;
    }

    /// <summary>What lies ready in a workshop or a pen, to the stores.</summary>
    private static bool PlanGoods(GameWorld w, Settler s, int load, int small)
    {
        foreach (var b in w.Buildings.Where(b => w.GetState(b.Id)?.Output is { Total: > 0 }).OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value))
        {
            var output = w.GetState(b.Id)!.Output!;
            if (output.Contents.Select(kv => kv.Key).OrderByDescending(output.Available).ThenBy(r => r, StringComparer.Ordinal).First() is var goods && output.Available(goods) <= small) continue;
            if (ReachableAccess(w, s, b.Id) is not { } door) continue;
            var amount = Math.Min(load, output.Available(goods));
            foreach (var (store, storage) in w.StoragesFor(goods, b.Position))
            {
                if (w.RoomFor(storage, goods) < amount || ReachableAccess(w, s, store.Id) is not { } at) continue;
                output.ReserveOut(goods, amount);
                storage.ReserveIn(amount);
                s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = goods, Amount = amount, Buffer = BufferKind.Output });
                s.Reservations.Add(new Reservation(ReservationKind.StorageIn) { Building = store.Id, Resource = goods, Amount = amount });
                s.Plan.Add(Move(door, SettlerActivity.Driving));
                s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = b.Id, Resource = goods, Amount = amount, Buffer = BufferKind.Output, Activity = SettlerActivity.Driving });
                s.Plan.Add(Move(at, SettlerActivity.Driving));
                s.Plan.Add(new TaskStep(StepKind.Store) { Building = store.Id, Resource = goods, Amount = amount, Activity = SettlerActivity.Driving });
                return true;
            }
        }
        return false;
    }

    private static bool ExecuteHarness(SimContext c, Settler s, TaskStep step)
    {
        if (OxRules.TeamOf(c.World, s) is not { } team) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        team.Cart = true;
        return Advance(s);
    }

    // ----- Lessons -----

    /// <summary>The ox of a pen that has had no lesson today.</summary>
    private static Animal? Pupil(GameWorld w, IEnumerable<Animal> herd) => herd.FirstOrDefault(a => a is { Ox: true, Retired: false } && !OxRules.IsReady(a) && a.LessonDay != w.Day);

    private static void Teach(SimContext c, Animal a)
    {
        var w = c.World;
        a.LessonDay = w.Day;
        a.Trained = Math.Min(1, a.Trained + 1 / OxRules.Settings(w).TrainDays);
        if (!OxRules.IsReady(a)) return;
        a.Trained = 1;
        OxRules.MatchUp(w);
        c.Events.Publish(new OxTrained(a.Id));
    }
}
