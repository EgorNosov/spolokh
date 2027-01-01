using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>What the campaigns of one game came to.</summary>
public sealed class WarTally
{
    /// <summary>Reports already counted.</summary>
    internal HashSet<BattleReport> Seen { get; } = new(ReferenceEqualityComparer.Instance);
    public int Campaigns { get; set; }
    public int Won { get; set; }
    public int Dead { get; set; }
    /// <summary>Factions whose capital fell, and the day the first one did.</summary>
    public int Fallen { get; set; }
    public long FirstFall { get; set; } = -1;
    /// <summary>What was carried home, in coins at base prices.</summary>
    public double Loot { get; set; }
    public double SoldierDaysAway { get; set; }
    public double SoldierDays { get; set; }
    /// <summary>Goods made at home (without grain and flour, which end up in bread), in coins at base prices.</summary>
    public double Made { get; set; }
    public double PersonDays { get; set; }

    public double LootPerDayAway => SoldierDaysAway > 0 ? Loot / SoldierDaysAway : 0;
    /// <summary>Loot for every day of every soldier's service, at home or away: what the army brings for its keep.</summary>
    public double LootPerSoldierDay => SoldierDays > 0 ? Loot / SoldierDays : 0;
    public double MadePerPersonDay => PersonDays > 0 ? Made / PersonDays : 0;
}

/// <summary>
/// The part of a scripted player that lives by war (factions stage Ф7): keeps a part of the village under
/// arms and marches whenever it knows of a town it can take. It judges by what the window shows, like a person.
/// </summary>
public sealed class WarPlayer(GameSimulation sim, PlayStyle style)
{
    /// <summary>Superiority over the highest rumoured defence at which it dares.</summary>
    private const double Dares = 1.3;
    private const int FirstDay = 14, FewestPeople = 12, FewestMen = 2, MostMen = 12;

    private readonly GameWorld _w = sim.World;

    public bool WantsBarracks => _w.Day >= FirstDay && _w.SettlerCount >= FewestPeople && _w.Buildings.All(b => b.DefId != "barracks");

    /// <summary>The best soldier there are arms for; of every four one with a big shield.</summary>
    private string Next(string barracks)
    {
        var units = _w.Defs.Building(barracks).Barracks!.Units.Select(_w.Defs.Unit)
            .Where(u => u.Equipment.All(e => _w.StockTotal(e.Key) >= e.Value) && _w.Research.IsDone(u.RequiresTech) && (!u.Mount || WorgRules.Free(_w) is not null)).ToList();
        var ours = _w.Settlers.Concat(_w.Away).Where(s => s.IsSoldier).ToList();
        if (units.FirstOrDefault(u => u.Shield is not null) is { } shield && ours.Count(s => _w.Defs.Unit(s.Soldier!.Unit).Shield is not null) < (ours.Count + 1) / 4) return shield.Id;
        return units.OrderByDescending(u => CampaignRules.Match(_w, u, null)).First().Id;
    }

    public void Plan(bool hungry)
    {
        var soldiers = _w.Settlers.Concat(_w.Away).Count(s => s.IsSoldier);
        var people = _w.SettlerCount + _w.AwayCount;
        if (!hungry && people >= FewestPeople && soldiers < Math.Min(MostMen, (int)(people * style.UnderArms))
            && _w.Buildings.FirstOrDefault(b => b.DefId == "barracks" && _w.IsComplete(b.Id)) is { } barracks)
            sim.Enqueue(new TrainSoldierCommand(barracks.Id, Next(barracks.DefId)));
        // "Військо просить полководця": the most seasoned of those it puts forward.
        if (_w.WarlordBids.Count > 0) sim.Enqueue(new ChooseWarlordCommand(_w.WarlordBids[0].Settler));

        if (DuelRules.Now(_w) is { Duel.Phase: DuelPhase.Offered } call && _w.GetSettler(new(call.Duel.Champion)) is { } called && _w.GetEnemy(call.Duel.Chief) is { } chief)
            sim.Enqueue(new AnswerDuelCommand(call.Raid.Id, DuelRules.Odds(_w, called, chief) >= 1.15));

        var d = _w.Diplomacy;
        if (d.Embassies.Count > 0) return; // one campaign at a time
        // Whoever is on the losing side of a war it cannot win takes the peace.
        foreach (var o in d.Offers.Where(o => o.Kind == OfferKind.Peace).ToList()) sim.Enqueue(new AnswerOfferCommand(o.Id, true));
        var men = _w.Settlers.Where(s => CampaignRules.MayMarch(_w, s)).ToList();
        if (men.Count < FewestMen) return;
        var ours = d.Factions.ToDictionary(f => f.Id, f => CampaignRules.Worth(_w, men, f.Id));
        var most = _w.Defs.Diplomacy.Campaign.MaxSiegeDays;
        // The richest town it can take, counted by the days on the way.
        var goal = (from f in d.Factions
                    from t in f.Towns
                    from siege in Enumerable.Range(0, most + 1)
                    where ours[f.Id] >= CampaignRules.KnownDefence(_w, f, t, siege).High * Dares
                    let worth = FactionLore.Report(_w, f).Wealth.Low * (t.Capital ? 1 : CampaignRules.Share(f, t)) + (t.Capital ? 100 : 20)
                    orderby worth / CampaignRules.DaysAway(_w, t, siege) descending, f.Id, t.Name, siege
                    select (Faction: f, Town: t, Siege: siege)).FirstOrDefault();
        if (goal.Faction is null) return;
        if (goal.Faction.Stance != Stance.War) sim.Enqueue(new DeclareWarCommand(goal.Faction.Id));
        sim.Enqueue(new SendCampaignCommand(goal.Faction.Id, goal.Town.Name, [.. men.Select(s => s.Id.Value)], goal.Siege, CampaignAim.Plunder, []));
    }

    /// <summary>Counts the finished day into the tally.</summary>
    internal static void Count(GameWorld w, WarTally tally, List<string> log)
    {
        double Price(string id) => id == w.Defs.Trade.Currency ? 1 : w.Defs.Resource(id).Price;
        foreach (var b in w.Diplomacy.Battles)
        {
            if (!tally.Seen.Add(b)) continue;
            var loot = b.Loot.Sum(kv => Price(kv.Key) * kv.Value);
            tally.Campaigns++;
            tally.Dead += b.Dead.Count;
            tally.Loot += loot;
            if (b.Won) tally.Won++;
            if (b.Fell)
            {
                tally.Fallen++;
                if (tally.FirstFall < 0) tally.FirstFall = b.Day;
            }
            log.Add($"day {b.Day}: {b.Town} ({b.Faction}) {(b.Won ? b.Fell ? "FELL" : "won" : "lost")} {b.Ours:0.0} : {b.Theirs:0.0}, sent {b.Sent}, dead {b.Dead.Count}, loot {loot:0}");
        }
        tally.SoldierDaysAway += w.Away.Count(s => s.IsSoldier);
        tally.SoldierDays += w.Settlers.Concat(w.Away).Count(s => s.IsSoldier);
        tally.PersonDays += w.SettlerCount + w.AwayCount;
        if (w.Stats.History.Count > 0) tally.Made += w.Stats.History[^1].Produced.Where(kv => kv.Key is not ("grain" or "flour")).Sum(kv => Price(kv.Key) * kv.Value);
    }
}
