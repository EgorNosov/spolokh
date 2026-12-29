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
        if (s.CareLeft > 0) lines.Add(s.CareHerbs ? "Травниця дала трави: хвороба минає швидше" : "Травниця доглядає, але трав бракує: користі менше");
        else if (s.Cared) lines.Add("Час знову до травниці");
        if (s.CareLeft > 0 && s.CareQuality < 1) lines[^1] += " (лікує заступник, тож користі менше)";
        if (HealingRules.Soup(w, s) > 1) lines.Add("Гаряча юшка допомагає проти застуди");
        if (s.FurHat) lines.Add("На голові тепла шапка з лисячого хутра");
        return string.Join("\n", lines);
    }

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
