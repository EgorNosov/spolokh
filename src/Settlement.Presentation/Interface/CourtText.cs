using Settlement.Simulation.Law;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>The court of the community in words (stage С8, Л2).</summary>
public static class CourtText
{
    public static string Name(Verdict v) => v switch
    {
        Verdict.LetGo => "Відпустити",
        Verdict.Forgive => "Пробачити",
        Verdict.Work => "Відпрацювати",
        Verdict.Jail => "До острогу",
        _ => "Вигнати",
    };

    public static string About(GameWorld w, Trial t, Verdict v)
    {
        var rules = CourtRules.Settings(w);
        return v switch
        {
            Verdict.LetGo => "Доказів немає. Якщо злодія згодом упізнають, суд збереться знову.",
            Verdict.Forgive => "Покарання не буде. Рештки вкраденого родина доїсть.",
            Verdict.Work => $"{rules.WorkDays:0} дн. працює й увечері, поки інші відпочивають. Схована їжа повернеться на склад.",
            Verdict.Jail when !CourtRules.May(w, t, v) => CourtRules.Prison(w) is null ? "Потрібен острог із вільним місцем." : "Матір із немовлям і вагітну під замок не садять.",
            Verdict.Jail => $"{rules.JailDays:0} дн. під замком: не працює, їжу й воду носять інші. Схована їжа повернеться на склад.",
            _ => "Піде назавжди. Чоловік чи дружина може піти слідом, а діти йдуть, якщо в селі не лишається нікого з батьків.",
        } + (t.Doubt && v != Verdict.LetGo ? " Суд може покарати невинну людину." : "");
    }

    /// <summary>The whole matter: who, what, why, who saw it, what people say.</summary>
    public static string Of(GameWorld w, Trial t)
    {
        if (CourtRules.CaseOf(w, t) is not { } x) return "";
        var lines = new List<string>
        {
            (t.Doubt ? "Підозра в крадіжці: " : "Звинувачення в крадіжці: ") + t.Name,
            $"День {x.Day + 1}: {w.Defs.Resource(x.Resource).Name} {x.Amount}" + (x.Stopped ? ", не донесено" : ""),
        };
        if (t.Doubt)
        {
            lines.Add("Доказів мало: ніхто нічого не бачив. Суд може помилитися.");
            if (w.GetSettler(new SettlerId(t.Accused)) is { } s && LawRules.Drive(w, s) is >= 0.1 and var drive) lines.Add($"Чому підозрюють: у цій хаті голодували, разом {drive:0.#} дн.");
        }
        else
        {
            lines.Add(x.WitnessName is { } seen ? $"Свідок: {seen}" : "Правда випливла сама");
            lines.Add($"Причина: голод, разом {x.Want:0.#} дн." + (x.ForChildren ? " Крадено для голодних дітей." : ""));
            if (CourtRules.Priors(w, t.Accused) is > 0 and var before) lines.Add($"Крадіжок раніше: {before}");
            if (CourtRules.Pleads(w, t)) lines.Add("Село просить: пробачте, це для дітей.");
        }
        if (CourtRules.Advice(w, t) is { } advice) lines.Add($"Рада старійшин радить: {Name(advice).ToLowerInvariant()}");
        return string.Join("\n", lines);
    }

    /// <summary>When the word will be said.</summary>
    public static string When(GameWorld w, Trial t) =>
        t.Sits ? t.Said is null ? "Громада зібралася й чекає вашого слова." : $"Громада сходиться почути слово: {Name(t.Said.Value).ToLowerInvariant()}."
        : (t.Said is null ? "Громада збереться ввечері біля вогнища." : $"Ваше слово: {Name(t.Said.Value).ToLowerInvariant()}. Його скажуть увечері, до того можна передумати.")
            + (t.Evenings > 0 ? $" Чекатимуть ще вечорів: {CourtRules.Settings(w).Evenings - t.Evenings}." : "");

    /// <summary>The card of somebody who serves a sentence.</summary>
    public static string Person(GameWorld w, Settler s, double now)
    {
        if (CourtRules.IsLeaving(w, s)) return "Іде із села назавжди";
        if (w.Law.Jailed.TryGetValue(s.Id.Value, out var x)) return $"В острозі ще ≈{Math.Max(0.1, x.Until - now):0.#} дн.";
        if (w.Law.Penance.TryGetValue(s.Id.Value, out var until)) return $"Відпрацьовує крадіжку ще ≈{Math.Max(0.1, until - now):0.#} дн.";
        if (w.Law.Court?.Accused == s.Id.Value) return "Чекає на суд громади";
        return w.Law.Cases.Any(c => c.Wronged == s.Id.Value) ? "Суд колись покарав цю людину безвинно" : "";
    }

    /// <summary>Our own people under lock, for the panel of a stockade.</summary>
    public static string Ward(GameWorld w, Simulation.Buildings.BuildingId id)
    {
        var own = w.Law.Jailed.Where(x => x.Value.Prison == id.Value).Select(x => (Settler: w.GetSettler(new SettlerId(x.Key)), x.Value.Until)).Where(x => x.Settler is not null).ToList();
        return own.Count == 0 ? "" : "\nСвої, за вироком громади: " + string.Join(", ", own.Select(x => $"{x.Settler!.Name} (ще ≈{Math.Max(1, x.Until - w.Day):0} дн.)"));
    }
}
