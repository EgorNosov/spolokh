using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the panels say about evenings (realism stage С4).</summary>
public static class EveningText
{
    /// <summary>How somebody spent the last evening and what it gives; empty when it was spent alone or is long past.</summary>
    /// <param name="now">Game days with the fraction.</param>
    public static string Of(GameWorld w, Settler s, double now)
    {
        if (!EveningRules.Settings(w).Enabled || s.Evening is not { } kind || now - s.EveningAt >= EveningRules.Settings(w).LastsDays) return "";
        var when = (long)s.EveningAt == (long)now ? "Цього вечора" : "Учора ввечері";
        var gives = new List<string>();
        if (EveningRules.Mood(w, s, now) is > 0 and var mood) gives.Add($"настрій +{mood * 100:0}%");
        if (EveningRules.Learning(w, s, now) is > 1 and var learning && FamilyRules.IsChild(w, s)) gives.Add($"уроки +{(learning - 1) * 100:0}%");
        return $"{when}: {What(w, s, kind)}" + (gives.Count > 0 ? $" ({string.Join(", ", gives)})" : "");
    }

    private static string What(GameWorld w, Settler s, EveningKind kind) => kind switch
    {
        EveningKind.Supper => "вечеря в колі своїх",
        EveningKind.Tavern => "у таверні з людьми",
        EveningKind.Fire => "біля вогнища",
        _ => FamilyRules.IsChild(w, s) ? "казка від старих" : "казки для дітей",
    };

    /// <summary>For the statistics: how many spent the last evening in company; empty while evenings are off.</summary>
    /// <param name="now">Game days with the fraction.</param>
    public static string Count(GameWorld w, double now)
    {
        if (!EveningRules.Settings(w).Enabled || w.SettlerCount == 0) return "";
        int Of(EveningKind kind) => w.Settlers.Count(s => s.Evening == kind && now - s.EveningAt < EveningRules.Settings(w).LastsDays);
        return $"Останній вечір: вдома {Of(EveningKind.Supper)}, у таверні {Of(EveningKind.Tavern)}, біля вогнища {Of(EveningKind.Fire)}, з казками {Of(EveningKind.Tale)}";
    }
}
