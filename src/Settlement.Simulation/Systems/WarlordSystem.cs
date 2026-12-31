using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The army puts forward those who may lead it, and notices when its warlord is gone (Д4). The choice itself is a command.</summary>
public sealed class WarlordSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (!WarlordRules.Settings(w).Enabled) return;
        if (w.Warlord is { } lord)
        {
            if (!lord.Feasted)
            {
                w.Warlord = lord with { Feasted = true };
                w.Diplomacy.FeastUntil = Math.Max(w.Diplomacy.FeastUntil, c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay + WarlordRules.Settings(w).FeastDays);
            }
            var chief = WarlordRules.Of(w);
            if (chief is { Soldier: not null, Health: > 0 }) return;
            w.Warlord = null;
            // Neither at once: an army does not follow the next one the day after.
            w.WarlordNotBefore = w.Day + WarlordRules.Settings(w).MourningDays;
            foreach (var squad in w.Squads.Values) squad.Orders.RemoveWhere(gear => WarlordRules.Settings(w).Pieces.Any(p => p.Gear == gear));
            var dead = chief is null or { Health: <= 0 };
            if (dead) WarlordRules.Mourn(w);
            c.Events.Publish(new WarlordGone(new SettlerId(lord.Settler), lord.Name, dead,
                chief?.Embassy is { } id && w.Diplomacy.Embassies.Any(e => e.Id == id && e.Purpose == Diplomacy.EmbassyPurpose.Captivity)));
            return;
        }
        if (c.Tick % 50 != 0) return;
        var bids = WarlordRules.Bids(w);
        if (bids.SequenceEqual(w.WarlordBids)) return;
        var first = w.WarlordBids.Count == 0;
        w.WarlordBids.Clear();
        w.WarlordBids.AddRange(bids);
        if (first && bids.Count > 0) c.Events.Publish(new WarlordWanted());
    }
}
