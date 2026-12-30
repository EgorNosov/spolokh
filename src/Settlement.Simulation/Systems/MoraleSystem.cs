using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// The spirit of fighters over time (stage С7, К1): it sinks before stronger enemies and returns in peace. Who breaks runs
/// (<see cref="MilitarySystem"/> moves soldiers to the barracks, <see cref="EnemySystem"/> enemies off the map) and drags others along.
/// Blows and deaths take spirit where they happen (<see cref="MoraleRules"/>).
/// </summary>
public sealed class MoraleSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (!MoraleRules.Enabled(w) || w.Squads.Count == 0 && w.EnemyCount == 0) return;
        var rules = MoraleRules.Settings(w);
        var seconds = c.Dt * Interval;
        var days = seconds / w.Defs.Calendar.SecondsPerDay;

        foreach (var squad in w.Squads.Values.ToList())
        {
            foreach (var id in squad.Members.ToList())
            {
                if (w.GetSettler(id) is not { Soldier: { } soldier, Embassy: null, Health: > 0 } s) continue;
                var threatened = soldier.GarrisonedIn is null && MoraleRules.Foes(w, s.Position).Any();
                if (threatened) { if (!soldier.Broken) MoraleRules.Scare(w, s, rules.Outnumbered * MoraleRules.Odds(w, s.Position) * seconds); }
                else
                {
                    var most = MoraleRules.Ceiling(w, s);
                    var step = rules.CalmPerDay * days;
                    soldier.Spirit = soldier.Spirit < most ? Math.Min(most, soldier.Spirit + step) : Math.Max(most, soldier.Spirit - step);
                }
                if (!soldier.Broken && threatened && DuelRules.FoeOf(w, s) is null && soldier.Spirit < rules.BreaksBelow)
                {
                    var led = MoraleRules.Commander(w, squad)?.Id == id;
                    (soldier.Broken, soldier.Target, s.Path) = (true, null, null);
                    MoraleRules.Lost(w, s, rules.Fled, led);
                    c.Events.Publish(new SoldierBroke(id, squad.Id));
                }
                else if (soldier.Broken && !threatened && MoraleRules.IsCalm(w, s))
                {
                    (soldier.Broken, s.Hiding) = (false, false);
                    c.Events.Publish(new SoldierRallied(id, squad.Id));
                }
            }
            // The whole squad is told of once, not each of them.
            var members = squad.Members.Select(w.GetSettler).OfType<Settler>().ToList();
            var broken = members.Count(s => s.Soldier!.Broken);
            if (!squad.Routed && broken > 0 && broken * 2 >= members.Count) { squad.Routed = true; c.Events.Publish(new SquadRouted(squad.Id, true)); }
            else if (squad.Routed && broken == 0) { squad.Routed = false; if (members.Count > 0) c.Events.Publish(new SquadRouted(squad.Id, false)); }
        }

        foreach (var e in w.Enemies.Where(e => !e.Leaving && MoraleRules.Fears(w, e) && !DuelRules.IsTruce(w, e)).ToList())
        {
            if (e.Leaving) continue;
            if (MoraleRules.Standing(w, e.Position).Any()) MoraleRules.Scare(w, e, rules.Outnumbered * MoraleRules.Odds(w, e.Position, forEnemy: true) * seconds);
            else if (e.Hp > w.EnemyMaxHp(e) / 2) e.Spirit = Math.Min(1, e.Spirit + rules.CalmPerDay * days);
            if (e.Spirit >= rules.BreaksBelow) continue;
            (e.Leaving, e.Path) = (true, null);
            MoraleRules.Lost(w, e, w.Raids.FirstOrDefault(r => r.Id == e.Raid), rules.Fled);
            c.Events.Publish(new EnemyBroke(e.Id, e.Raid));
        }
    }
}
