using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Work in the pen (stage С5, Х3): milking, shearing and, in autumn, slaughter. What it gives waits there to be carried off.</summary>
public sealed partial class SettlerSystem
{
    private static bool IsYardWork(StepKind kind) => kind is StepKind.Milk or StepKind.Shear or StepKind.Slaughter or StepKind.TrainOx or StepKind.MuckOut;

    /// <summary>Somebody else works among the animals of this pen, or is on the way to.</summary>
    private static bool YardIsBusy(GameWorld w, Settler s, BuildingId pen) =>
        w.GetState(pen)!.Workers.Any(id => id != s.Id && w.GetSettler(id) is { } o && o.Plan.Skip(o.StepIndex).Any(p => IsYardWork(p.Kind) && p.Building == pen));

    /// <summary>What is to be done with the herd while it is at home.</summary>
    private static bool PlanYard(SimContext c, Settler s, Building pen, BuildingState state)
    {
        var w = c.World;
        if (state.Output is not { } larder) return false;
        var rules = w.Defs.Livestock;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        var herd = HerdRules.HerdOf(w, pen.Id).Where(a => HerdGoods.IsAtHome(w, a) && w.Nav.RegionOf(a.Position) == w.Nav.RegionOf(s.Position)).ToList();
        if (herd.Count == 0) return false;

        if (herd.FirstOrDefault(a => HerdGoods.IsCulled(w, a)) is { } ill && HerdGoods.Yield(w, ill, now).Hides <= larder.FreeSpace) { Go(ill, StepKind.Slaughter, rules.Slaughter.Time, SettlerActivity.Slaughtering); return true; }

        if (HerdGoods.IsSlaughterTime(w) && HerdGoods.Surplus(w, pen.Id, now).FirstOrDefault(herd.Contains) is { } doomed)
        {
            var (meat, hides, tallow) = HerdGoods.Yield(w, doomed, now);
            if (larder.FreeSpace >= meat + hides + tallow) { Go(doomed, StepKind.Slaughter, rules.Slaughter.Time, SettlerActivity.Slaughtering); return true; }
            if (ReachableAccess(w, s, pen.Id) is { } gate && PlanCarryOut(c, s, pen, state, gate)) return true;
        }

        // Worth the bucket: half a day's milk of those that give any.
        var milkers = herd.Where(a => a.Milk >= 1).ToList();
        if (milkers.Count > 0 && larder.FreeSpace > 0 && milkers.Sum(a => a.Milk) >= 0.5 * herd.Where(a => HerdGoods.InMilk(w, a, now)).Sum(a => HerdRules.Def(w, a).Milk))
        {
            Go(milkers[0], StepKind.Milk, rules.Milk.Time * milkers.Count, SettlerActivity.Milking);
            return true;
        }

        var woolly = herd.Where(a => HerdGoods.MayShear(w, a)).ToList();
        if (woolly.Count > 0 && larder.FreeSpace >= HerdRules.Def(w, woolly[0]).Wool)
        {
            Go(woolly[0], StepKind.Shear, rules.Wool.Time, SettlerActivity.Shearing);
            return true;
        }

        if (MurrainRules.WantsMucking(w, pen.Id))
        {
            Go(herd[0], StepKind.MuckOut, rules.Murrain.MuckTime, SettlerActivity.SpreadingDung);
            return true;
        }

        if (Pupil(w, herd) is { } pupil)
        {
            Go(pupil, StepKind.TrainOx, rules.Oxen.TrainTime, SettlerActivity.TrainingOx);
            return true;
        }
        return false;

        void Go(Animal a, StepKind kind, double time, SettlerActivity activity)
        {
            state.Status = WorkStatus.Ok;
            s.Plan.Add(Move(a.Position, SettlerActivity.GoingToWork));
            s.Plan.Add(new TaskStep(kind) { Building = pen.Id, Amount = a.Id, Duration = time, Activity = activity });
        }
    }

    private static bool ExecuteYard(SimContext c, Settler s, TaskStep step)
    {
        var w = c.World;
        if (step.Building is not { } pen || w.GetState(pen)?.Output is not { } larder) return Fail(c, s);
        if (!s.StepStarted) { s.Timer = step.Duration; s.StepStarted = true; }
        s.Timer -= WorkProgress(c, s, pen);
        if (s.Timer > 1e-9) return false;
        var rules = w.Defs.Livestock;
        var one = w.Livestock.Animals.GetValueOrDefault(step.Amount) is { } x && x.Pen == pen ? x : null;
        switch (step.Kind)
        {
            case StepKind.Milk:
                foreach (var a in HerdRules.HerdOf(w, pen).Where(a => a.Milk >= 1 && HerdGoods.IsAtHome(w, a)))
                {
                    var pail = Math.Min((int)a.Milk, larder.FreeSpace);
                    if (pail <= 0) break;
                    a.Milk -= pail;
                    Give(rules.Milk.Resource, pail);
                }
                break;
            case StepKind.Shear when one is not null && HerdGoods.MayShear(w, one) && larder.FreeSpace >= HerdRules.Def(w, one).Wool:
                one.Fleece = 0;
                Give(rules.Wool.Resource, HerdRules.Def(w, one).Wool);
                break;
            case StepKind.TrainOx when one is { Ox: true }:
                Teach(c, one);
                break;
            case StepKind.MuckOut:
                var heap = w.GetState(pen)!;
                if (OxRules.DungReady(w, pen) >= rules.Murrain.Muck) heap.Dung -= rules.Murrain.Muck;
                break;
            case StepKind.Slaughter when one is not null:
                var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
                // The player may have changed their mind meanwhile.
                if (!HerdGoods.IsDoomed(w, one, now)) break;
                var (meat, hides, tallow) = HerdGoods.Yield(w, one, now);
                if (larder.FreeSpace < meat + hides + tallow) break;
                HerdGoods.Lose(w, one, leavesHide: false);
                Give(rules.Slaughter.Meat, meat);
                Give(rules.Slaughter.Hides, hides);
                Give(rules.Slaughter.Tallow, tallow);
                c.Events.Publish(new AnimalSlaughtered(one, meat, hides, tallow));
                break;
        }
        return Advance(s);

        void Give(string resource, int amount)
        {
            if (amount <= 0) return;
            larder.Add(resource, amount);
            w.Stats.Produced(resource, amount);
        }
    }
}
