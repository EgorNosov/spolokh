using System.Text;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of the herd (stage С5).</summary>
public static class LivestockText
{
    /// <summary>"Корова", "Бик", "Теля".</summary>
    public static string Kind(GameWorld w, Animal a, double now) =>
        !HerdRules.IsAdult(w, a, now) ? HerdRules.Def(w, a).Young : a.Sex == Sex.Male ? HerdRules.Def(w, a).Male : HerdRules.Def(w, a).Name;

    public static string Title(GameWorld w, Animal a, double now) => Kind(w, a, now) + (a.Name is null ? "" : " " + a.Name);

    /// <summary>In days of the calendar until the first year is over, then in years.</summary>
    public static string Age(GameWorld w, Animal a, double now)
    {
        var days = Math.Max(0, (int)HerdRules.AgeOf(a, now));
        var year = (int)w.Defs.Calendar.DaysPerYear;
        return days < year ? $"{days} дн." : AgeWords.Years(days / year);
    }

    public static string Doing(GameWorld w, Animal a) => a.Pen is null && w.Livestock.Animals.ContainsKey(a.Id) ? "загубилась, шукає загін" : a.Activity switch
    {
        AnimalActivity.Grazing => "пасеться",
        AnimalActivity.Walking => "іде",
        AnimalActivity.Lying => "лежить",
        _ => "стоїть",
    };

    /// <summary>The words under the title of a selected animal.</summary>
    public static string Of(GameWorld w, Animal a, double now)
    {
        var text = new StringBuilder();
        text.AppendLine($"Вік: {Age(w, a, now)} · {Doing(w, a)}");
        if (w.Livestock.Drover?.Offers.FirstOrDefault(o => o.Animal.Id == a.Id) is { } offer)
            text.AppendLine($"Продається: {Price(w, offer)}. Купити можна в панелі «Торгівля».");
        if (a.Due is { } due) text.AppendLine($"Чекає приплід: ≈{Math.Max(1, Math.Ceiling(due - now)):0} дн.");
        else if (!HerdRules.IsAdult(w, a, now)) text.AppendLine($"Виросте за {Math.Ceiling(HerdRules.Def(w, a).AdultDays - HerdRules.AgeOf(a, now)):0} дн.");
        if (a.Satiety <= 0.05) text.AppendLine("Голодує!");
        return text.ToString().TrimEnd();
    }

    public static string Price(GameWorld w, AnimalOffer offer) =>
        $"{w.Defs.Resource(w.Defs.Trade.Currency).Name} {offer.Coins} або {w.Defs.Resource(w.Defs.Livestock.Drover.Barter).Name} {offer.Grain}";

    /// <summary>"Паші довкола вистачить приблизно на 8 корів"; how much is left of it when it is grazed.</summary>
    public static string Around(GameWorld w, Vec2 at, double radius)
    {
        var kind = w.Defs.Livestock.Kinds[0];
        var (grass, room) = HerdRules.Around(w, at, radius);
        if (room < 1) return "Паші довкола немає: потрібні луки.";
        var heads = HerdRules.Feeds(w, at, radius, kind);
        var text = heads == 0 ? $"Паші довкола замало: не прогодує й однієї голови ({kind.Many})" : $"Паші довкола вистачить приблизно на {heads} {kind.Many}";
        return grass / room < 0.85 ? text + $"; зараз трави {grass / room * 100:0}%" : text;
    }

    /// <summary>The section of a pen: how full it is and who lives in it.</summary>
    public static string Herd(GameWorld w, Building pen, HerdingDef def, double now)
    {
        var text = new StringBuilder();
        var herd = HerdRules.HerdOf(w, pen.Id).ToList();
        text.AppendLine($"Місць зайнято: {HerdRules.PlacesTaken(w, pen.Id):0.#} з {w.PlacesOf(pen.Id):0.#} ({string.Join(", ", w.Defs.Livestock.Kinds.Select(k => $"{k.Name.ToLowerInvariant()} — {k.Room:0.#}"))})");
        if (herd.Count == 0) text.AppendLine("Порожньо. Худобу щоліта продає мандрівний пастух.");
        foreach (var kind in w.Defs.Livestock.Kinds)
        {
            var own = herd.Where(a => a.Kind == kind.Id).ToList();
            if (own.Count == 0) continue;
            text.AppendLine($"{kind.Name}: " + string.Join(", ", new[]
            {
                (own.Count(a => HerdRules.IsAdult(w, a, now) && a.Sex == Sex.Female), kind.Name.ToLowerInvariant()),
                (own.Count(a => HerdRules.IsAdult(w, a, now) && a.Sex == Sex.Male), kind.Male.ToLowerInvariant()),
                (own.Count(a => !HerdRules.IsAdult(w, a, now)), kind.Young.ToLowerInvariant()),
            }.Where(x => x.Item1 > 0).Select(x => $"{x.Item2} × {x.Item1}")));
            if (own.All(a => a.Sex == Sex.Female)) text.AppendLine($"  Приплоду не буде: немає самця ({kind.Male.ToLowerInvariant()}).");
            if (own.Count(a => a.Due is not null) is > 0 and var due) text.AppendLine($"  Чекають приплід: {due}");
            if (own.Any(a => a.Name is not null)) text.AppendLine("  Клички: " + string.Join(", ", own.Where(a => a.Name is not null).Select(a => a.Name)));
        }
        if (herd.Count > 0)
        {
            var hay = HayRules.Resource(w);
            text.AppendLine($"Сіно в яслах: {w.GetState(pen.Id)?.Input?.Amount(hay) ?? 0}; узимку з'їдають {HayRules.PerDay(w, pen.Id, now):0} на день");
        }
        text.AppendLine(w.BarnOf(pen.Id) > 0 ? "Є хлів: узимку тут тепло." : "Хліва немає: узимку худоба мерзне й більше їсть. Покращте загін.");
        text.Append(Around(w, pen.Position, def.Radius));
        return text.ToString();
    }
}
