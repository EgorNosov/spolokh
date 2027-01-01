using System.Text;
using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of pigs, hens and dogs about the houses, and of a road that is being cobbled (stage С5, Х5).</summary>
public static class YardText
{
    /// <summary>The section of a house: who lives in the yard, what they eat and what waits there; empty when there is nobody.</summary>
    public static string Of(GameWorld w, BuildingId home, double now)
    {
        var text = new StringBuilder();
        var own = HerdRules.HerdOf(w, home).Where(a => YardRules.IsYard(w, a)).ToList();
        foreach (var kind in w.Defs.Livestock.Yarded)
        {
            var all = own.Where(a => a.Kind == kind.Id).ToList();
            if (all.Count == 0) continue;
            text.AppendLine($"{kind.Name}: " + string.Join(", ", all.GroupBy(a => LivestockText.Title(w, a, now).ToLowerInvariant()).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Count() == 1 && all.Count == 1 ? LivestockText.Title(w, all[0], now) : $"{(g.First().Name is null ? g.Key : LivestockText.Title(w, g.First(), now))} × {g.Count()}")));
        }
        var state = w.GetState(home)!;
        if (own.Count > 0)
        {
            text.AppendLine($"Решток у дворі: {state.Scraps:0.0}, на день треба ≈{YardRules.Wants(w, home, now):0.0}. Рештки лишаються від людської їжі.");
            if (own.Any(a => a.Satiety < 0.15)) text.AppendLine("Двір голодує: бракує решток, а зайвого зерна немає.");
        }
        if (state.Output is { Total: > 0 } larder)
            text.AppendLine("Чекає на склад: " + string.Join(", ", larder.Contents.Where(kv => kv.Value > 0).Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}")));
        return text.ToString().TrimEnd();
    }

    /// <summary>The words under the title of an animal of a yard.</summary>
    public static string Animal(GameWorld w, Animal a, double now)
    {
        var kind = HerdRules.Def(w, a);
        var text = new StringBuilder();
        if (kind.Guards > 0) text.AppendLine(HerdRules.IsAdult(w, a, now) ? $"Уночі чує чужих за {kind.Guards:0} м і гавкає." : "Ще мале, села не стереже.");
        if (kind.Eggs > 0 && a.Sex == Sex.Female && HerdRules.IsAdult(w, a, now)) text.AppendLine(w.Season.Growth <= 0 ? "Узимку несеться рідко." : $"Несе ≈{kind.Eggs * a.Satiety:0.0} яйця на день.");
        if (a.Pen is { } home && w.GetState(home) is { } state) text.AppendLine($"Їсть рештки, у дворі їх {state.Scraps:0.0}.");
        if (YardRules.Doomed(w, now).Contains(a)) text.AppendLine(HerdGoods.IsSlaughterTime(w) ? "Скоро заріжуть." : "Заріжуть восени.");
        return text.ToString().TrimEnd();
    }

    /// <summary>The roads that wait for stones; null when all are done.</summary>
    public static string? Paving(GameWorld w)
    {
        var works = w.RoadWorks().ToList();
        if (works.Count == 0) return null;
        var (needed, laid) = (works.Sum(x => x.Work.Needed), works.Sum(x => x.Work.Laid));
        var goods = w.Defs.Resource(works[0].Work.Resource).Name.ToLowerInvariant();
        return $"Мостять бруківку: викладено {laid} з {needed} ({goods})" + (w.StockTotal(works[0].Work.Resource) == 0 ? $". Чекають: на складах немає ({goods})" : "");
    }
}
