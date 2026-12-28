using System.Text;
using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of oxen, dung, the cart and cobbles (stage С5, Х4).</summary>
public static class OxText
{
    /// <summary>How well an ox is broken to the yoke and who its mate is; null for others.</summary>
    public static string? Of(GameWorld w, Animal a)
    {
        if (!a.Ox) return null;
        if (a.Retired) return "Старий віл на спочинку: відробив своє. Не працює, і під ніж його не дають.";
        if (!OxRules.IsReady(a)) return $"Привчається до ярма: {a.Trained * 100:0}%. Урок раз на день, ще ≈{Math.Ceiling((1 - a.Trained) * w.Defs.Livestock.Oxen.TrainDays - 1e-6):0} дн.";
        if (OxRules.MateOf(w, a) is not { } mate) return a.Pen is null ? "Привчений до ярма." : "Привчений до ярма. Потрібна пара: ще один віл у цьому загоні.";
        return $"У парі з волом {mate.Name}. Звикли одне до одного на {a.Bond * 100:0}%: орють у {OxRules.PloughPace(w, a.Bond):0.0} раза швидше, ніж сіяти руками.";
    }

    /// <summary>"теля молодих: Оксана й Данило"; null when it is the village's.</summary>
    public static string? Owners(GameWorld w, Animal a) =>
        HerdRules.Def(w, a).Guards > 0 ? OxRules.OwnersOf(w, a).FirstOrDefault() is { } friend ? $"Росте разом із дитиною: {friend.Name}. Удень ходить за нею слідом." : null :
        OxRules.OwnersOf(w, a).Select(s => s.Name).ToList() is { Count: > 0 } names ? "Весільний дарунок. Господарі: " + string.Join(" і ", names) : null;

    /// <summary>The lines of a pen: its heap and its oxen.</summary>
    public static string Pen(GameWorld w, BuildingId pen, HerdingDef def)
    {
        var text = new StringBuilder($"Гній: {w.GetState(pen)?.Dung ?? 0:0} з {def.Heap:0}. Його возять на поля під паром.");
        var oxen = HerdRules.HerdOf(w, pen).Where(a => a.Ox).ToList();
        if (oxen.Count == 0) return text.ToString();
        var pairs = OxRules.Pairs(w).Where(p => p.A.Pen == pen).ToList();
        text.Append($"\nВолів: {oxen.Count}");
        if (pairs.Count > 0) text.Append(", у парах: " + string.Join(", ", pairs.Select(p => $"{p.A.Name} і {p.B.Name} (звикли на {p.A.Bond * 100:0}%)")));
        if (oxen.Count(a => !a.Retired && !OxRules.IsReady(a)) is > 0 and var pupils) text.Append($", привчаються: {pupils}");
        if (oxen.Count(a => a.Retired) is > 0 and var old) text.Append($", на спочинку: {old}");
        return text.ToString();
    }

    /// <summary>What a fallow field would take; null when it needs none.</summary>
    public static string? Field(GameWorld w, FieldState field) =>
        OxRules.DungWanted(w, field) is > 0 and var units ? $"Гною треба: {units} (у загонах {w.Buildings.Sum(b => w.GetState(b.Id)?.Dung ?? 0):0})" : null;

    /// <summary>The section of a cart shed.</summary>
    public static string Shed(GameWorld w)
    {
        var rules = w.Defs.Livestock.Cart;
        var text = new StringBuilder($"Віз бере {rules.Load} одиниць, людина — {w.Defs.Population.CarryCapacity}.");
        var pairs = OxRules.Pairs(w).Count();
        text.Append(pairs == 0 ? "\nНемає пари волів. Двох бугаїв можна привчити в загоні, або купіть волів у мандрівного пастуха." : $"\nПар волів у селі: {pairs}. Навесні й восени вони спершу орють.");
        if (w.Climate.Wet > 0.3) text.Append($"\nБагно: без дороги віз іде в {1 + rules.MudOpen * w.Climate.Wet:0.0} раза повільніше, ґрунтовою — у {1 + rules.MudRoad * w.Climate.Wet:0.0}. На бруківці не грузне.");
        return text.ToString();
    }

    /// <summary>What a road is good for and what it takes.</summary>
    public static string Road(DefDatabase defs, RoadDef road)
    {
        var price = road.Cost.Count == 0 ? "нічого не коштує" : "на 10 м: " + string.Join(", ", road.Cost.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value * 10:0.#}"));
        return $"{road.Name}: ходять у {road.SpeedMultiplier:0.##} раза швидше, {price}. " + (road.Paved ? "Віз не грузне після дощу. Можна класти поверх ґрунтової. Камінь носять і викладають люди без роботи; доки не скінчать, це звичайна ґрунтова дорога." : "Після дощу розкисає, і віз грузне.");
    }
}
