using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Monsters with ways of their own (stage "New troops", Д5): the unburied dead who walk by night, and what lurks in a marsh.</summary>
public sealed partial class EnemySystem
{
    /// <summary>From house to house while it is dark; at dawn, or back where it lay, it falls and is a body again.</summary>
    private static void Haunt(SimContext c, Enemy e, EnemyDef def, Raid raid)
    {
        var w = c.World;
        if (!w.Night || e.Leaving && e.Position.DistanceTo(raid.Exit) <= ExitDistance)
        {
            var name = raid.Risen?.Name ?? def.Name;
            RisenRules.Fall(w, raid, e.Position, slain: false);
            w.RemoveEnemy(e.Id);
            c.Events.Publish(new EnemyRemoved(e.Id));
            // Nobody saw it, nobody was hurt: then nobody knows.
            if (!raid.Unseen || e.Visited.Count > 0)
                w.Log(raid.EventId, $"{(w.Night ? "Упир" : "На світанку упир")} упав і знову лежить мертвий: {name}. Поховайте, бо встане ще раз", new EventPlace(e.Position), bad: true, major: true);
            return;
        }
        if (e.Leaving) { MoveTo(c, e, def, raid.Exit); return; }

        var region = w.EnemyNav.RegionOf(e.Position);
        var sight = w.InSight(def.AggroRadius);
        if (w.Settlers.Where(s => !EmbassyRules.LetsPass(w, e, s) && !s.Sheltered && s.Health > 0 && !FamilyRules.IsChild(w, s) && s.Position.DistanceTo(e.Position) <= sight && w.EnemyNav.RegionOf(s.Position) == region)
            .OrderBy(s => s.Position.DistanceTo(e.Position)).ThenBy(s => s.Id.Value).FirstOrDefault() is { } awake)
        {
            e.TargetSettler = awake.Id;
            e.Stealing = 0;
            if (awake.Position.DistanceTo(e.Position) <= def.Range) HitSettler(c, e, def, awake);
            else MoveTo(c, e, def, awake.Position);
            return;
        }

        if (RisenRules.NextHouse(w, e, raid) is not { } house)
        {
            // Nobody sleeps yet, and nobody has seen it: it comes to where it lived and waits by the door.
            if (raid.Unseen && e.Visited.Count == 0 && c.Tick * c.Dt - raid.StartSeconds < WaitsFor)
            {
                if (RisenRules.Homes(w, raid, e.Position).FirstOrDefault(b => w.EnemyApproach(b.Id, e.Position) is not null) is { } home && w.DistanceToBuilding(home, e.Position) > def.Range + 0.5)
                    MoveTo(c, e, def, w.EnemyApproach(home.Id, e.Position)!.Value);
                return;
            }
            e.Leaving = true;
            // Noticed in time: whoever is awake behind the door it does not touch.
            if (!raid.Unseen && e.Visited.Count == 0) w.Log(raid.EventId, "Село не спить, і упир побрів назад туди, де лежав", new EventPlace(e.Position), major: true);
            return;
        }
        e.TargetBuilding = house.Id;
        if (w.DistanceToBuilding(house, e.Position) > def.Range + 0.5)
        {
            e.Stealing = 0;
            MoveTo(c, e, def, w.EnemyApproach(house.Id, e.Position)!.Value);
            return;
        }
        e.Stealing += c.Dt;
        if (e.Stealing < RisenRules.Settings(w).DrinkTime) return;
        e.Stealing = 0;
        e.Visited.Add(house.Id.Value);
        if (RisenRules.Drink(w, house) is not { } drained) return;
        c.Events.Publish(new StrengthDrunk(drained.Id, house.Id));
        w.Log("drunk", $"Уночі щось стояло під дверима. {drained.Name} лежить без сил, блідий як полотно", new EventPlace(house.Position, house.Id), bad: true, major: true);
    }

    /// <summary>Lies in its lair; a lonely one who comes near it seizes and drags there. Whom nobody pulls out on the way, nobody sees again.</summary>
    private static void Lurk(SimContext c, Enemy e, EnemyDef def, Raid raid)
    {
        var w = c.World;
        var lair = def.Lair!;
        if (e.Holding is { } held)
        {
            if (w.GetSettler(held) is not { Health: > 0 } victim) { e.Holding = null; return; }
            e.TargetSettler = held;
            if (LurkerRules.PulledOut(w, victim, lair)) { LurkerRules.LetGo(w, e, "сусіди вирвали з рук болотяника"); return; }
            if (e.Position.DistanceTo(raid.Exit) > ExitDistance) 
            {
                MoveTo(c, e, def, raid.Exit, lair.Drag);
                var behind = e.Position + (e.Position - raid.Exit).Normalized() * Trails;
                victim.Position = w.EnemyNav.IsGround(behind) ? behind : e.Position;
                return;
            }
            (victim.Health, victim.HarmCause, e.Holding) = (0, LurkerRules.Taken, null); // the needs system tells of the death
            e.Leaving |= def.LeavesAfterKill;
            return;
        }

        // Whoever comes to fight it is fought.
        var region = w.EnemyNav.RegionOf(e.Position);
        if (w.Settlers.Where(s => s is { IsSoldier: true, Health: > 0 } && !s.Sheltered && s.Position.DistanceTo(e.Position) <= Math.Max(FightsNear, def.Range) && w.EnemyNav.RegionOf(s.Position) == region)
            .OrderBy(s => s.Position.DistanceTo(e.Position)).ThenBy(s => s.Id.Value).FirstOrDefault() is { } foe)
        {
            e.TargetSettler = foe.Id;
            if (foe.Position.DistanceTo(e.Position) <= def.Range) HitSettler(c, e, def, foe);
            else MoveTo(c, e, def, foe.Position);
            return;
        }

        if (LurkerRules.Prey(w, e, def, raid.Exit) is { } prey)
        {
            e.TargetSettler = prey.Id;
            if (prey.Position.DistanceTo(e.Position) > def.Range) { MoveTo(c, e, def, prey.Position); return; }
            w.AbortPlan(prey);
            e.Holding = prey.Id;
            Sightings.See(w, raid, prey);
            c.Events.Publish(new SettlerSeized(prey.Id, e.Id));
            w.Log("seized", $"{def.Name} тягне в болото: {prey.Name}! Двоє дорослих або солдат поруч його відіб'ють", new EventPlace(prey.Position, Settler: prey.Id, Raid: raid.Id), bad: true, major: true);
            return;
        }
        if (!LurkerRules.Lies(w, e)) MoveTo(c, e, def, raid.Exit);
    }

    private const double FightsNear = 7;
    /// <summary>How far behind it the victim is dragged.</summary>
    private const double Trails = 1.1;
    /// <summary>Seconds the unburied waits for the village to fall asleep.</summary>
    private const double WaitsFor = 45;

    /// <summary>The lair is empty again.</summary>
    private static void LairLeft(SimContext c, Raid raid, int escaped)
    {
        var w = c.World;
        w.Log(raid.EventId, raid.Killed > 0 ? $"{w.Defs.Enemy(raid.Enemy).Name} здоланий, і болото знову тихе" : "Вогники над болотом згасли: там більше нікого немає", new EventPlace(raid.Exit), major: raid.Killed > 0);
        Ended(c, raid, escaped);
    }
}
