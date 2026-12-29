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
        a.Ox ? HerdRules.Def(w, a).Ox : !HerdRules.IsAdult(w, a, now) ? HerdRules.Def(w, a).Young : a.Sex == Sex.Male ? HerdRules.Def(w, a).Male : HerdRules.Def(w, a).Name;

    public static string Title(GameWorld w, Animal a, double now) => Kind(w, a, now) + (a.Name is null ? "" : " " + a.Name);

    /// <summary>In days of the calendar until the first year is over, then in years.</summary>
    public static string Age(GameWorld w, Animal a, double now)
    {
        var days = Math.Max(0, (int)HerdRules.AgeOf(a, now));
        var year = (int)w.Defs.Calendar.DaysPerYear;
        return days < year ? $"{days} дн." : AgeWords.Years(days / year);
    }

    public static string Doing(GameWorld w, Animal a) => a.Pen is null && w.Livestock.Animals.ContainsKey(a.Id) ? YardRules.IsYard(w, a) ? "лишилось без двору" : "загубилась, шукає загін" : a.DrivenBy is not null ? "її женуть грабіжники!" : a.Rooting is not null ? "риє поле з голоду" : a.Activity switch
    {
        AnimalActivity.Grazing => YardRules.IsYard(w, a) ? "порпається у дворі" : "пасеться",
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
        if (OxText.Of(w, a) is { } ox) text.AppendLine(ox);
        if (OxText.Owners(w, a) is { } owners) text.AppendLine(owners);
        if (a.Due is { } due) text.AppendLine($"Чекає приплід: ≈{Math.Max(1, Math.Ceiling(due - now)):0} дн.");
        else if (!HerdRules.IsAdult(w, a, now)) text.AppendLine($"Виросте за {Math.Ceiling(HerdRules.Def(w, a).AdultDays - HerdRules.AgeOf(a, now)):0} дн.");
        if (HerdGoods.InMilk(w, a, now)) text.AppendLine($"Дійна: молоко ще ≈{Math.Ceiling(a.MilkUntil - now):0} дн., у вимені {a.Milk:0.#}");
        else if (a.Sex == Sex.Female && HerdRules.Def(w, a).Milk > 0 && HerdRules.IsAdult(w, a, now)) text.AppendLine("Молока немає: буде після отелення.");
        if (HerdRules.Def(w, a).Wool > 0) text.AppendLine(HerdGoods.IsShorn(w, a) ? $"Вовна відросла на {a.Fleece * 100:0}%" : "Вовна відросла: стрижуть навесні й восени.");
        if (HerdGoods.Yield(w, a, now) is var (meat, hides, tallow) && meat + hides > 0 && !a.Retired)
            text.AppendLine($"Під ніж: м'ясо {meat}, шкури {hides}" + (tallow > 0 ? $", лій {tallow}" : ""));
        if (YardRules.IsYard(w, a) && YardText.Animal(w, a, now) is { Length: > 0 } yard) text.AppendLine(yard);
        if (a.Pen is { } home && HerdGoods.Surplus(w, home, now).Contains(a)) text.AppendLine(HerdGoods.IsSlaughterTime(w) ? "Зайва: скоро заріжуть." : "Зайва: заріжуть восени.");
        if (MurrainRules.IsSick(a)) text.AppendLine($"Хвора на мор, ще ≈{Math.Ceiling(a.Sick):0} дн. Молока, приплоду й роботи від неї не буде." + (HerdGoods.IsCulled(w, a) ? " Пастух її заб'є." : a.CareLeft > 0 ? " Травниця дала їй трави: одужує швидше." : ""));
        if (a.Pen is { } bell && HerdRules.HasBell(w, bell) && HerdRules.LeaderOf(w, bell)?.Id == a.Id) text.AppendLine("Ватажок: на шиї дзвіночок, і стадо йде за нею додому швидше.");
        if (a.Satiety <= 0.05) text.AppendLine("Голодує!");
        return text.ToString().TrimEnd();
    }

    /// <summary>The sick of a pen, or what may bring the murrain there; null when there is nothing to fear.</summary>
    public static string? Murrain(GameWorld w, BuildingId pen)
    {
        if (!HerdRules.HerdOf(w, pen).Any()) return null;
        var why = string.Join(" і ", new[] { MurrainRules.IsCrowded(w, pen) ? "тісно" : "", MurrainRules.IsDirty(w, pen) ? "брудно" : "" }.Where(x => x.Length > 0));
        if (MurrainRules.SickIn(w, pen) is > 0 and var sick) return $"Мор! Хворих: {sick}." + (why.Length > 0 ? $" У загоні {why}, тож він поширюється швидше." : "");
        return why.Length == 0 ? null : $"У загоні {why}: може початися мор. " + (MurrainRules.IsCrowded(w, pen) ? "Лишіть менше голів або поставте ще загін." : "Пастух вигребе гній, коли матиме час.");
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
        text.AppendLine($"Місць зайнято: {HerdRules.PlacesTaken(w, pen.Id):0.#} з {w.PlacesOf(pen.Id):0.#} ({string.Join(", ", w.Defs.Livestock.Herded.Select(k => $"{k.Name.ToLowerInvariant()} — {k.Room:0.#}"))})");
        if (herd.Count == 0) text.AppendLine("Порожньо. Худобу щоліта продає мандрівний пастух.");
        foreach (var kind in w.Defs.Livestock.Herded)
        {
            var own = herd.Where(a => a.Kind == kind.Id).ToList();
            if (own.Count == 0) continue;
            text.AppendLine($"{kind.Name}: " + string.Join(", ", new[]
            {
                (own.Count(a => HerdRules.IsAdult(w, a, now) && a.Sex == Sex.Female), kind.Name.ToLowerInvariant()),
                (own.Count(a => OxRules.IsSire(w, a, now)), kind.Male.ToLowerInvariant()),
                (own.Count(a => !HerdRules.IsAdult(w, a, now)), kind.Young.ToLowerInvariant()),
            }.Where(x => x.Item1 > 0).Select(x => $"{x.Item2} × {x.Item1}")));
            if (own.Any(a => a.Sex == Sex.Female) && own.All(a => a.Sex == Sex.Female || a.Ox)) text.AppendLine($"  Приплоду не буде: немає самця ({kind.Male.ToLowerInvariant()}).");
            if (own.Count(a => a.Due is not null) is > 0 and var due) text.AppendLine($"  Чекають приплід: {due}");
            if (own.Any(a => a.Name is not null)) text.AppendLine("  Клички: " + string.Join(", ", own.Where(a => a.Name is not null).Select(a => a.Name)));
        }
        if (herd.Count > 0)
        {
            var hay = HayRules.Resource(w);
            if (herd.Count(a => HerdGoods.InMilk(w, a, now)) is > 0 and var milked) text.AppendLine($"Дійних корів: {milked}, молока на день ≈{herd.Where(a => HerdGoods.InMilk(w, a, now)).Sum(a => HerdRules.Def(w, a).Milk * a.Satiety):0}");
            if (HerdGoods.Surplus(w, pen.Id, now) is { Count: > 0 } spare)
                text.AppendLine($"Зайвих голів: {spare.Count} ({(HerdGoods.IsSlaughterTime(w) ? "ріжуть зараз" : "заріжуть восени")}), це м'ясо {spare.Sum(a => HerdGoods.Yield(w, a, now).Meat)} і шкури {spare.Sum(a => HerdGoods.Yield(w, a, now).Hides)}");
            text.AppendLine($"Сіно в яслах: {w.GetState(pen.Id)?.Input?.Amount(hay) ?? 0}; узимку з'їдають {HayRules.PerDay(w, pen.Id, now):0} на день");
        }
        if (Murrain(w, pen.Id) is { } murrain) text.AppendLine(murrain);
        text.AppendLine(OxText.Pen(w, pen.Id, def));
        text.AppendLine(w.BarnOf(pen.Id) > 0 ? "Є хлів: узимку тут тепло." : "Хліва немає: узимку худоба мерзне й більше їсть. Покращте загін.");
        text.Append(Around(w, pen.Position, def.Radius));
        return text.ToString();
    }
}
