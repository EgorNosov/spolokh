using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>After the battle (stage С7, К4): payday on the first day of a season, debts paid as soon as there are coins, and the weariness of war coming and going.</summary>
public sealed class WarSystem : ISimulationSystem
{
    public int Interval => 50;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (WarRules.IsPayday(w)) Payday(c);
        else if (WarRules.Paid(w).Any(s => s.Soldier!.Unpaid > 0)) foreach (var s in InTurn(w)) Settle(w, s);

        var rules = w.Defs.Military.Weariness;
        var days = c.Dt * Interval / w.Defs.Calendar.SecondsPerDay;
        if (w.Diplomacy.Embassies.Any(e => e.Campaign)) WarRules.Weary(w, rules.AwayPerDay * days);
        if (w.Weariness > 0) WarRules.Weary(w, -rules.FadePerDay * (WarRules.HasStone(w) ? rules.Stone : 1) * days);
        // Told of once, and again only after it has really passed.
        if (w.IsWeary ? w.Weariness <= rules.From : w.Weariness >= rules.TellFrom)
        {
            w.IsWeary = !w.IsWeary;
            c.Events.Publish(new WearinessChanged(w.IsWeary));
        }
    }

    /// <summary>Those who have waited longest first.</summary>
    private static List<Settler> InTurn(GameWorld w) => [.. WarRules.Paid(w).OrderByDescending(s => s.Soldier!.Unpaid).ThenBy(s => s.Id.Value)];

    private static void Payday(SimContext c)
    {
        var w = c.World;
        w.PaidOn = w.Day;
        var all = InTurn(w);
        if (all.Count == 0) return;
        foreach (var s in all) s.Soldier!.Unpaid++;
        var coins = all.Sum(s => Settle(w, s));
        c.Events.Publish(new SoldiersPaid(coins, all.Count(s => s.Soldier!.Unpaid > 0)));
        // Nobody walks out of a fight or a campaign.
        foreach (var s in all.Where(s => s.Soldier!.Unpaid > w.Defs.Military.Pay.LeavesAfter && s.Embassy is null && w.EnemyCount == 0))
        {
            w.Discharge(s);
            c.Events.Publish(new SoldierQuit(s.Id));
        }
    }

    /// <summary>Pays as many of the seasons owed as there are coins for; returns the coins.</summary>
    private static int Settle(GameWorld w, Settler s)
    {
        var (pay, coins) = (WarRules.PayOf(w, s), w.Defs.Trade.Currency);
        var seasons = Math.Min(s.Soldier!.Unpaid, w.StockTotal(coins) / pay);
        if (seasons <= 0) return 0;
        var given = w.TakeFromStorages(coins, seasons * pay, w.Map.StartPosition);
        w.Stats.Consumed(coins, given);
        s.Soldier.Unpaid -= seasons;
        return given;
    }
}
