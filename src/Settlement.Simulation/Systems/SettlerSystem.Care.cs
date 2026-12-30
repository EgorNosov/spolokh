using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Neighbours bring food, water and firewood to the sick who lie in bed (stage С6, Б4).</summary>
public sealed partial class SettlerSystem
{
    /// <summary>
    /// The family comes in good time, other neighbours when the want is greater; one of them is enough for all who lie in that house.
    /// </summary>
    private static bool PlanCare(SimContext c, Settler s)
    {
        var w = c.World;
        var rules = QuarantineRules.Settings(w);
        if (rules.Reach <= 0 || s.HasCargo || !HealingRules.IsFit(s) || w.EnemyCount > 0) return false;
        if (s.Workplace is { } work && HealingRules.IsHut(w, work) && w.Settlers.Any(o => o.Id != s.Id && WoundRules.NeedsHealer(o))) return false; // the healer has them all to see to
        (Settler Sick, BuildingId Bed, int Need, double Level)? worst = null;
        foreach (var sick in w.Settlers)
        {
            if (sick.Id == s.Id || !QuarantineRules.KeepsBed(w, sick) || QuarantineRules.LiesAt(w, sick) is not { } bed) continue;
            var close = QuarantineRules.IsClose(s, sick);
            if (!close && w.GetBuilding(bed)!.Position.DistanceTo(s.Position) > rules.Reach) continue;
            foreach (var id in rules.Needs)
            {
                var need = w.Defs.NeedIndex(id);
                var level = sick.Needs[need];
                if (level >= (close ? rules.KinBelow : rules.NeighbourBelow) || worst is { } so && level >= so.Level || QuarantineRules.IsServed(w, bed, id)) continue;
                worst = (sick, bed, need, level);
            }
        }
        if (worst is not { } go || ReachableAccess(w, s, go.Bed) is not { } door) return false;
        var def = w.Defs.Needs[go.Need];
        if (def.Kind == Core.Defs.NeedKind.Visit) // water: a bucket for the whole room
        {
            var well = w.Buildings.Where(b => w.Defs.Building(b.DefId).Services.ContainsKey(def.Id) && w.IsComplete(b.Id))
                .OrderBy(b => b.Position.DistanceTo(door)).ThenBy(b => b.Id.Value).FirstOrDefault(b => ReachableAccess(w, s, b.Id) is not null);
            if (well is null) return false;
            var from = w.Defs.Building(well.DefId);
            s.Plan.Add(Move(ReachableAccess(w, s, well.Id)!.Value, SettlerActivity.CarryingWater));
            s.Plan.Add(new TaskStep(StepKind.FetchWater) { Building = well.Id, Duration = from.ServiceTime, Activity = SettlerActivity.CarryingWater });
            s.Plan.Add(Move(door, SettlerActivity.CarryingWater));
            s.Plan.Add(new TaskStep(StepKind.Serve) { Building = go.Bed, Need = def.Id, Value = from.Services[def.Id], Duration = rules.ServeTime, Activity = SettlerActivity.CaringForSick });
        }
        else
        {
            var soup = w.Defs.Threats.Sickness.Soup;
            var hungry = w.Settlers.Count(o => QuarantineRules.KeepsBed(w, o) && QuarantineRules.LiesAt(w, o) == go.Bed && o.Needs[go.Need] < rules.KinBelow);
            var found = false;
            foreach (var (b, storage) in w.StoragesByDistance(w.GetBuilding(go.Bed)!.Position))
            {
                // Something for a hot soup to those it helps; else what goes bad first, then the most filling.
                var dish = w.Defs.Resources.Where(r => r.Needs.ContainsKey(def.Id) && storage.Available(r.Id) > 0)
                    .OrderByDescending(r => go.Sick.SoupLeft <= 0 && soup.Diseases.Contains(go.Sick.Disease!) && soup.Resources.Contains(r.Id))
                    .ThenByDescending(r => SpoilRules.Haste(w, r.Id)).ThenByDescending(r => r.Needs[def.Id]).FirstOrDefault();
                if (dish is null || ReachableAccess(w, s, b.Id) is not { } access) continue;
                var amount = Math.Clamp(hungry, 1, Math.Min(storage.Available(dish.Id), w.Defs.Population.CarryCapacity));
                storage.ReserveOut(dish.Id, amount);
                s.Reservations.Add(new Reservation(ReservationKind.StorageOut) { Building = b.Id, Resource = dish.Id, Amount = amount });
                s.Plan.Add(Move(access, SettlerActivity.CaringForSick));
                s.Plan.Add(new TaskStep(StepKind.PickUp) { Building = b.Id, Resource = dish.Id, Amount = amount, Activity = SettlerActivity.CaringForSick });
                s.Plan.Add(Move(door, SettlerActivity.CaringForSick));
                s.Plan.Add(new TaskStep(StepKind.Serve) { Building = go.Bed, Resource = dish.Id, Need = def.Id, Value = dish.Needs[def.Id], Duration = rules.ServeTime, Activity = SettlerActivity.CaringForSick });
                found = true;
                break;
            }
            if (!found) return false;
        }
        s.Reservations.Add(new Reservation(ReservationKind.Care) { Building = go.Bed, Resource = def.Id, Amount = go.Sick.Id.Value });
        return true;
    }

    private static bool ExecuteServe(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        var bed = step.Building!.Value;
        if (step.Resource is not null && !s.HasCargo) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= c.Dt;
        if (s.Timer > 1e-9) return false;
        var need = w.Defs.NeedIndex(step.Need!);
        var soup = w.Defs.Threats.Sickness.Soup;
        var well = s.Plan.Take(s.StepIndex).LastOrDefault(p => p.Kind == StepKind.FetchWater)?.Building;
        foreach (var sick in w.Settlers.Where(o => o.Id != s.Id && QuarantineRules.KeepsBed(w, o) && QuarantineRules.LiesAt(w, o) == bed && o.Needs[need] < 1 - step.Value / 2)
                     .OrderBy(o => o.Needs[need]).ThenBy(o => o.Id.Value).ToList())
        {
            if (step.Resource is { } dish)
            {
                if (!s.HasCargo) break;
                w.Stats.Consumed(dish, 1);
                DropCargo(s, 1);
                if (soup.Resources.Contains(dish) && soup.Diseases.Contains(sick.Disease!)) sick.SoupLeft = soup.Days;
            }
            else Drinks(c, sick, well);
            Satisfy(w, sick, step.Need!, step.Value);
            if (step.Resource is { } used) Burn(c, bed, used, 1);
            s.SickServed++;
        }
        s.Reservations.RemoveAll(r => r.Kind == ReservationKind.Care);
        return Advance(s);
    }
}
