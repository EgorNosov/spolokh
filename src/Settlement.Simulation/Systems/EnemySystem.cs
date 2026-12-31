using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Navigation;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Enemy behaviour. Every enemy first fights any settler or soldier within its aggro radius that it
/// can reach (hidden settlers and garrisoned soldiers cannot be reached). Otherwise:
///   raiders walk to the nearest storage with goods, fill their sacks and run back to the map edge;
///   predators hunt the nearest settler they can reach, lonely ones first, and never dare a large company;
///   monsters smash the nearest building;
///   thieves sneak to the nearest storage, fill a sack for long and go; they fight and scare nobody;
///   haunters and lurkers: see EnemySystem.Monsters.
/// Walls and closed gates are not walkable for enemies: when the goal is behind them, they attack the
/// wall or gate that is closest to their way. A raid runs away when its strength falls below the
/// enemy's <c>fleeBelow</c> share or after <c>maxStaySeconds</c>; enemies that reach the edge leave.
/// </summary>
public sealed partial class EnemySystem : ISimulationSystem
{
    private const double RepathSeconds = 1.0;
    private const double ExitDistance = 2.0;

    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.Raids.Count == 0) return;
        var now = c.Tick * c.Dt;

        foreach (var raid in w.Raids.ToList())
        {
            var alive = raid.Members.Select(w.GetEnemy).OfType<Enemy>().ToList();
            if (alive.Count == 0)
            {
                w.Raids.Remove(raid);
                var escaped = raid.InitialCount - raid.Killed - raid.Captured;
                if (w.Defs.Enemy(raid.Enemy).Behavior == EnemyBehavior.Thief) { TheftOver(c, raid); continue; }
                if (w.Defs.Enemy(raid.Enemy).Behavior == EnemyBehavior.Haunter) { Ended(c, raid, escaped); continue; }
                if (w.Defs.Enemy(raid.Enemy).Lair is not null) { LairLeft(c, raid, escaped); continue; }
                if (raid.Unseen) { NightOver(c, raid, escaped); continue; }
                var stolen = raid.Stolen.Count == 0 ? raid.Driven.Count > 0 ? "самої худоби" : "нічого" : string.Join(", ", raid.Stolen.Select(kv => $"{w.Defs.Resource(kv.Key).Name} {kv.Value}"));
                w.Log(raid.EventId, $"Напад відбито: вбито {raid.Killed}{(raid.Captured > 0 ? $", здалося {raid.Captured}" : "")}, втекло {escaped}, вкрадено: {stolen}.{Herded(w, raid)}", bad: raid.Driven.Count > 0);
                Ended(c, raid, escaped);
                continue;
            }
            if (raid.Phase == RaidPhase.Leaving) continue;
            var def = w.Defs.Enemy(raid.Enemy);
            if (def.Behavior == EnemyBehavior.Thief && raid.StartSeconds + (def.MaxStaySeconds > 0 ? def.MaxStaySeconds : w.Defs.Threats.MaxStaySeconds) >= now) continue; // each goes home by itself
            var strength = alive.Sum(e => e.Hp) / (raid.InitialHp > 0 ? raid.InitialHp : raid.InitialCount * w.EnemyMaxHp(alive[0]));
            var looted = def.Loot > 0 && alive.All(e => e.Laden);
            var maxStay = def.MaxStaySeconds > 0 ? def.MaxStaySeconds : w.Defs.Threats.MaxStaySeconds;
            // Those who can lose heart run one by one (С7); beasts and the like go all together.
            if (strength < def.FleeBelow && !MoraleRules.Fears(w, alive[0]) || alive.All(e => e.Leaving) || now - raid.StartSeconds > maxStay || looted)
            {
                raid.Phase = RaidPhase.Leaving;
                foreach (var e in alive) e.Leaving = true;
            }
        }

        foreach (var e in w.Enemies.ToList()) Act(c, e);
    }

    private static void Ended(SimContext c, Raid raid, int escaped)
    {
        VeteranRules.Over(c.World, raid);
        c.Events.Publish(new RaidEnded(raid.Id, raid.Killed, escaped, raid.Stolen, raid.Captured));
    }

    private const string Advice = " Уночі ніхто не вартує: призначте сторожу в дзвіниці.";
    private static bool Guarded(GameWorld w) => w.Settlers.Any(s => WatchRules.Keeps(w, s));

    private static string Herded(GameWorld w, Raid raid) => raid.Driven.Count == 0 ? "" : $" Погнали з собою худобу: {HerdThreats.Heads(w, raid)}.";

    /// <summary>They came and went by night and nobody saw them: only what is missing tells of it.</summary>
    private static void NightOver(SimContext c, Raid raid, int escaped)
    {
        var w = c.World;
        w.Log(raid.EventId, raid.Stolen.Count == 0 && raid.Driven.Count > 0 ? $"Уночі непомічені вороги побували в селі.{Herded(w, raid)}{(Guarded(w) ? "" : Advice)}" : raid.Stolen.Count > 0
            ? $"Уночі непомічені вороги винесли зі складу: {string.Join(", ", raid.Stolen.Select(kv => $"{w.Defs.Resource(kv.Key).Name} {kv.Value}"))}.{Herded(w, raid)}"
            + (Guarded(w) ? "" : Advice)
            : $"Уранці біля хат знайшли сліди: {w.Defs.Enemy(raid.Enemy).Name} ×{raid.InitialCount}.", new EventPlace(raid.Exit), bad: true, major: raid.Stolen.Count + raid.Driven.Count > 0);
        Ended(c, raid, escaped);
    }

    /// <summary>The last thief of a night is caught (what they had went back to the stores) or away.</summary>
    private static void TheftOver(SimContext c, Raid raid)
    {
        var w = c.World;
        var gang = raid.Faction is { } id ? DiplomacyRules.Name(w, id) : "";
        if (raid.Stolen.Count > 0 && raid.Faction is { } robbed && w.Diplomacy.Get(robbed) is { } rich)
            rich.Wealth += raid.Stolen.Sum(kv => kv.Value * (kv.Key == w.Defs.Trade.Currency ? 1 : w.Defs.Resource(kv.Key).Price));
        if (raid.Driven.Count > 0)
            w.Log(LogEntry.Theft, $"{(raid.Unseen ? "Уночі в селі побував злодій, ніхто його не бачив" : "Злодій утік")} ({gang}).{Herded(w, raid)}{(raid.Stolen.Count > 0 ? " Обікрали склад: " + string.Join(", ", raid.Stolen.Select(kv => $"{w.Defs.Resource(kv.Key).Name} {kv.Value}")) + "." : "")}{(raid.Unseen && !Guarded(w) ? Advice : "")}", new EventPlace(raid.Exit), bad: true, major: true);
        else if (raid.Stolen.Count > 0)
            w.Log(LogEntry.Theft, $"{(raid.Unseen ? "Уночі злодій побував у селі, ніхто його не бачив" : "Злодій утік")}. Обікрали склад: {string.Join(", ", raid.Stolen.Select(kv => $"{w.Defs.Resource(kv.Key).Name} {kv.Value}"))} ({gang}).{(raid.Unseen && !Guarded(w) ? Advice : "")}", new EventPlace(raid.Exit), bad: true, major: true);
        else if (raid.Killed + raid.Captured > 0)
        {
            if (raid.Faction is { } f && w.Diplomacy.Get(f) is { } faction) FactionLore.Remember(w, faction, Diplomacy.DeedKind.ThievesCaught, 0);
            w.Log(LogEntry.Theft, $"Злодія спіймано, крадене повернуто ({gang}).", major: true);
        }
        else if (raid.Unseen) w.Log(LogEntry.Theft, $"Уранці біля складу знайшли чужі сліди ({gang}).");
        else w.Log(LogEntry.Theft, $"Злодій пішов ні з чим ({gang}).");
        Ended(c, raid, raid.InitialCount - raid.Killed - raid.Captured);
    }

    private static void Act(SimContext c, Enemy e)
    {
        var w = c.World;
        var def = w.Defs.Enemy(e.DefId);
        var raid = w.Raids.FirstOrDefault(r => r.Id == e.Raid);
        e.PreviousPosition = e.Position;
        e.Cooldown = Math.Max(0, e.Cooldown - c.Dt);
        e.TargetSettler = null;
        e.TargetBuilding = null;
        e.TargetAnimal = null;

        if (def.Behavior == EnemyBehavior.Haunter && raid is not null) { Haunt(c, e, def, raid); return; }
        if (e.Leaving) LurkerRules.LetGo(w, e);
        if (e.Leaving || raid is null)
        {
            var exit = raid?.Exit ?? e.Position;
            if (e.Position.DistanceTo(exit) <= ExitDistance || raid is null)
            {
                if (raid is not null && e.LootResource is { } res)
                    raid.Stolen[res] = raid.Stolen.GetValueOrDefault(res) + e.LootAmount;
                if (raid is not null && e.Driving is { } taken && w.Livestock.Animals.GetValueOrDefault(taken) is { } gone)
                {
                    raid.Driven[gone.Kind] = raid.Driven.GetValueOrDefault(gone.Kind) + 1;
                    if (raid.Faction is { } owner && w.Diplomacy.Get(owner) is { } keeps) keeps.Cattle[gone.Kind] = keeps.Cattle.GetValueOrDefault(gone.Kind) + 1;
                    HerdGoods.Lose(w, gone, leavesHide: false);
                    c.Events.Publish(new Livestock.AnimalLost(gone, Livestock.AnimalLost.Stolen));
                }
                w.RemoveEnemy(e.Id);
                c.Events.Publish(new EnemyRemoved(e.Id));
                return;
            }
            MoveTo(c, e, def, exit);
            return;
        }

        if (def.Behavior == EnemyBehavior.Lurker) { Lurk(c, e, def, raid); return; }

        // A duel: the leaders go for each other, the rest stand and watch (С7, К2).
        if (raid.Duel is { Going: true })
        {
            if (DuelRules.FoeOf(w, e) is not { } champion) return;
            e.TargetSettler = champion.Id;
            if (champion.Position.DistanceTo(e.Position) <= TroopRules.Reach(w, def)) HitSettler(c, e, def, champion);
            else MoveTo(c, e, def, champion.Position);
            return;
        }

        // 1. Fight whoever is close.
        var region = w.EnemyNav.RegionOf(e.Position);
        var sight = w.InSight(def.AggroRadius); // fog hides people from them too
        var hunts = def.Behavior == EnemyBehavior.Predator;
        var shoots = TroopRules.Shoots(w, def); // over a wall as well
        // Predators hunt anyone they can reach, however far, but shun company. Raiders came for booty: they let those who run go (С7).
        var victim = def.Behavior == EnemyBehavior.Thief ? null : hunts
            ? AlarmRules.Prey(w, w.Settlers.Where(s => !EmbassyRules.LetsPass(w, e, s) && !s.Sheltered && w.EnemyNav.RegionOf(s.Position) == region), e.Position)
            : w.Settlers.Where(s => !EmbassyRules.LetsPass(w, e, s) && !s.Sheltered && s.Position.DistanceTo(e.Position) <= (s.Soldier is { Broken: true } ? w.InSight(def.Range) : sight)
                && (w.EnemyNav.RegionOf(s.Position) == region || shoots && s.Position.DistanceTo(e.Position) <= w.InSight(def.Range)))
            .OrderBy(s => FamilyRules.IsChild(w, s)) // children are never the first they go for (С3)
            .ThenBy(s => s.Position.DistanceTo(e.Position)).ThenBy(s => s.Id.Value)
            .FirstOrDefault();
        // A beast rather takes an animal than a man, unless he is much nearer.
        if (hunts && HerdThreats.Prey(w, e, def, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay) is { } prey && (victim is null || prey.Position.DistanceTo(e.Position) < 2 * victim.Position.DistanceTo(e.Position)))
        {
            e.TargetAnimal = prey.Id;
            e.Stealing = 0;
            if (prey.Position.DistanceTo(e.Position) <= def.Range + 0.3) HitAnimal(c, e, def, raid, prey);
            else MoveTo(c, e, def, prey.Position);
            return;
        }
        // Everybody out there keeps together: the beast prowls and waits for a lonely one.
        if (victim is null && hunts && w.Settlers.Any(s => !EmbassyRules.LetsPass(w, e, s) && !s.Sheltered && w.EnemyNav.RegionOf(s.Position) == region))
        {
            e.Stealing = 0;
            return;
        }
        if (victim is not null)
        {
            e.TargetSettler = victim.Id;
            e.Stealing = 0;
            if (victim.Position.DistanceTo(e.Position) <= w.InSight(def.Range)) HitSettler(c, e, def, victim);
            else MoveTo(c, e, def, victim.Position);
            return;
        }
        var reach = TroopRules.Reach(w, def);
        if (def.Torch > 0 && !e.Torched && SetFire(c, e, def, reach)) return;

        // 2. Raiders loot, monsters smash.
        Building? goal = def.Behavior switch
        {
            EnemyBehavior.Raider or EnemyBehavior.Thief => w.Storages()
                .Where(x => x.Storage.Total > 0)
                .Select(x => x.Building)
                .OrderBy(b => b.Position.DistanceTo(e.Position)).ThenBy(b => b.Id.Value)
                .FirstOrDefault(),
            EnemyBehavior.Monster => w.Buildings
                .Where(b => !w.Defs.Building(b.DefId).Walkable)
                .OrderBy(b => b.Position.DistanceTo(e.Position)).ThenBy(b => b.Id.Value)
                .FirstOrDefault(),
            _ => null,
        };
        // Cattle on the way are as good as a full sack.
        if (def.Drives.Count > 0 && HerdThreats.Booty(w, e, def, raid) is { } beast && (goal is null || beast.Position.DistanceTo(e.Position) < w.Defs.Livestock.Driving.Nearer * goal.Position.DistanceTo(e.Position)))
        {
            e.TargetAnimal = beast.Id;
            if (beast.Position.DistanceTo(e.Position) > reach + 0.5) { e.Stealing = 0; MoveTo(c, e, def, beast.Position); return; }
            e.Stealing += c.Dt;
            if (e.Stealing < (def.StealTime > 0 ? def.StealTime : w.Defs.Threats.StealTime)) return;
            (e.Driving, e.Leaving, beast.DrivenBy, beast.Path) = (beast.Id, true, e.Id, null);
            return;
        }
        if (goal is null)
        {
            // Beasts prowl about the sleeping houses till dawn.
            if (hunts && w.Night && raid.Unseen && w.Buildings.Where(b => w.GetState(b.Id)!.Residents.Count > 0).OrderBy(b => b.Position.DistanceTo(e.Position)).ThenBy(b => b.Id.Value).FirstOrDefault() is { } house)
            {
                if (house.Position.DistanceTo(e.Position) > WatchRules.Settings(w).Prowl && w.EnemyApproach(house.Id, e.Position) is { } near) MoveTo(c, e, def, near);
                return;
            }
            // Nothing to do here (predator with nobody to hunt, raider with nothing to steal).
            e.Leaving = true;
            return;
        }

        var target = goal;
        if (w.EnemyApproach(goal.Id, e.Position) is null)
        {
            if (def.Behavior == EnemyBehavior.Thief) { e.Leaving = true; return; } // no way in: walls are good against thieves
            // Behind walls: break through the barrier that is closest to the way.
            target = w.Buildings
                .Where(b => w.Defs.Building(b.DefId) is { Wall: true } or { Gate: true } && w.EnemyApproach(b.Id, e.Position) is not null)
                .OrderBy(b => b.Position.DistanceTo(e.Position) + b.Position.DistanceTo(goal.Position)).ThenBy(b => b.Id.Value)
                .FirstOrDefault();
            if (target is null) { e.Leaving = true; return; }
        }
        e.TargetBuilding = target.Id;

        if (w.DistanceToBuilding(target, e.Position) > reach + 0.5)
        {
            e.Stealing = 0;
            if (w.EnemyApproach(target.Id, e.Position) is { } approach)
            {
                var from = e.Position;
                MoveTo(c, e, def, approach);
                // A slow monster stays among the houses as long as its data says: the way there is not counted,
                // or it would turn back halfway (a stuck one still leaves in time).
                if (def.Behavior == EnemyBehavior.Monster && e.Position != from && w.DistanceToBuilding(target, from) > def.AggroRadius)
                    raid.StartSeconds += c.Dt;
            }
            return;
        }

        if (target == goal && def.Behavior is EnemyBehavior.Raider or EnemyBehavior.Thief) Steal(c, e, def, goal);
        else HitBuilding(c, e, def, target);
    }

    /// <summary>One with a torch goes for the nearest house that burns and sets it on fire, once (Д2). False = nothing to burn: it robs like the rest.</summary>
    private static bool SetFire(SimContext c, Enemy e, EnemyDef def, double reach)
    {
        var w = c.World;
        if (w.Buildings.Where(b => w.Defs.Building(b.DefId) is { Flammable: true, Walkable: false, Wall: false, Gate: false } && !w.GetState(b.Id)!.Burning)
            .OrderBy(b => b.Position.DistanceTo(e.Position)).ThenBy(b => b.Id.Value).FirstOrDefault(b => w.EnemyApproach(b.Id, e.Position) is not null) is not { } house) return false;
        e.TargetBuilding = house.Id;
        if (w.DistanceToBuilding(house, e.Position) > reach + 0.5)
        {
            e.Stealing = 0;
            MoveTo(c, e, def, w.EnemyApproach(house.Id, e.Position)!.Value);
            return true;
        }
        e.Stealing += c.Dt;
        if (e.Stealing < def.Torch) return true;
        (e.Stealing, e.Torched) = (0, true);
        if (!w.Ignite(house.Id)) return true;
        if (w.GetState(house.Id) is { FireUnseen: true }) return true;
        w.Log(LogEntry.Battle, $"{def.Name} підпалив будівлю: {w.Defs.Building(house.DefId).Name}!", new EventPlace(house.Position, Building: house.Id), bad: true);
        c.Events.Publish(new FireStarted(house.Id));
        return true;
    }

    private static void HitSettler(SimContext c, Enemy e, EnemyDef def, Settler victim)
    {
        if (e.Cooldown > 0) return;
        var w = c.World;
        e.Cooldown = def.Cooldown;
        Noise(w, e);
        GearRules.Struck(w, victim);
        if (TroopRules.Shoots(w, def)) ArrowRules.Shoot(w, c.Events, e.Position, victim.Position, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
        if (victim.IsSoldier) w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.Fighters.Add(victim.Id.Value);
        var attack = w.EnemyAttack(e) * DuelRules.Attack(w, e);
        var defense = w.DefenseOf(victim);
        var damage = Combat.Damage(attack, defense, w.CoverAt(victim.Position), w.Defs.Military.MinDamage) * FighterRules.PastShields(w, e, def, victim) * (WarlordRules.Over(w, victim)?.Harm ?? 1);
        if (DuelRules.FoeOf(w, e) is not null) damage = DuelRules.Spare(damage, victim.Health * w.MaxHpOf(victim));
        if (w.HurtSettler(victim, damage, def.Id))
            c.Events.Publish(new SettlerWounded(victim.Id, def.Id));
        if (victim.Health <= 0)
        {
            // Dead (the needs system removes it); a predator has had enough and goes.
            if (def.LeavesAfterKill) e.Leaving = true;
            return;
        }
        // A civilian strikes back with whatever is at hand (soldiers fight in the military system).
        if (victim.Soldier is null && w.Defs.Military.CivilianAttack > 0 && victim.Position.DistanceTo(e.Position) <= w.Defs.Military.MeleeRange)
        {
            if (w.HurtEnemy(e, Combat.Damage(w.AttackOf(victim), w.EnemyDefense(e), w.CoverAt(e.Position), w.Defs.Military.MinDamage))) EnemyDeaths.Kill(c, e, victim);
        }
    }

    /// <summary>Tears an animal; the pack goes when it has had its fill. The cries of the herd give it away.</summary>
    private static void HitAnimal(SimContext c, Enemy e, EnemyDef def, Raid raid, Livestock.Animal prey)
    {
        if (e.Cooldown > 0) return;
        var w = c.World;
        e.Cooldown = def.Cooldown;
        Noise(w, e);
        var kind = HerdRules.Def(w, prey);
        var size = HerdRules.Size(w, prey, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
        prey.Health -= Combat.Damage(w.EnemyAttack(e), 0, 1, w.Defs.Military.MinDamage) / (kind.Hp * size);
        if (prey.Health > 0) return;
        HerdGoods.Lose(w, prey, leavesHide: false);
        c.Events.Publish(new Livestock.AnimalLost(prey, Livestock.AnimalLost.Beasts));
        raid.Fed += kind.Meat * size;
        var pack = raid.Members.Select(w.GetEnemy).OfType<Enemy>().ToList();
        if (raid.Fed < w.Defs.Livestock.Beasts.Fill * pack.Count) return;
        raid.Phase = RaidPhase.Leaving;
        foreach (var one in pack) one.Leaving = true;
    }

    /// <summary>A fight or the crash of a wall gives them away.</summary>
    private static void Noise(GameWorld w, Enemy e)
    {
        if (w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { Unseen: true } raid) Sightings.See(w, raid, null);
    }

    private static void HitBuilding(SimContext c, Enemy e, EnemyDef def, Building b)
    {
        if (e.Cooldown > 0) return;
        var w = c.World;
        e.Cooldown = def.Cooldown;
        Noise(w, e);
        var damage = Combat.Damage(w.EnemyAttack(e) * def.BuildingDamage, 0, 1, w.Defs.Military.MinDamage);
        if (!w.DamageBuilding(b.Id, damage)) return;
        var ruin = w.WreckBuilding(b.Id, def.Id);
        c.Events.Publish(new BuildingDestroyed(b.Id, b.DefId, def.Id));
        c.Events.Publish(new BuildingRemoved(b.Id));
        if (ruin is not null) c.Events.Publish(new RuinAppeared(b.Id)); // a wrecked wall is a breach now
    }

    private static void Steal(SimContext c, Enemy e, EnemyDef def, Building storage)
    {
        var w = c.World;
        e.Stealing += c.Dt;
        if (e.Stealing < (def.StealTime > 0 ? def.StealTime : w.Defs.Threats.StealTime)) return;
        var stock = w.GetState(storage.Id)!.Storage!;
        // The resource the storage holds most of (ties: definition order).
        var best = w.Defs.Resources
            .Select(r => (r.Id, Amount: stock.Available(r.Id)))
            .Where(x => x.Amount > 0)
            .OrderByDescending(x => x.Amount)
            .FirstOrDefault();
        if (best.Id is null) { e.Stealing = 0; return; }
        var taken = stock.TakeUnreserved(best.Id, def.Behavior == EnemyBehavior.Thief ? Math.Min(def.Loot, (int)Math.Ceiling(best.Amount * w.Defs.Diplomacy.Deals.TheftShare)) : def.Loot);
        e.LootResource = best.Id;
        e.LootAmount = taken;
        e.Leaving = true;
    }

    private static void MoveTo(SimContext c, Enemy e, EnemyDef def, Vec2 goal, double pace = 1)
    {
        var w = c.World;
        e.RepathTimer -= c.Dt;
        if (e.Path is null || e.RepathTimer <= 0 || goal.DistanceTo(e.PathGoal) > 2)
        {
            e.Path = Pathfinder.FindPath(w.EnemyNav, e.Position, goal);
            e.PathIndex = 0;
            e.PathGoal = goal;
            e.RepathTimer = RepathSeconds;
            if (e.Path is null) return;
        }
        var budget = w.Defs.Population.WalkSpeed * w.EnemySpeed(e) * pace * w.WalkSpeedFactor * (e.Driving is null ? 1 : w.Defs.Livestock.Driving.Speed) * c.Dt;
        (e.Position, e.PathIndex) = Walker.Walk(w.EnemyNav, e.Position, e.Path, e.PathIndex, budget);
    }
}
