using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Law;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The court of the community (stage С8, Л2): calls it, waits for the player's word, carries it out, and lets the truth come out.</summary>
public sealed class CourtSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (LawRules.Settings(w).FromDay <= 0) return;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        Serve(w, now);
        Depart(c, now);
        if (w.Law.Court is { } trial) Hold(c, trial, now);
        else if (!w.Night)
        {
            Truth(w);
            Call(w);
        }
    }

    // ----- To the court -----

    private static void Call(GameWorld w)
    {
        var rules = CourtRules.Settings(w);
        foreach (var x in w.Law.Cases)
        {
            if (!x.Told || x.Verdict is not (null or Verdict.LetGo) || w.Day - x.Day > rules.Remembers) continue;
            Trial? t = null;
            if (LawRules.IsKnown(x))
            {
                if (w.GetSettler(new SettlerId(x.Thief)) is { } thief && !CourtRules.IsHeld(w, thief)) t = new Trial { Case = x.Id, Accused = x.Thief, Name = ClanRules.KnownAs(w, thief) };
            }
            else if (!x.Suspected && w.Day - x.Day >= rules.SuspectAfter)
            {
                x.Suspected = true;
                if (CourtRules.Suspect(w, x) is { } s && !CourtRules.IsHeld(w, s)) t = new Trial { Case = x.Id, Accused = s.Id.Value, Name = ClanRules.KnownAs(w, s), Doubt = true };
            }
            if (t is null) continue;
            w.Law.Court = t;
            w.Log(LogEntry.Court, t.Doubt ? $"У селі шепочуться, що їжу зі складу взяв хтось свій. Підозра падає на одну людину: {t.Name}. Доказів немає. Увечері громада збереться на суд."
                : $"Увечері громада збереться на суд. Звинувачення в крадіжці: {t.Name}.", new EventPlace(w.GetSettler(new SettlerId(t.Accused))!.Position, Settler: new SettlerId(t.Accused)), bad: true);
            return;
        }
    }

    private static void Hold(SimContext c, Trial t, double now)
    {
        var (w, rules, seconds) = (c.World, CourtRules.Settings(c.World), c.Tick * c.Dt);
        if (w.GetSettler(new SettlerId(t.Accused)) is not { } accused)
        {
            if (w.GetAway(new SettlerId(t.Accused)) is null) { Close(w, t, null); w.Log(LogEntry.Court, $"Судити вже нікого: {t.Name}."); }
            return;
        }
        var (from, to) = CourtRules.Hours(w, seconds);
        var hour = w.DayPosition(seconds);
        if (!t.Sits)
        {
            if (hour < from || hour >= to || t.Evening == w.Day || w.Threatened) return;
            (t.Sits, t.Place) = (true, w.EveningFire?.Place ?? EveningRules.FirePlace(w) ?? w.SettlementHeart());
            foreach (var s in w.Settlers.Where(s => !s.HasCargo && s.Soldier is not { OnDuty: true } && CourtRules.Comes(w, s)
                && (s.Id == accused.Id || s.Activity is SettlerActivity.Idle or SettlerActivity.Waiting or SettlerActivity.GoingToWork or SettlerActivity.Resting)).ToList()) w.AbortPlan(s);
            return;
        }
        var over = hour < from || hour >= to || w.Threatened;
        var crowd = w.Settlers.Count(s => s.Id != accused.Id && CourtRules.Stands(s));
        if (t.Said is { } word && (over || CourtRules.Stands(accused) && crowd >= Math.Min(rules.Quorum, w.Settlers.Count(s => s.Id != accused.Id && CourtRules.Comes(w, s)))))
        {
            Say(w, t, accused, CourtRules.May(w, t, word) ? word : Verdict.Work, now);
            return;
        }
        if (!over) return;
        (t.Sits, t.Evening) = (false, w.Day);
        if (!w.Threatened) t.Evenings++;
        if (t.Evenings < rules.Evenings) return;
        Close(w, t, t.Doubt ? Verdict.LetGo : Verdict.Forgive);
        w.Log(LogEntry.Court, $"Громада не дочекалася слова й розійшлася. {(t.Doubt ? "Людину відпустили" : "Крадіжку пробачено мовчки")}: {t.Name}.");
    }

    private static void Close(GameWorld w, Trial t, Verdict? said)
    {
        w.Law.Court = null;
        if (CourtRules.CaseOf(w, t) is not { } x) return;
        // With nobody left to judge the case is over as well.
        (x.Verdict, x.Accused, x.Doubt) = (said ?? Verdict.Forgive, t.Accused, t.Doubt);
        if (t.Doubt && said is not (null or Verdict.LetGo))
            x.TruthDay = w.Day + CourtRules.Settings(w).TruthAfter[0] + (int)(BirthRoll.Unit(w.Seed, x.Id, 0x1A_0006UL) * (CourtRules.Settings(w).TruthAfter[1] - CourtRules.Settings(w).TruthAfter[0] + 1));
    }

    // ----- The word -----

    private static void Say(GameWorld w, Trial t, Settler s, Verdict v, double now)
    {
        var rules = CourtRules.Settings(w);
        Close(w, t, v);
        var back = !t.Doubt && v != Verdict.Forgive && CourtRules.CaseOf(w, t) is { } x ? GiveBack(w, new BuildingId(x.House)) : "";
        var place = new EventPlace(t.Place, Settler: s.Id);
        switch (v)
        {
            case Verdict.LetGo: w.Log(LogEntry.Court, $"Суд не знайшов доказів і відпустив: {t.Name}.", place); break;
            case Verdict.Forgive: w.Log(LogEntry.Court, $"Громада пробачила крадіжку: {t.Name}.", place); break;
            case Verdict.Work:
                w.Law.Penance[s.Id.Value] = now + rules.WorkDays;
                w.Log(LogEntry.Court, $"Вирок: відпрацювати крадіжку. {t.Name}: {rules.WorkDays:0} дн. без вечірнього відпочинку.{back}", place);
                break;
            case Verdict.Jail:
                w.Law.Penance.Remove(s.Id.Value);
                w.Law.Jailed[s.Id.Value] = new Sentence(CourtRules.Prison(w)!.Value.Value, now + rules.JailDays);
                w.Discharge(s);
                w.AbortPlan(s);
                w.Log(LogEntry.Court, $"Вирок: острог. {t.Name}: {rules.JailDays:0} дн. під замком.{back}", place, bad: true);
                break;
            case Verdict.Exile:
                var edge = w.EdgeEntry(s.Position) ?? w.Map.StartPosition;
                var gone = CourtRules.Followers(w, s, t.Case);
                foreach (var o in gone)
                {
                    w.Discharge(o);
                    w.AbortPlan(o);
                    if (o.Workplace is { } work) { w.GetState(work)?.Workers.Remove(o.Id); o.Workplace = null; }
                    w.Law.Penance.Remove(o.Id.Value);
                    w.Law.Leaving[o.Id.Value] = new Departure(edge, now + 1);
                    w.Law.Exiles.Add(new Exile(o.Id.Value, ClanRules.KnownAs(w, o), o.RaceId, w.Day, o.Id == s.Id ? null : s.Id.Value));
                }
                w.Log(LogEntry.Court, $"Вирок: вигнання назавжди. {t.Name} залишає село.{(gone.Count > 1 ? $" Слідом іде родина: {string.Join(", ", gone.Skip(1).Select(o => o.Name))}." : "")}{back}", place, bad: true, major: true);
                break;
        }
    }

    /// <summary>What is left of the stolen food goes back to the stores.</summary>
    private static string GiveBack(GameWorld w, BuildingId house)
    {
        if (!w.Law.Hoards.Remove(house.Value, out var hoard) || w.GetBuilding(house) is not { } b) return "";
        foreach (var (res, n) in hoard) w.AddToStorages(res, n, b.Position);
        return $" Схована їжа повернулася на склад: {string.Join(", ", hoard.Select(x => $"{w.Defs.Resource(x.Key).Name} {x.Value}"))}.";
    }

    // ----- The punishment -----

    private static void Serve(GameWorld w, double now)
    {
        foreach (var (id, until) in w.Law.Penance.ToList())
        {
            var s = w.GetSettler(new SettlerId(id));
            if (now < until && (s is not null || w.GetAway(new SettlerId(id)) is not null)) continue;
            w.Law.Penance.Remove(id);
            if (s is not null) w.Log(LogEntry.Court, $"Крадіжку відпрацьовано: {ClanRules.KnownAs(w, s)}.");
        }
        foreach (var (id, x) in w.Law.Jailed.ToList())
        {
            var s = w.GetSettler(new SettlerId(id));
            if (s is not null && now < x.Until && w.IsComplete(new BuildingId(x.Prison))) continue;
            Free(w, id);
            if (s is not null) w.Log(LogEntry.Court, $"{(now >= x.Until ? "З острогу вийшла людина, що відбула свій термін" : "Острогу немає, тож в'язня відпустили")}: {ClanRules.KnownAs(w, s)}.");
        }
    }

    private static void Free(GameWorld w, int id)
    {
        if (w.Law.Jailed.Remove(id) && w.GetSettler(new SettlerId(id)) is { } s) w.AbortPlan(s);
    }

    /// <summary>Those driven out are gone once they are at the edge of the land.</summary>
    private static void Depart(SimContext c, double now)
    {
        var w = c.World;
        foreach (var (id, x) in w.Law.Leaving.ToList())
        {
            var s = w.GetSettler(new SettlerId(id));
            if (s is not null && now < x.Until && (s.Nursed || s.Position.DistanceTo(x.To) > 3)) continue;
            w.Law.Leaving.Remove(id);
            if (s is null) continue;
            Leave(c, s);
            foreach (var baby in w.Settlers.Where(o => o.Nursed && o.Mother == id && CourtRules.IsLeaving(w, o)).ToList())
            {
                w.Law.Leaving.Remove(baby.Id.Value);
                Leave(c, baby);
            }
        }
    }

    private static void Leave(SimContext c, Settler s)
    {
        var w = c.World;
        w.Mourn(s, CourtRules.Settings(w).PartingGrief);
        w.Remember(s, Ancestor.Exiled);
        w.RemoveSettler(s.Id);
        c.Events.Publish(new SettlerDeparted(s.Id));
    }

    // ----- The truth -----

    /// <summary>After a verdict without proof the truth comes out: the food is found, or the thief cannot bear it any longer.</summary>
    private static void Truth(GameWorld w)
    {
        foreach (var x in w.Law.Cases)
        {
            if (x.TruthDay is not { } day || w.Day < day && !LawRules.IsKnown(x)) continue;
            var name = NameOf(w, x.Accused!.Value);
            (x.TruthDay, x.Confessed) = (null, true);
            if (x.Accused == x.Thief)
            {
                w.Log(LogEntry.Court, $"Правда випливла: суд не помилився, їжу зі складу таки взяв засуджений. Це {name}.");
                continue;
            }
            (x.Wronged, x.Verdict, x.Doubt) = (x.Accused, null, false);
            w.Law.Penance.Remove(x.Accused.Value);
            Free(w, x.Accused.Value);
            w.Log(LogEntry.Court, $"Правда випливла: суд покарав невинну людину. Це {name}. Насправді їжу взяв інший злодій: {x.ThiefName}.", bad: true, major: true);
            return;
        }
    }

    private static string NameOf(GameWorld w, int id) =>
        (w.GetSettler(new SettlerId(id)) ?? w.GetAway(new SettlerId(id))) is { } s ? ClanRules.KnownAs(w, s) : w.Ancestors.GetValueOrDefault(id)?.Name ?? w.Law.Exiles.LastOrDefault(e => e.Id == id)?.Name ?? "?";
}
