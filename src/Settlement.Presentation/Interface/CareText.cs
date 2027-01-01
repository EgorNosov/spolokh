using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What a sick person's panel says of its care (stage С6).</summary>
public static class CareText
{
    public static string Of(GameWorld w, Settler s)
    {
        if (s.Disease is null) return s.FurHat ? "На голові тепла шапка з лисячого хутра" : "";
        var lines = new List<string>();
        if (SicknessRules.Weaknesses(w, s).ToList() is { Count: > 0 } weak) lines.Add($"Хвороба шкодить сильніше: {string.Join(", ", weak)}");
        if (HealingRules.IsDying(w, s)) lines.Add(s.CareLeft > 0 ? "Дуже слабне й може не встояти" : "Без травниці може не встояти");
        if (QuarantineRules.ShouldLie(w, s))
        {
            var bed = QuarantineRules.BedOf(w, s);
            lines.Add(bed is null ? "Лягти ніде: немає ні хати, ні хати для хворих. Працює через силу, повільніше" : s.Ward == bed ? "Лежить у хаті для хворих і рідних не заражає" : "Лежить удома, не працює");
            if (bed is { } at && w.Settlers.FirstOrDefault(o => o.Reservations.Any(r => r.Kind == ReservationKind.Care && r.Building == at)) is { } carer) lines.Add($"Їжу, воду чи дрова несе {carer.Name}");
        }
        if (s.CareLeft > 0) lines.Add(s.CareHerbs ? "Травниця дала трави: хвороба минає швидше" : "Травниця доглядає, але трав бракує: користі менше");
        else if (s.Cared) lines.Add("Час знову до травниці");
        if (s.CareLeft > 0 && s.CareQuality < 1) lines[^1] += " (лікує заступник, тож користі менше)";
        if (HealingRules.Soup(w, s) > 1) lines.Add("Гаряча юшка допомагає проти застуди");
        if (s.FurHat) lines.Add("На голові тепла шапка з лисячого хутра");
        return string.Join("\n", lines);
    }

    /// <summary>The house for the sick: who lies there.</summary>
    public static string Ward(GameWorld w, BuildingId id)
    {
        var patients = QuarantineRules.PatientsIn(w, id).ToList();
        return $"Хворих: {patients.Count} із {w.Defs.Building(w.GetBuilding(id)!.DefId).SickBeds}"
            + (patients.Count == 0 ? "\nПорожньо. Хто захворіє, сам прийде сюди" : "\n" + string.Join("\n", patients.Select(s => $"  {s.Name}: {w.Defs.Disease(s.Disease!).Name.ToLowerInvariant()}, ще ≈{HealingRules.DaysToRecover(w, s):0.#} дн.")));
    }

    /// <summary>What shutting the settlement off means, for the button.</summary>
    public static string Closing(GameWorld w) =>
        "Не приходитимуть переселенці, торговці, мандрівний пастух і посланці: чужинці можуть принести лихоманку.\n"
        + $"Фракція, чийого посланця завернули, трохи ображається ({w.Defs.Diplomacy.TurnedAwayAttitude:0}). Лікаря впустять завжди."
        + (w.ClosedSince is { } day ? $"\nНікого не впускаємо з дня {day + 1}" : "");

    /// <summary>There is a reason to offer it: sickness about, sick merchants on their way, or it is shut already.</summary>
    public static bool OffersClosing(GameWorld w) => QuarantineRules.IsClosed(w) || w.Settlers.Any(s => s.Disease is not null) || w.Caravans.Any(c => SicknessRules.IsSick(w, c));

    /// <summary>The healer's hut: who treats, how many wait, and the herbs there are against those wanted for the winter.</summary>
    public static string Hut(GameWorld w, BuildingId id)
    {
        if (w.GetState(id) is not { } state || HealingRules.Settings(w) is not { } rules) return "";
        var lines = new List<string>();
        if (state.Workers.Count == 0) lines.Add("Немає травниці — ніхто не лікує й не перев'язує");
        else if (HealingRules.HealerAt(w, id) is null)
            lines.Add(HealingRules.StandIn(w, id) is { } other ? $"Травниця сама лежить хвора. Її заступає {other.Name}" : "Травниця сама лежить хвора, лікувати нікому. Її міг би заступити учень або той, хто знає трави");
        var (sick, cared, wounded) = (w.Settlers.Count(s => s.Disease is not null), w.Settlers.Count(s => s.Disease is not null && s.CareLeft > 0), w.Settlers.Count(s => s.Wound is { Treated: false }));
        lines.Add($"Хворих: {sick}, під доглядом: {cared}, ран без перев'язки: {wounded}");
        var (have, want) = (HealingRules.Stock(w), HealingRules.Wanted(w));
        lines.Add($"Трав: {have} із {want} (на полиці {state.Input?.Amount(rules.Herb) ?? 0})");
        if (have < want) lines.Add(w.IsHarvestBlocked(rules.Herb) ? "Нові трави виростуть навесні" : "Травниця збирає їх на луках, коли немає хворих");
        else if (have == 0) lines.Add("Без трав лікування триває довше");
        return string.Join("\n", lines);
    }
}
