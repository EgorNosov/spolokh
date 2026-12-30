using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Captives, stolen cattle and taken banners in words (stage С7, К3).</summary>
public static class CaptiveText
{
    /// <summary>Who he is: name, rank and whose.</summary>
    public static string Who(GameWorld w, Captive x) =>
        $"{x.Name} ({(x.Chief ? "отаман" : w.Defs.Enemy(x.Kind).Name.ToLowerInvariant())}{(x.Faction is { } f ? $", {DiplomacyRules.Name(w, f)}" : "")})";

    /// <summary>How he is and what is done about him.</summary>
    public static string State(GameWorld w, Captive x)
    {
        var rules = CaptiveRules.Settings(w);
        switch (x.State)
        {
            case CaptiveState.Yielded:
                return w.Buildings.Any(b => CaptiveRules.Room(w, b.Id) > 0) ? "здався, чекає, доки його заберуть" : "здався, але вести нікуди: потрібне місце в острозі";
            case CaptiveState.Led: return "його ведуть до острогу";
            case CaptiveState.Leaving: return "іде додому";
            case CaptiveState.Fleeing: return "тікає! Спіймає солдат, що стане йому на дорозі";
        }
        var said = new List<string> { $"здоров'я {x.Health * 100:0}%", x.Food <= 0 ? "помирає з голоду!" : x.Food <= rules.Hungry ? "голодний" : $"ситість {x.Food * 100:0}%" };
        if (x.Labour) said.Add(CaptiveRules.IsAtWork(w, x) ? "б'є камінь" : "на важкій роботі, зараз сидить");
        if (x.AnswerDay is { } day) said.Add($"відповідь про викуп за {Math.Max(1, day - w.Day)} дн.");
        if (x.Refused) said.Add("викупу за нього не дадуть");
        if (x.Asks) said.Add("просить лишитися й жити з вами");
        said.Add($"утече за ніч: {CaptiveRules.EscapeChance(w, x) * 100:0}%");
        return string.Join("; ", said);
    }

    /// <summary>What the panel of a stockade says.</summary>
    public static string Ward(GameWorld w, BuildingId id)
    {
        var held = CaptiveRules.In(w, id).ToList();
        var lines = new List<string> { $"Полонених: {held.Count} із {CaptiveRules.Cells(w, id)}" };
        lines.AddRange(held.Select(x => $"  {Who(w, x)}: {State(w, x)}"));
        if (held.Count > 0) lines.Add(CaptiveRules.HasWarder(w, id) ? "Вартовий носить їм їжу й пильнує двері." : "Вартового немає: втекти легше, а їжу носять вільні люди.");
        if (held.Count > 0) lines.Add("Що з ними робити, вирішують у вікні «Військо».");
        return string.Join("\n", lines);
    }

    /// <summary>Banners taken from enemies.</summary>
    public static string Trophies(GameWorld w)
    {
        if (w.Trophies.Count == 0) return "";
        var hung = CaptiveRules.Hung(w);
        return $"Ворожих прапорів: {w.Trophies.Count}. " + (hung > 0 ? $"Висять у казармі, солдати бояться на {(1 - CaptiveRules.Pride(w)) * 100:0}% менше" : "Повісити їх ніде: потрібна казарма");
    }

    /// <summary>What a faction holds of ours besides people.</summary>
    public static string Cattle(GameWorld w, Settlement.Simulation.Diplomacy.Faction f) =>
        f.Cattle.Count == 0 ? "" : "Вашої краденої худоби в них: " + string.Join(", ", f.Cattle.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{w.Defs.Animal(kv.Key).Name.ToLowerInvariant()} ×{kv.Value}"));
}
