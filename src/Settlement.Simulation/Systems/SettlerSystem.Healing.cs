using Settlement.Core.Defs;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The healer's work (stage С6, Б3): patients first, then sick beasts, then herbs for the winter; also those who go to be treated, and hot soup.</summary>
public sealed partial class SettlerSystem
{
    /// <summary>A sick or wounded settler goes to a healer to be given herbs or have the wound dressed; once a day while it is sick.</summary>
    private static bool PlanTreatment(SimContext c, Settler s)
    {
        var w = c.World;
        // For the next dose it waits till the morning.
        if (s.Wound is not { Treated: false } && s.Cared && SleepRules.WantsSleep(w, s, c.Tick * c.Dt)) return false;
        if (FindHealer(w, s) is not { } healer) return false;
        var healing = w.Defs.Building(healer.DefId).Healing!;
        s.Plan.Add(Move(ReachableAccess(w, s, healer.Id)!.Value, SettlerActivity.BeingTreated));
        s.Plan.Add(new TaskStep(StepKind.Treat) { Building = healer.Id, Duration = healing.TreatTime, Activity = SettlerActivity.BeingTreated });
        return true;
    }

    /// <summary>The nearest healer's house where somebody can treat it; a healer who is ill sees to themselves.</summary>
    private static Building? FindHealer(GameWorld w, Settler s) => HealingRules.Huts(w)
        .OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value)
        .FirstOrDefault(b => (s.Workplace == b.Id || HealingRules.IsStaffed(w, b.Id)) && ReachableAccess(w, s, b.Id) is not null);

    private static bool ExecuteTend(SimContext c, Settler s, TaskStep step)
    {
        Practise(c, s, step.Building);
        return ExecuteWait(c, s, step);
    }

    private static bool ExecuteTreat(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var hut = w.GetBuilding(step.Building!.Value)!;
        if (w.Defs.Building(hut.DefId).Healing is not { } rules) return Fail(c, s);
        var healer = HealingRules.HealerAt(w, hut.Id);
        var standIn = healer is null ? HealingRules.StandIn(w, hut.Id) : null;
        if (healer is null && standIn is null && s.Workplace != hut.Id) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt * SkillRules.BestSpeed(w, step.Building.Value);
        if (s.Timer > 1e-9) return false;
        if (!WoundRules.NeedsHealer(s)) return Advance(s);
        var herbs = HealingRules.Use(w, hut, rules.Herb);
        if (s.Disease is not null)
        {
            var first = !s.Cared;
            HealingRules.Give(s, rules.CareDays, herbs, healer is null ? rules.StandIn : 1);
            c.Events.Publish(new SettlerTreated(s.Id, herbs, first, standIn?.Id));
        }
        if (w.DressWound(s, herbs)) c.Events.Publish(new WoundDressed(s.Id));
        return Advance(s);
    }

    /// <summary>The healer's day.</summary>
    private static void PlanHealer(SimContext c, Settler s, Building building, BuildingState state, HealingDef healing)
    {
        var w = c.World;
        if (!HealingRules.IsFit(s))
        {
            state.Status = WorkStatus.HealerSick;
            PlanIdle(c, s, SettlerActivity.Recovering);
            return;
        }
        if (ReachableAccess(w, s, building.Id) is not { } access) { Wait(c, s, SettlerActivity.Waiting); return; }
        state.Status = WorkStatus.Ok;
        if (w.Settlers.Any(o => o.Id != s.Id && WoundRules.NeedsHealer(o)))
        {
            s.Plan.Add(Move(access, SettlerActivity.GoingToWork));
            s.Plan.Add(new TaskStep(StepKind.Tend) { Building = building.Id, Duration = healing.WorkTime, Activity = SettlerActivity.Treating });
            return;
        }
        if (PlanFetchHerbs(w, s, building, state, healing, access) || PlanBeastCare(w, s, building, state, healing, access) || PlanGatherHerbs(c, s, building, state, healing, access)) return;
        state.Status = WorkStatus.NoPatients;
        PlanIdle(c, s);
    }

    /// <summary>Herbs from the stores to the shelf when it is almost bare.</summary>
    private static bool PlanFetchHerbs(GameWorld w, Settler s, Building hut, BuildingState state, HealingDef healing, Core.Geometry.Vec2 door)
    {
        if (state.Input is not { } shelf || shelf.Amount(healing.Herb) + Incoming(w, hut.Id, healing.Herb) >= Math.Min(3, shelf.Capacity)) return false;
        foreach (var (store, storage) in w.StoragesByDistance(hut.Position))
        {
            var amount = Math.Min(Math.Min(w.CarryCapacityOf(hut.Id), shelf.FreeSpace), storage.Available(healing.Herb));
            if (amount <= 0 || ReachableAccess(w, s, store.Id) is not { } access) continue;
            storage.ReserveOut(healing.Herb, amount);
            shelf.ReserveIn(amount);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = store.Id, Resource = healing.Herb, Amount = amount });
            s.Reservations.Add(new Reservation(ReservationKind.StorageIn) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input });
            s.Plan.Add(Move(access, SettlerActivity.FetchingInputs));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = store.Id, Resource = healing.Herb, Amount = amount, Activity = SettlerActivity.FetchingInputs });
            s.Plan.Add(Move(door, SettlerActivity.FetchingInputs));
            s.Plan.Add(new TaskStep(StepKind.Store) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input, Activity = SettlerActivity.FetchingInputs });
            return true;
        }
        return false;
    }

    /// <summary>To the pen with the murrain in it, a bunch of herbs for each sick animal.</summary>
    private static bool PlanBeastCare(GameWorld w, Settler s, Building hut, BuildingState state, HealingDef healing, Core.Geometry.Vec2 door)
    {
        if (state.Input is not { } shelf || shelf.Available(healing.Herb) <= 0) return false;
        foreach (var pen in w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null && w.IsComplete(b.Id)).OrderBy(b => b.Position.DistanceTo(hut.Position)).ThenBy(b => b.Id.Value))
        {
            var ailing = w.GetState(pen.Id)!.CullSick ? 0 : HealingRules.Ailing(w, pen.Id).Count();
            if (ailing == 0 || HerdThreats.IsDanger(w, pen.Position) || ReachableAccess(w, s, pen.Id) is not { } gate) continue;
            var amount = Math.Min(Math.Min(ailing, shelf.Available(healing.Herb)), w.CarryCapacityOf(hut.Id));
            shelf.ReserveOut(healing.Herb, amount);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input });
            s.Plan.Add(Move(door, SettlerActivity.TreatingBeasts));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input, Activity = SettlerActivity.TreatingBeasts });
            s.Plan.Add(Move(gate, SettlerActivity.TreatingBeasts));
            s.Plan.Add(new TaskStep(StepKind.TreatBeasts) { Building = pen.Id, Resource = healing.Herb, Amount = amount, Duration = healing.BeastTime * amount, Activity = SettlerActivity.TreatingBeasts });
            return true;
        }
        return false;
    }

    private static bool ExecuteTreatBeasts(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var pen = step.Building!.Value;
        if (!s.HasCargo || HealingRules.Settings(w) is not { } rules) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, s.Workplace);
        if (s.Timer > 1e-9) return false;
        var treated = 0;
        foreach (var a in HealingRules.Ailing(w, pen).Take(s.CargoAmount).ToList())
        {
            a.CareLeft = rules.BeastDays;
            treated++;
        }
        if (treated == 0) return Advance(s); // too late, or they are well: the herbs go back
        w.Stats.Consumed(step.Resource!, treated);
        DropCargo(s, treated);
        c.Events.Publish(new BeastsTreated(pen, s.Id, treated));
        return Advance(s);
    }

    /// <summary>Out to the meadows from spring to autumn, until there is enough for the winter.</summary>
    private static bool PlanGatherHerbs(SimContext c, Settler s, Building hut, BuildingState state, HealingDef healing, Core.Geometry.Vec2 door)
    {
        var w = c.World;
        if (!HealingRules.IsSeason(w) || HayRules.IsRaining(w) || w.EnemyCount > 0 || HealingRules.Stock(w) >= HealingRules.Wanted(w)) return false;
        var amount = Math.Min(healing.PerTrip, w.CarryCapacityOf(hut.Id));
        var toShelf = state.Input is { } shelf && shelf.FreeSpace >= amount;
        if (!toShelf && w.StoragesFor(healing.Herb, hut.Position).All(x => w.RoomFor(x.Storage, healing.Herb) < amount)) { state.Status = WorkStatus.StorageFull; return false; }
        var rng = new DeterministicRng(w.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ (0x9E3779B97F4A7C15UL * (ulong)s.Id.Value) ^ 0x4E2BUL);
        if (HealingRules.Patch(w, hut.Position, s.Position, healing.Radius, rng) is not { } patch) return false;
        var (x, y) = patch.Cell;
        w.Map.Deposits.Reserve(x, y);
        s.Reservations.Add(new Reservation(ReservationKind.Deposit) { CellX = x, CellY = y });
        s.Plan.Add(Move(w.Map.CellCenter(x, y), SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.GatherHerbs) { Building = hut.Id, CellX = x, CellY = y, Resource = healing.Herb, Amount = amount, Duration = healing.GatherTime / Math.Max(0.3, patch.Share), Activity = SettlerActivity.GatheringHerbs });
        if (!toShelf) return true; // what is in hand goes to the stores
        state.Input!.ReserveIn(amount);
        s.Reservations.Add(new Reservation(ReservationKind.StorageIn) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input });
        s.Plan.Add(Move(door, SettlerActivity.CarryingToStorage));
        s.Plan.Add(new TaskStep(StepKind.Store) { Building = hut.Id, Resource = healing.Herb, Amount = amount, Buffer = BufferKind.Input, Activity = SettlerActivity.CarryingToStorage });
        return true;
    }

    private static bool ExecuteGatherHerbs(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, step.Building);
        if (s.Timer > 1e-9) return false;
        Consume(w, s, ReservationKind.Deposit, null, null, x: step.CellX, y: step.CellY);
        s.CargoResource = step.Resource;
        s.CargoAmount += step.Amount;
        w.Stats.Produced(step.Resource!, step.Amount);
        return Advance(s);
    }

    /// <summary>Whoever stands in for a healer who lies ill goes to the hut when somebody is waiting there.</summary>
    private static bool PlanStandIn(GameWorld w, Settler s)
    {
        if (!w.Settlers.Any(o => o.Id != s.Id && WoundRules.NeedsHealer(o))) return false;
        foreach (var hut in HealingRules.Huts(w))
        {
            if (HealingRules.StandIn(w, hut.Id)?.Id != s.Id || ReachableAccess(w, s, hut.Id) is not { } door) continue;
            s.Plan.Add(Move(door, SettlerActivity.GoingToWork));
            s.Plan.Add(new TaskStep(StepKind.Tend) { Building = hut.Id, Duration = w.Defs.Building(hut.DefId).Healing!.WorkTime, Activity = SettlerActivity.Treating });
            return true;
        }
        return false;
    }

    /// <summary>A sick one with a warm home takes meat or fish there and has it as a hot soup: it helps against a cold.</summary>
    private static bool PlanSoup(SimContext c, Settler s)
    {
        var w = c.World;
        var soup = w.Defs.Threats.Sickness.Soup;
        if (s.Disease is not { } id || s.SoupLeft > 0 || !soup.Diseases.Contains(id) || s.HasCargo) return false;
        var need = w.Defs.NeedSettings.FoodNeed;
        if (s.Needs[w.Defs.NeedIndex(need)] > soup.EatsBelow || w.Defs.TryGetNeedIndex(w.Defs.Threats.Sickness.WarmthNeed, out var warmth) && s.Needs[warmth] < soup.Warm) return false;
        if (s.Home is not { } home || !w.IsComplete(home) || SleepRules.WantsSleep(w, s, c.Tick * c.Dt) || ReachableAccess(w, s, home) is not { } door) return false;
        foreach (var (b, storage) in w.StoragesByDistance(s.Position))
        {
            // What goes bad first goes into the pot first.
            var dish = soup.Resources.Where(r => storage.Available(r) > 0).OrderByDescending(r => SpoilRules.Haste(w, r)).ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
            if (dish is null || ReachableAccess(w, s, b.Id) is not { } access) continue;
            storage.ReserveOut(dish, 1);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = dish, Amount = 1 });
            s.Plan.Add(Move(access, SettlerActivity.GettingSupplies));
            s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = b.Id, Resource = dish, Amount = 1, Activity = SettlerActivity.GettingSupplies });
            s.Plan.Add(Move(door, SettlerActivity.HavingSoup));
            s.Plan.Add(new TaskStep(StepKind.UseCargo) { Building = home, Need = need, Value = w.Defs.Resource(dish).Needs[need], Duration = soup.Time, Activity = SettlerActivity.HavingSoup });
            return true;
        }
        return false;
    }
}
