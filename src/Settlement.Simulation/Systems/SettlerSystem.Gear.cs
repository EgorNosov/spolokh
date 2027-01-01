using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Weapons and armour as work (stage С7, К2): gathering them on the field after a fight, and mending them in the workshops that make them.</summary>
public sealed partial class SettlerSystem
{
    // ---------- The field after a fight ----------

    /// <summary>Goes for the nearest things on the field and as many beside them as it can carry. Free hands and soldiers at once, workers when it has lain for a while.</summary>
    private static bool PlanGatherGear(SimContext c, Settler s)
    {
        var w = c.World;
        if (w.FieldGear.Count == 0 || s.Disease is not null || s.Wound is not null || !GearRules.FieldIsQuiet(w)) return false;
        var rules = GearRules.Settings(w);
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        var region = w.Nav.RegionOf(s.Position);
        if (region < 0) return false;
        var lying = w.FieldGear.Where(g => g.Taker is null && (s.Workplace is null || now - g.Since >= rules.WorkersAfterDays) && w.Nav.RegionOf(g.Position) == region)
            .OrderBy(g => g.Position.DistanceTo(s.Position)).ThenBy(g => g.Id).ToList();
        if (lying.Count == 0) return false;
        var home = w.Buildings.Where(b => w.IsComplete(b.Id) && w.Defs.Building(b.DefId) is var d && (d.Barracks is not null || w.GetState(b.Id)!.Storage is not null) && ReachableAccess(w, s, b.Id) is not null)
            .OrderBy(b => w.Defs.Building(b.DefId).Barracks is null ? 1 : 0).ThenBy(b => b.Position.DistanceTo(lying[0].Position)).ThenBy(b => b.Id.Value).FirstOrDefault();
        if (home is null) return false;
        foreach (var g in lying.Where(g => g.Position.DistanceTo(lying[0].Position) <= rules.Reach).Take(rules.PerTrip))
        {
            g.Taker = s.Id.Value;
            s.Reservations.Add(new Reservation(ReservationKind.Gear) { Amount = g.Id });
            s.Plan.Add(Move(g.Position, SettlerActivity.GatheringGear));
            s.Plan.Add(new TaskStep(StepKind.LiftGear) { Amount = g.Id, Activity = SettlerActivity.GatheringGear });
        }
        s.Plan.Add(Move(ReachableAccess(w, s, home.Id)!.Value, SettlerActivity.CarryingGear));
        s.Plan.Add(new TaskStep(StepKind.LayGear) { Building = home.Id, Activity = SettlerActivity.CarryingGear });
        return true;
    }

    private static bool ExecuteLiftGear(SimContext c, Settler s, TaskStep step)
    {
        if (c.World.FieldGear.FirstOrDefault(g => g.Id == step.Amount) is not { } gear || gear.Taker != s.Id.Value) return Fail(c, s);
        gear.Carried = true;
        return Advance(s);
    }

    private static bool ExecuteLayGear(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var brought = w.FieldGear.Where(g => g.Carried && g.Taker == s.Id.Value).ToList();
        foreach (var g in brought)
        {
            w.FieldGear.Remove(g);
            GearRules.PutAway(w, g.Piece, s.Position);
        }
        s.Reservations.RemoveAll(r => r.Kind == ReservationKind.Gear);
        if (brought.Count > 0) c.Events.Publish(new GearGathered(s.Id, brought.Count));
        return Advance(s);
    }

    // ---------- Mending ----------

