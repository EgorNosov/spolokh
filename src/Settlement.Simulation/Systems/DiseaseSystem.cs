using Settlement.Core.Defs;
using Settlement.Core.Randomness;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Sickness: it comes of cold, wet, foul water, unburied bodies and strangers (<see cref="SicknessRules"/>).
/// A sick settler loses health every day (no recovery meanwhile) and works slower; it infects
/// settlers nearby or sharing its home (in bed only its housemates and those who come in, <see cref="QuarantineRules"/>); after the disease's duration it passes and leaves some
/// immunity to it. A healer's care and hot soup make it pass sooner (<see cref="HealingRules"/>).
/// </summary>
public sealed class DiseaseSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        var days = c.Dt * Interval / w.Defs.Calendar.SecondsPerDay;
        var sick = w.Settlers.Where(s => s.Disease is not null).ToList();
        Outbreaks(c, sick);
        Lay(w, sick);
        ComeDown(c, days);
        if (sick.Count == 0) return;
        var rng = new DeterministicRng(w.Seed ^ (0xA24BAED4963EE407UL * (ulong)(c.Tick + 1)) ^ 0x51C4UL);

        // Somebody who knows the herbs helps everyone (Ф4); a healer's own care counts instead where it is better.
        var deals = w.Defs.Diplomacy.Deals;
        var (common, eased) = DealRules.HasHerbalist(w) ? (deals.HerbalistCure, deals.HerbalistHarm) : (1, 1);
        foreach (var s in sick)
        {
            var disease = w.Defs.Disease(s.Disease!);
            var care = HealingRules.Care(w, s);
            var (cure, harm) = (Math.Max(common, care.Cure) * HealingRules.Soup(w, s), Math.Min(eased, care.Harm));
            (s.CareLeft, s.SoupLeft) = (Math.Max(0, s.CareLeft - days), Math.Max(0, s.SoupLeft - days));
            s.Health = Math.Max(0, s.Health - disease.HealthLossPerDay * harm * days);
            s.HarmCause = disease.Id;
            s.DiseaseLeft -= days * cure;

            // Spreading: each healthy settler close by (or at home with it) may catch it.
            var chance = disease.SpreadChancePerDay * days;
            foreach (var other in w.Settlers)
            {
                if (chance <= 0 || !SicknessRules.MayCatch(w, other, disease.Id)) continue;
                if (!QuarantineRules.Meets(w, s, other, disease.SpreadRadius) || rng.NextDouble() >= chance * SicknessRules.Frailty(w, other, disease.Id)) continue;
                c.Events.Publish(SicknessRules.FallSick(w, other, disease, SicknessCause.Neighbour, s.Id.Value));
            }

            var treated = s.Cared;
            if (s.DiseaseLeft <= 0 && w.Cure(s)) c.Events.Publish(new SettlerRecovered(s.Id, treated));
        }
    }

    /// <summary>The homeless first, then those with the most catching sickness, to the nearest house for the sick with a free bed.</summary>
    private static void Lay(GameWorld w, List<Settler> sick)
    {
        foreach (var s in sick)
            if (s.Ward is { } old && !w.IsComplete(old)) Move(s, null);
        var wards = QuarantineRules.Wards(w).ToList();
        if (wards.Count == 0) return;
        var free = wards.ToDictionary(b => b.Id, b => w.Defs.Building(b.DefId).SickBeds - QuarantineRules.PatientsIn(w, b.Id).Count());
        foreach (var s in sick.Where(s => QuarantineRules.MayGoToWard(w, s)).OrderBy(s => s.Home is not null).ThenByDescending(s => w.Defs.Disease(s.Disease!).SpreadChancePerDay).ThenBy(s => s.Id.Value))
        {
            if (wards.Where(b => free[b.Id] > 0 && w.AccessPoint(b.Id) is { } door && w.Nav.RegionOf(door) == w.Nav.RegionOf(s.Position))
                    .OrderBy(b => b.Position.DistanceTo(s.Position)).ThenBy(b => b.Id.Value).FirstOrDefault() is not { } ward) continue;
            Move(s, ward.Id);
            free[ward.Id]--;
        }

        // From one bed it gets up and goes to the other.
        void Move(Settler s, BuildingId? to)
        {
            if (QuarantineRules.LiesAt(w, s) is not null) w.AbortPlan(s);
            s.Ward = to;
        }
    }

    /// <summary>So many sick at once that the year may be named after it; over when the last has got up.</summary>
    private static void Outbreaks(SimContext c, List<Settler> sick)
    {
        var w = c.World;
        if (w.Outbreak is { } now)
        {
            if (sick.Count > 0) return;
            w.Outbreak = null;
            c.Events.Publish(new OutbreakOver(now.Disease, now.Sick, now.Dead));
        }
        else if (sick.Count >= QuarantineRules.OutbreakFrom(w))
        {
            var disease = sick.GroupBy(s => s.Disease!).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
            w.Outbreak = new Outbreak { Disease = disease, Since = w.Day, Sick = sick.Count };
            c.Events.Publish(new OutbreakBegan(disease, sick.Count));
        }
    }

    /// <summary>The causes themselves: cold, rain, foul water and the rest.</summary>
    private static void ComeDown(SimContext c, double days)
    {
        var w = c.World;
        if (!SicknessRules.IsOn(w)) return;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        var rng = new DeterministicRng(w.Seed ^ (0xE7037ED1A0B428DBUL * (ulong)(c.Tick + 1)) ^ 0xC0A1UL);
        foreach (var s in w.Settlers)
        {
            foreach (var disease in w.Defs.Threats.Diseases)
            {
                if (!SicknessRules.MayCatch(w, s, disease.Id)) continue;
                // In the order of the enum, not of the dictionary.
                foreach (var cause in Causes)
                {
                    var chance = SicknessRules.ChancePerDay(w, s, disease, cause, now) * days;
                    if (chance <= 0 || rng.NextDouble() >= chance) continue;
                    c.Events.Publish(SicknessRules.FallSick(w, s, disease, cause, cause == SicknessCause.Water ? s.DrankAt?.Value : null));
                    break;
                }
            }
        }
    }

    private static readonly SicknessCause[] Causes = Enum.GetValues<SicknessCause>();
}
