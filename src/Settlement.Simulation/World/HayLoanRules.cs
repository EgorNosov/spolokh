using Settlement.Core.Defs;
using Settlement.Simulation.Diplomacy;

namespace Settlement.Simulation.World;

/// <summary>Hay on loan from a friendly neighbour (stage С5, Х3): it saves the herd in winter and is given back, with something over, in the autumn after. Pure functions of the state.</summary>
public static class HayLoanRules
{
    private static DealSettings Settings(GameWorld w) => w.Defs.Diplomacy.Deals;

    /// <summary>How much this faction would lend now; 0 = nothing (no need, no friendship, or one is still owed).</summary>
    public static int Offer(GameWorld w, Faction f)
    {
        var s = Settings(w);
        if (s.HayMax <= 0 || f.Hay is not null || f.Stance != Stance.Peace || !DiplomacyRules.Def(w, f).Trades || f.Attitude + FameRules.TreatyBonus(w, f) < s.HayFrom) return 0;
        var need = HayRules.Of(w);
        if (need.Missing <= 0 || need.DaysToWinter > s.HayBefore) return 0; // while the grass grows there is time to mow
        var onWay = w.Diplomacy.Factions.Sum(o => o.Hay is { Arrived: false } h ? h.Lent : 0);
        return Math.Clamp(need.Missing - onWay, 0, Math.Min(s.HayMax, w.StoragesFor(HayRules.Resource(w), w.Map.StartPosition).Sum(x => x.Storage.FreeSpace)));
    }

    /// <summary>What has to be given back for so much.</summary>
    public static int Debt(GameWorld w, int lent) => (int)Math.Ceiling(lent * (1 + Settings(w).HayInterest) - 1e-9);

    /// <summary>The last day of the season it is to be back in, the next one after a day.</summary>
    public static long DueAfter(GameWorld w, long day)
    {
        var defs = w.Defs;
        for (var d = day; d < day + 2 * (long)defs.Calendar.DaysPerYear; d++)
            if (defs.Seasons[defs.SeasonIndexOfDay(d)].Id == Settings(w).HayReturn && defs.SeasonIndexOfDay(d + 1) != defs.SeasonIndexOfDay(d)) return d;
        return day + (long)defs.Calendar.DaysPerYear;
    }

    public static long Overdue(GameWorld w, Faction f) => f.Hay is { Arrived: true } h ? w.Day - h.Due : 0;

    /// <summary>All the hay owed that is to be back before the next winter.</summary>
    public static int Owed(GameWorld w) => w.Diplomacy.Factions.Sum(f => f.Hay is { Arrived: true } h ? h.Owed : 0);
}