    /// <summary>Worn weapons and armour come before new ones: a lot of material mends several.</summary>
    private static bool PlanMend(SimContext c, Settler s, Building shop, BuildingState state)
    {
        var w = c.World;
        if (state.Input is not { } input || GearRules.MendsNow(w, shop.DefId) is not { } item || ReachableAccess(w, s, shop.Id) is not { } access) return false;
        var def = GearRules.Def(w, item)!;
        if (def.Mend.Any(kv => input.Available(kv.Key) < kv.Value))
            return PlanFetchInput(c, s, shop, state, new RecipeDef { Id = "mend", Inputs = def.Mend }, access);
        foreach (var (res, n) in def.Mend)
        {
            input.ReserveOut(res, n);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = shop.Id, Resource = res, Amount = n, Buffer = BufferKind.Input });
        }
        state.Status = WorkStatus.Ok;
        s.Plan.Add(Move(access, SettlerActivity.GoingToWork));
        s.Plan.Add(new TaskStep(StepKind.Mend) { Building = shop.Id, Resource = item, Duration = def.MendTime, Activity = SettlerActivity.Mending });
        return true;
    }

    /// <summary>Armour or a weapon for the leader of a squad, made to order (Д1).</summary>
    private static bool PlanArmour(SimContext c, Settler s, Building shop, BuildingState state)
    {
        var w = c.World;
        if (state.Input is not { } input || Ordered(w, shop.DefId) is not { } order || ReachableAccess(w, s, shop.Id) is not { } access) return false;
        if (order.Cost.Any(kv => input.Available(kv.Key) < kv.Value))
        {
            if (PlanFetchInput(c, s, shop, state, new RecipeDef { Id = "leader", Inputs = order.Cost }, access, single: true)) return true;
            // The bench is full of what the everyday work takes: the spare goes back to the stores, or there would never be room for the rest.
            return input.FreeSpace <= 0 && input.Contents.Select(kv => kv.Key).OrderBy(r => r, StringComparer.Ordinal).Select(r => (Resource: r, Spare: input.Available(r) - order.Cost.GetValueOrDefault(r))).Where(x => x.Spare > 0)
                .Select(x => (x.Resource, Spare: Math.Min(x.Spare, w.CarryCapacityOf(shop.Id)))).ToList().Any(x => PlanCarryBack(c, s, shop, input, BufferKind.Input, x.Resource, x.Spare, access));
        }
        foreach (var (res, n) in order.Cost)
        {
            input.ReserveOut(res, n);
            s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = shop.Id, Resource = res, Amount = n, Buffer = BufferKind.Input });
        }
        state.Status = WorkStatus.Ok;
        s.Plan.Add(Move(access, SettlerActivity.GoingToWork));
        s.Plan.Add(order.Step with { Building = shop.Id });
        return true;
    }

    /// <summary>What a workshop has to make to order: of a trophy (Д5), else for a leader.</summary>
    private static (Dictionary<string, int> Cost, TaskStep Step)? Ordered(GameWorld w, string shop) =>
        CraftRules.Next(w, shop) is { } craft ? (craft.Cost, new TaskStep(StepKind.WorkTrophy) { Resource = craft.Id, Duration = craft.WorkTime, Activity = SettlerActivity.WorkingTrophy })
            : LeaderRules.Next(w, shop) is var (squad, piece) ? (piece.Cost, new TaskStep(StepKind.ForgeArmour) { Amount = squad.Id, Resource = piece.Gear, Duration = piece.WorkTime, Activity = SettlerActivity.ForgingArmour }) : null;

    /// <summary>Goods, gear or a relic made of what a monster left (Д5).</summary>
    private static bool ExecuteTrophy(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var id = step.Building!.Value;
        if (w.GetState(id)?.Input is not { } input || CraftRules.Def(w, step.Resource ?? "") is not { } craft || !CraftRules.IsOrdered(w, craft)) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, id);
        if (s.Timer > 1e-9) return false;
        if (!CraftRules.HasRoom(w, craft)) { w.GetState(id)!.Status = WorkStatus.StorageFull; return Fail(c, s); }
        foreach (var (res, n) in craft.Cost)
        {
            input.TakeReserved(res, n);
            Consume(w, s, ReservationKind.StorageOut, id, res, BufferKind.Input);
            w.Stats.Consumed(res, n);
        }
        CraftRules.Made(w, craft, s.Position);
        c.Events.Publish(new TrophyWorked(craft.Id, id));
        return Advance(s);
    }

    private static bool ExecuteArmour(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var id = step.Building!.Value;
        // The order was taken back, or the squad is no more: the material stays.
        if (w.GetState(id)?.Input is not { } input || LeaderRules.Def(w, step.Resource ?? "") is not { } piece
            || w.Squads.GetValueOrDefault(step.Amount) is not { } squad || !squad.Orders.Contains(piece.Gear)) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, id);
        if (s.Timer > 1e-9) return false;
        foreach (var (res, n) in piece.Cost)
        {
            input.TakeReserved(res, n);
            Consume(w, s, ReservationKind.StorageOut, id, res, BufferKind.Input);
            w.Stats.Consumed(res, n);
        }
        LeaderRules.Made(w, squad, piece);
        c.Events.Publish(new LeaderGearMade(squad.Id, piece.Gear, id));
        return Advance(s);
    }

    private static bool ExecuteMend(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var id = step.Building!.Value;
        if (w.GetState(id)?.Input is not { } input || GearRules.Def(w, step.Resource!) is not { } def) return Fail(c, s);
        if (GearRules.ToMend(w, step.Resource!).Count == 0) return Fail(c, s); // the soldiers were called out: the material stays
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, id);
        if (s.Timer > 1e-9) return false;
        foreach (var (res, n) in def.Mend)
        {
            input.TakeReserved(res, n);
            Consume(w, s, ReservationKind.StorageOut, id, res, BufferKind.Input);
            w.Stats.Consumed(res, n);
        }
        c.Events.Publish(new GearMended(id, step.Resource!, GearRules.Mend(w, step.Resource!, s.Position)));
        return Advance(s);
    }
}
