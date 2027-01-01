using Settlement.Core.Randomness;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// The leader of a band calls the commander of the nearest squad out (stage С7, К2). The player answers
/// (<see cref="Commands.AnswerDuelCommand"/>); silence is a refusal. The two fight by the usual rules (<see cref="MilitarySystem"/>,
/// <see cref="EnemySystem"/>) while the others stand; whoever is badly hurt yields and is let go. The outcome is felt by both sides.
/// </summary>
public sealed class DuelSystem : ISimulationSystem
{
    public int Interval => 1;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.Raids.Count == 0 || !DuelRules.Settings(w).Enabled) return;
        foreach (var raid in w.Raids)
        {
            if (raid.Duel is null) Offer(c, raid);
            else if (raid.Duel.Going) Go(c, raid, raid.Duel);
        }
    }

    private static void Offer(SimContext c, Raid raid)
    {
        var w = c.World;
        var rules = DuelRules.Settings(w);
        if (raid.DuelAsked || raid.Unseen || raid.Phase != RaidPhase.Attacking || raid.InitialCount < rules.BandFrom || raid.Members.Count == 0) return;
        if (w.GetEnemy(raid.Members[0]) is not { Leaving: false, Laden: false } chief || !MoraleRules.Fears(w, chief) || DuelRules.Now(w) is not null) return;
        var called = w.Squads.Values.Where(q => !q.Levy && q.Members.Count > 1).Select(q => (Squad: q, Leader: MoraleRules.Commander(w, q)))
            .Where(x => x.Leader is not null && DuelRules.MayFight(w, x.Leader) && x.Leader.Position.DistanceTo(chief.Position) <= rules.Within
                && w.Nav.RegionOf(x.Leader.Position) == w.Nav.RegionOf(chief.Position))
            .OrderBy(x => x.Leader!.Position.DistanceTo(chief.Position)).ThenBy(x => x.Squad.Id).FirstOrDefault();
        if (called.Leader is null) return;
        raid.DuelAsked = true; // once a raid, whether the leader is of that sort or not
        var rng = new DeterministicRng(w.Seed ^ (0xD6E8FEB86659FD93UL * (ulong)(raid.Id + 1)) ^ 0xD0E1UL);
        if (rng.NextDouble() >= rules.Chance) return;
        raid.Duel = new Duel { Squad = called.Squad.Id, Champion = called.Leader.Id.Value, Chief = chief.Id, Left = rules.AnswerSeconds, Luck = 1 + rules.Luck * (2 * rng.NextDouble() - 1) };
        c.Events.Publish(new DuelOffered(raid.Id, called.Leader.Id));
    }

    private static void Go(SimContext c, Raid raid, Duel duel)
    {
        var w = c.World;
        var rules = DuelRules.Settings(w);
        raid.StartSeconds += c.Dt; // the time they stand is not counted
        var champion = w.GetSettler(new SettlerId(duel.Champion));
        var chief = w.GetEnemy(duel.Chief);
        duel.Left -= c.Dt;
        if (chief is { Leaving: true }) { End(c, raid, duel, DuelPhase.Drawn); return; } // the band goes home
        if (duel.Phase == DuelPhase.Offered)
        {
            if (chief is null || duel.Left <= 0 || champion is null || !DuelRules.MayFight(w, champion)) End(c, raid, duel, DuelPhase.Refused);
            return;
        }
        if (chief is null || chief.Hp <= rules.YieldsBelow * w.EnemyMaxHp(chief)) End(c, raid, duel, DuelPhase.Won);
        else if (champion is not { Soldier: not null } || champion.Health <= rules.YieldsBelow) End(c, raid, duel, DuelPhase.Lost);
        else if (duel.Left <= 0) End(c, raid, duel, DuelPhase.Drawn); // neither gives in, or they cannot reach each other
    }

    internal static void End(SimContext c, Raid raid, Duel duel, DuelPhase how) => End(c.World, c.Events, raid, duel, how);

    internal static void End(GameWorld w, Core.Events.EventBus events, Raid raid, Duel duel, DuelPhase how)
    {
        var rules = DuelRules.Settings(w);
        duel.Phase = how;
        var squad = w.Squads.GetValueOrDefault(duel.Squad);
        var ours = squad?.Members.Select(w.GetSettler).OfType<Settler>().ToList() ?? [];
        var band = raid.Members.Select(w.GetEnemy).OfType<Enemy>().ToList();
        if (how == DuelPhase.Won)
        {
            if (w.GetEnemy(duel.Chief) is { } beaten) (beaten.Leaving, beaten.Path, beaten.Spirit) = (true, null, 0);
            foreach (var e in band.Where(e => e.Id != duel.Chief)) MoraleRules.Scare(w, e, rules.Won);
            foreach (var s in ours) s.Soldier!.Spirit = Math.Min(1, s.Soldier.Spirit + rules.Cheer);
            // Without him the rest may have no wish to fight at all (Д3).
            if (band.Any(e => e.Id != duel.Chief) && new DeterministicRng(w.Seed ^ (0xD6E8FEB86659FD93UL * (ulong)(raid.Id + 1)) ^ 0x90E5UL).NextDouble() < rules.Withdraws)
            {
                raid.Phase = RaidPhase.Leaving;
                foreach (var e in band) (e.Leaving, e.Path) = (true, null);
            }
            if (w.GetSettler(new SettlerId(duel.Champion)) is { } winner) SkillRules.Did(w, winner, rules.Deed);
        }
        else if (how != DuelPhase.Drawn)
        {
            foreach (var s in ours.Where(s => s.Id.Value != duel.Champion)) MoraleRules.Scare(w, s, how == DuelPhase.Lost ? rules.Lost : rules.Refused);
            if (how == DuelPhase.Lost)
            {
                foreach (var e in band) e.Spirit = Math.Min(1, e.Spirit + rules.Cheer);
                // Beaten but let go: runs to the barracks.
                if (w.GetSettler(new SettlerId(duel.Champion)) is { Soldier: { } soldier, Health: > 0 } loser)
                    (soldier.Broken, soldier.Spirit, soldier.Target, loser.Path) = (true, 0, null, null);
            }
        }
        events.Publish(new DuelOver(raid.Id, new SettlerId(duel.Champion), how, how == DuelPhase.Won && raid.Phase == RaidPhase.Leaving));
    }
}
