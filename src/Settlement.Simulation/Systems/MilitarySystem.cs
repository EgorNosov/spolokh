using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Soldiers and towers. A soldier is "on duty" while its squad has an order or an enemy is within
/// its aggro radius; then this system moves it and makes it fight, otherwise it lives like any
/// settler (<see cref="SettlerSystem"/> skips soldiers on duty). Orders:
///   Move — walk to the point ignoring enemies, then Guard it;
///   Guard — fight enemies near the post (within the guard radius), then return to it;
///   Attack — chase one enemy; when it is gone, Guard where the squad stands;
///   Hold — stand still, hit only enemies within weapon range;
///   Retreat — go to the barracks without fighting, then no order;
///   Garrison — enter a tower; towers shoot the nearest enemy in range, damage per soldier inside.
/// Who has lost heart (<see cref="MoraleSystem"/>) heeds no order and runs to the barracks and hides there until calm.
/// Squad members take places in a ring around the order point.
/// </summary>
public sealed class MilitarySystem : ISimulationSystem
{
    private const double RepathSeconds = 1.0;
    private const double ArriveDistance = 1.0;
    private const double SlotSpacing = 1.6;

    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        foreach (var squad in w.Squads.Values)
        {
            for (var i = 0; i < squad.Members.Count; i++)
                if (w.GetSettler(squad.Members[i]) is { Soldier: not null } s)
                    Act(c, s, squad, i, s.Embassy is null ? squad.Order : OnTheRoad);
            // A squad with nothing left to do drops its order (Move becomes Guard on arrival elsewhere).
            if (squad.Order.Kind == OrderKind.Attack && (squad.Order.Enemy is not { } id || w.GetEnemy(id) is null))
                squad.Order = new SquadOrder(OrderKind.Guard) { Point = Centre(w, squad) };
        }
        Towers(c);
    }

    /// <summary>Runs to the barracks and hides inside until calm; whoever is caught with nowhere to run defends themselves.</summary>
    private static void Run(SimContext c, Settler s, UnitDef unit, Squad squad, int slot)
    {
        var w = c.World;
        var soldier = s.Soldier!;
        if (!soldier.OnDuty) w.AbortPlan(s);
        soldier.OnDuty = true;
        s.PreviousPosition = s.Position;
        soldier.Target = null;
        var door = w.AccessPoint(squad.Home);
        var spot = door ?? Slot(w, w.Map.StartPosition, slot, unit.Mount);
        s.Activity = SettlerActivity.Fleeing;
        s.Hiding = door is not null && s.Position.DistanceTo(spot) <= ArriveDistance;
        if (s.Hiding) return;
        var from = s.Position;
        MoveTo(c, s, unit, spot, w.Defs.Military.Morale.RunSpeed);
        if (s.Position != from || w.Enemies.Where(e => e.Position.DistanceTo(s.Position) <= Math.Min(unit.Range, w.Defs.Military.MeleeRange))
                .OrderBy(e => e.Position.DistanceTo(s.Position)).ThenBy(e => e.Id).FirstOrDefault() is not { } foe) return;
        s.Activity = SettlerActivity.Fighting;
        soldier.Target = foe.Id;
        Hit(c, s, unit, foe);
    }

    /// <summary>Whoever leaves on a campaign walks by itself and heeds no order, but strikes at an enemy it meets.</summary>
    private static readonly SquadOrder OnTheRoad = new(OrderKind.None);

    private static Vec2 Centre(GameWorld w, Squad squad)
    {
        var members = squad.Members.Select(w.GetSettler).OfType<Settler>().ToList();
        if (members.Count == 0) return Vec2.Zero;
        return new Vec2(members.Average(s => s.Position.X), members.Average(s => s.Position.Y));
    }

    private static void Act(SimContext c, Settler s, Squad squad, int slot, SquadOrder order)
    {
        var w = c.World;
        var soldier = s.Soldier!;
        var unit = w.Defs.Unit(soldier.Unit);
        soldier.Cooldown = Math.Max(0, soldier.Cooldown - c.Dt);
        var rested = soldier.Resting;
        soldier.Resting = false;

        if (soldier.GarrisonedIn is { } tower)
        {
            // Inside a tower until the squad gets another order.
            if (order.Kind == OrderKind.Garrison && order.Building == tower && w.GetBuilding(tower) is not null)
            {
                soldier.OnDuty = true;
                s.Activity = SettlerActivity.Garrisoned;
                soldier.Resting = TakesTurn(w, s, squad, rested);
                return;
            }
            LeaveTower(w, s);
        }

        if (soldier.Broken) { Run(c, s, unit, squad, slot); return; }

        var duel = DuelRules.FoeOf(w, s);
        var target = duel ?? ChooseTarget(w, s, unit, order);
        var onDuty = order.Kind != OrderKind.None || target is not null;
        if (!onDuty)
        {
            soldier.OnDuty = false;
            soldier.Target = null;
            return;
        }
        if (!soldier.OnDuty)
        {
            // Taking over from the settler system: drop whatever the settler was doing.
            w.AbortPlan(s);
            soldier.OnDuty = true;
        }
        s.PreviousPosition = s.Position;
        soldier.Target = target?.Id;

        if (target is not null)
        {
            s.Activity = SettlerActivity.Fighting;
            // A duel is fought hand to hand, whatever the weapon.
            if (target.Position.DistanceTo(s.Position) <= (duel is null ? w.InSight(unit.Range) : w.Defs.Military.MeleeRange)) Hit(c, s, unit, target);
            else if (duel is not null || order.Kind != OrderKind.Hold) MoveTo(c, s, unit, target.Position);
            return;
        }

        switch (order.Kind)
        {
            case OrderKind.Hold:
                soldier.Resting = TakesTurn(w, s, squad, rested);
                s.Activity = soldier.Resting ? SettlerActivity.SleepingRough : SettlerActivity.Waiting;
                break;
            case OrderKind.Move:
            case OrderKind.Guard:
            {
                var spot = Slot(w, order.Point, slot, unit.Mount);
                if (s.Position.DistanceTo(spot) > ArriveDistance)
                {
                    s.Activity = SettlerActivity.Marching;
                    MoveTo(c, s, unit, spot);
                }
                else
                {
                    soldier.Resting = order.Kind == OrderKind.Guard && TakesTurn(w, s, squad, rested);
                    s.Activity = soldier.Resting ? SettlerActivity.SleepingRough : SettlerActivity.Waiting;
                }
                if (order.Kind == OrderKind.Move && Arrived(w, squad)) squad.Order = order with { Kind = OrderKind.Guard };
                break;
            }
            case OrderKind.Retreat:
            {
                var home = w.AccessPoint(squad.Home) ?? order.Point;
                var spot = Slot(w, home, slot, unit.Mount);
                if (s.Position.DistanceTo(spot) > ArriveDistance) { s.Activity = SettlerActivity.Marching; MoveTo(c, s, unit, spot); }
                else if (Arrived(w, squad)) squad.Order = SquadOrder.None;
                break;
            }
            case OrderKind.Garrison when order.Building is { } towerId && w.GetBuilding(towerId) is { } towerBuilding:
            {
                var state = w.GetState(towerId)!;
                var def = w.Defs.Building(towerBuilding.DefId);
                if (def.Defense is null || !w.IsComplete(towerId) || state.Garrison.Count >= def.Defense.Garrison)
                {
                    // No room (or no tower): guard the tower instead.
                    var spot = Slot(w, w.AccessPoint(towerId) ?? towerBuilding.Position, slot, unit.Mount);
                    if (s.Position.DistanceTo(spot) > ArriveDistance) MoveTo(c, s, unit, spot);
                    s.Activity = SettlerActivity.Waiting;
                    break;
                }
                var door = w.AccessPoint(towerId) ?? towerBuilding.Position;
                if (s.Position.DistanceTo(door) > w.Defs.Population.InteractDistance)
                {
                    s.Activity = SettlerActivity.Marching;
                    MoveTo(c, s, unit, door);
                    break;
                }
                state.Garrison.Add(s.Id);
                soldier.GarrisonedIn = towerId;
                s.Position = s.PreviousPosition = towerBuilding.Position;
                s.Activity = SettlerActivity.Garrisoned;
                break;
            }
            default:
                squad.Order = SquadOrder.None;
                break;
        }
    }

    /// <summary>
    /// At the post they sleep by turns, no more than half of a squad at once and mostly by day. An enemy in sight wakes
    /// them all; somebody who is alone sleeps too, and then nobody keeps the post.
    /// </summary>
    private static bool TakesTurn(GameWorld w, Settler s, Squad squad, bool resting)
    {
        var rules = SleepRules.Settings(w);
        if (!rules.Enabled || w.EnemyCount > 0 && w.Enemies.Any(e => !WatchRules.IsUnseen(w, e) && e.Position.DistanceTo(s.Position) <= WatchRules.Settings(w).Bell)) return false;
        if (resting) return s.Rest < 0.98;
        if (s.Rest >= (w.Night ? rules.PostTiredNight : rules.PostTired)) return false;
        return squad.Members.Count(id => w.GetSettler(id) is { Soldier.Resting: true }) < Math.Max(1, squad.Members.Count / 2);
    }

    /// <summary>All members (still alive and not in a tower) stand near their places.</summary>
    private static bool Arrived(GameWorld w, Squad squad)
    {
        var point = squad.Order.Kind == OrderKind.Retreat ? w.AccessPoint(squad.Home) ?? squad.Order.Point : squad.Order.Point;
        for (var i = 0; i < squad.Members.Count; i++)
            if (w.GetSettler(squad.Members[i]) is { Soldier: { GarrisonedIn: null, Broken: false } } s && s.Position.DistanceTo(Slot(w, point, i, w.Defs.Unit(s.Soldier!.Unit).Mount)) > ArriveDistance * 2)
                return false;
        return true;
    }

    /// <summary>Place of the member in a ring around the point, nudged onto walkable ground.</summary>
    private static Vec2 Slot(GameWorld w, Vec2 point, int index, bool mounted)
    {
        if (index == 0) return point;
        var ring = 1 + (index - 1) / 6;
        var angle = (index - 1) % 6 * Math.PI / 3 + ring * 0.5;
        var p = point + new Vec2(Math.Cos(angle), Math.Sin(angle)) * (SlotSpacing * (mounted ? 1.7 : 1) * ring);
        return w.Map.InWorldBounds(p) && w.Nav.IsGround(p) ? p : point;
    }

    private static Enemy? ChooseTarget(GameWorld w, Settler s, UnitDef unit, SquadOrder order)
    {
        switch (order.Kind)
        {
            case OrderKind.Retreat:
            case OrderKind.Move:
            case OrderKind.Garrison:
                return null;
            case OrderKind.Attack:
                return order.Enemy is { } id && w.GetEnemy(id) is { } foe && !DuelRules.IsTruce(w, foe) ? foe : null;
        }
        var reach = w.InSight(order.Kind == OrderKind.Hold ? unit.Range : w.Defs.Military.AggroRadius);
        var region = w.Nav.RegionOf(s.Position);
        return w.Enemies
            .Where(e => !WatchRules.IsUnseen(w, e) && !DuelRules.IsTruce(w, e))
            .Where(e => e.Position.DistanceTo(s.Position) is var d && (d <= reach || order.Kind != OrderKind.Hold && d <= w.Defs.Enemy(e.DefId).NoticedFrom))
            .Where(e => order.Kind != OrderKind.Guard || e.Position.DistanceTo(order.Point) <= Math.Max(w.Defs.Military.GuardRadius, w.Defs.Enemy(e.DefId).NoticedFrom))
            // Archers shoot over obstacles; others must be able to walk there.
            .Where(e => unit.Range > w.Defs.Military.MeleeRange || w.Nav.RegionOf(e.Position) == region)
            .OrderBy(e => e.Position.DistanceTo(s.Position)).ThenBy(e => e.Id)
            .FirstOrDefault();
    }

    private static void Hit(SimContext c, Settler s, UnitDef unit, Enemy target)
    {
        var soldier = s.Soldier!;
        if (soldier.Cooldown > 0) return;
        var w = c.World;
        if (target.Leaving && CaptiveRules.Yields(w, target)) return; // he throws down his weapon: nobody strikes him (С7, К3)
        soldier.Cooldown = unit.Cooldown;
        if (unit.Range > w.Defs.Military.MeleeRange) ArrowRules.Shoot(w, c.Events, s.Position, target.Position, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
        var damage = Combat.Damage(FighterRules.Attack(w, s, w.Defs.Enemy(target.DefId)), w.EnemyDefense(target), w.CoverAt(target.Position), w.Defs.Military.MinDamage);
        GearRules.Strikes(w, s);
        w.Raids.FirstOrDefault(r => r.Id == target.Raid)?.Fighters.Add(s.Id.Value);
        if (DuelRules.FoeOf(w, s) == target) damage = DuelRules.Spare(damage, target.Hp);
        if (w.HurtEnemy(target, damage)) EnemyDeaths.Kill(c, target, s);
    }

    private static void Towers(SimContext c)
    {
        var w = c.World;
        if (w.EnemyCount == 0) return;
        var visibility = w.Visibility;
        foreach (var b in w.Buildings)
        {
            if (w.Defs.Building(b.DefId).Defense is not { } defense) continue;
            var state = w.GetState(b.Id)!;
            state.DefenseCooldown = Math.Max(0, state.DefenseCooldown - c.Dt);
            if (state.Garrison.Count == 0 || state.DefenseCooldown > 0 || !w.IsComplete(b.Id)) continue;
            var target = w.Enemies
                .Where(e => !WatchRules.IsUnseen(w, e) && !DuelRules.IsTruce(w, e) && e.Position.DistanceTo(b.Position) <= defense.Range * visibility)
                .OrderBy(e => e.Position.DistanceTo(b.Position)).ThenBy(e => e.Id)
                .FirstOrDefault();
            if (target is null) continue;
            state.DefenseCooldown = defense.Cooldown;
            ArrowRules.Shoot(w, c.Events, b.Position, target.Position, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
            if (w.HurtEnemy(target, Combat.Damage(defense.Damage * state.Garrison.Count, w.EnemyDefense(target), w.CoverAt(target.Position), w.Defs.Military.MinDamage))) EnemyDeaths.Kill(c, target);
        }
    }

    private static void LeaveTower(GameWorld w, Settler s)
    {
        var tower = s.Soldier!.GarrisonedIn!.Value;
        w.GetState(tower)?.Garrison.Remove(s.Id);
        s.Soldier.GarrisonedIn = null;
        s.Position = s.PreviousPosition = w.AccessPoint(tower) ?? s.Position;
    }

    private static void MoveTo(SimContext c, Settler s, UnitDef unit, Vec2 goal, double haste = 1)
    {
        var w = c.World;
        var soldier = s.Soldier!;
        soldier.RepathTimer -= c.Dt;
        if (s.Path is null || soldier.RepathTimer <= 0 || goal.DistanceTo(soldier.PathGoal) > 2)
        {
            s.Path = Pathfinder.FindPath(w.Nav, s.Position, goal);
            s.PathIndex = 0;
            soldier.PathGoal = goal;
            soldier.RepathTimer = RepathSeconds;
            if (s.Path is null) return;
        }
        var race = w.Defs.Race(s.RaceId);
        var budget = w.Defs.Population.WalkSpeed * race.SpeedMultiplier * (unit.Mount && !soldier.Mounted ? 1 : unit.Speed) * haste * (FighterRules.WallOf(w, s)?.Speed ?? 1) * w.WalkSpeedFactor * WoundRules.WalkSpeed(w, s) * c.Dt;
        (s.Position, s.PathIndex) = Walker.Walk(w.Nav, s.Position, s.Path, s.PathIndex, budget);
    }
}
