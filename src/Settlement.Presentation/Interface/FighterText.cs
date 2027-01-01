using Settlement.Core.Defs;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Who is good against whom, in words (stage "New troops", Д3): under the buttons of the barracks, on the cards of soldiers and of enemies.</summary>
public static class FighterText
{
    /// <summary>Under the button that trains one.</summary>
    public static string Train(DefDatabase defs, UnitDef u, string? lockedBy = null)
    {
        var equipment = u.Equipment.Count == 0 ? "без спорядження" : string.Join(", ", u.Equipment.Select(kv => $"{defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"));
        return string.Join("\n", new[]
        {
            lockedBy is null ? $"Навчити: {equipment}" : $"Потрібна технологія: {lockedBy}. Спорядження: {equipment}",
            $"Сили {u.Hp:0}, атака {u.Attack:0}, захист {u.Defense:0}" + (u.Range > defs.Military.MeleeRange ? $", стріляє на {u.Range:0} м" : "") + (u.Pay > 0 ? $", плата {u.Pay} за сезон" : ", служить без плати"),
            Strengths(defs, u),
        }.Where(x => x.Length > 0));
    }

    /// <summary>"Проти вершників удар ×2. Проти людей ×0,65." Empty for one who is no better against anybody.</summary>
    public static string Strengths(DefDatabase defs, UnitDef u)
    {
        var parts = new List<string>();
        void Add(string how, IEnumerable<KeyValuePair<string, double>> kinds)
        {
            var list = kinds.Select(kv => $"{defs.Threats.Kinds.First(k => k.Id == kv.Key).Whom} ×{kv.Value:0.##}").ToList();
            if (list.Count > 0) parts.Add($"{how} {string.Join(", ", list)}");
        }
        var known = defs.Threats.Kinds.Select(k => k.Id).ToList();
        var ordered = u.Against.OrderBy(kv => known.IndexOf(kv.Key)).ToList();
        Add("Сильніший проти:", ordered.Where(kv => kv.Value > 1).OrderByDescending(kv => kv.Value));
        Add("Слабший проти:", ordered.Where(kv => kv.Value < 1));
        if (u.Shield is { } shield) parts.Add($"Щит знімає {shield.Arrows * 100:0}% шкоди від стріл із себе й тих, хто ближче ніж за {shield.Radius:0.#} м" + (shield.Wall is { } wall ? $". Від {wall.From} поруч під стрілами стають стіною щитів: шкода їм −{wall.Arrows * 100:0}%, але йдуть повільно" : ""));
        return string.Join("\n", parts);
    }

    /// <summary>On the card of a soldier in a wall of shields.</summary>
    public static string Wall(GameWorld w, Simulation.Population.Settler s) =>
        FighterRules.WallOf(w, s) is { } wall ? $"Стоїть у стіні щитів: стріли майже не беруть (−{wall.Arrows * 100:0}%), але йде повільно" : "";

    /// <summary>On the card of an enemy: what it is and who is good against it.</summary>
    public static string Weakness(DefDatabase defs, EnemyDef foe)
    {
        if (defs.Threats.Kinds.FirstOrDefault(k => k.Id == foe.Kind) is not { } kind || FighterRules.BestAgainst(defs, foe) is not { Count: > 0 } best) return "";
        return $"Це {kind.Name}. Добрі проти: {string.Join(", ", best.Select(u => u.Name.ToLowerInvariant()))}";
    }
}
