using System.Text;
using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;
using Settlement.Simulation.Worgs;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of the great wolves (stage "New troops", Д7).</summary>
public static class WorgText
{
    public static string Kind(GameWorld w, Worg x) => WorgRules.IsGrown(w, x) ? x.Sex == Sex.Male ? "Лютововк" : "Лютововчиця" : "Цуценя лютововка";

    public static string Title(GameWorld w, Worg x) => $"{Kind(w, x)} {x.Name}";

    private static string Hunger(GameWorld w, Worg x) =>
        x.Hungry == 0 ? "ситий" : x.Hungry < WorgRules.Settings(w).Kills ? "голодний, скиглить" : x.Hungry < WorgRules.Settings(w).Bites ? "дуже голодний, ріже худобу" : "страшенно голодний, кидається на людей";

    private static string Tamed(GameWorld w, Worg x) => x.Tame >= 1 ? "приручений" : $"приручення {x.Tame * 100:0}%";

    private static string Doing(GameWorld w, Worg x) => x.Leaving ? "тікає до лісу" : x.Mourned is not null ? "сумує за вершником" : x.Hunter is { } id && w.GetSettler(new SettlerId(id)) is { } hunter ? $"полює: {hunter.Name}" : x.Mounted ? "під вершником" : x.Activity switch
    {
        WorgActivity.Fighting => "б'ється",
        WorgActivity.Running => "біжить",
        WorgActivity.Walking => w.Night ? "обходить село" : "ходить біля псарні",
        _ => "лежить",
    };

    /// <summary>The words under the title of a selected one.</summary>
    public static string Of(GameWorld w, Worg x)
    {
        var rules = WorgRules.Settings(w);
        var text = new StringBuilder();
        text.AppendLine($"Вік: {(int)(w.Day - x.Born)} дн. · {Doing(w, x)}");
        text.AppendLine($"{char.ToUpperInvariant(Hunger(w, x)[0])}{Hunger(w, x)[1..]} · {Tamed(w, x)}");
        if (x.Rider is { } id && w.GetSettler(new SettlerId(id)) is { } rider) text.AppendLine($"Вершник: {rider.Name}");
        else if (x.Mourned is not null) text.AppendLine($"Нікого не слухає ще ≈{Math.Max(1, (int)Math.Ceiling(x.MournsUntil - w.Day))} дн.");
        else if (WorgRules.Obeys(w, x)) text.AppendLine(x.HuntedDay >= 0 ? "Набігався на полюванні: цієї ночі не стерегтиме" : "Без вершника. Уночі стереже село");
        if (x.Rider is not null && x.Bond >= rules.Bond.Days) text.AppendLine("Прив'язався до свого вершника");
        if (!WorgRules.IsGrown(w, x)) text.AppendLine($"Виросте за {Math.Max(1, (int)Math.Ceiling(rules.GrownDays - (w.Day - x.Born)))} дн.");
        if (x.Tame < 1) text.AppendLine(x.Kennel is { } k && WorgRules.HasKeeper(w, k) ? "Його приручає псар" : "Приручати нікому: у псарні немає псаря");
        if (x.Due is { } due) text.AppendLine($"Чекає цуценят, ще ≈{Math.Max(1, (int)Math.Ceiling(due - w.Day))} дн.");
        if (x.Kennel is null) text.AppendLine("Не має місця в псарні");
        return text.ToString().TrimEnd();
    }

    /// <summary>On the panel of a kennel.</summary>
    public static string Kennel(GameWorld w, Building b)
    {
        var rules = WorgRules.Settings(w);
        var here = WorgRules.In(w, b.Id).ToList();
        var text = new StringBuilder();
        text.AppendLine($"Місць зайнято: {here.Count} з {w.Defs.Building(b.DefId).Kennel}");
        foreach (var x in here)
            text.AppendLine($"{Title(w, x)}: {Hunger(w, x)}, {(x.Rider is { } id && w.GetSettler(new SettlerId(id)) is { } r ? $"возить {r.Name}" : Tamed(w, x))}");
        text.AppendLine(WorgRules.DaysOfFood(w) is { } days ? $"Їдять {WorgRules.EatsPerDay(w):0.#} на день ({string.Join(", ", rules.Food.Select(r => w.Defs.Resource(r).Name.ToLowerInvariant()))}). Вистачить на {days:0} дн." : $"Порожньо. Цуценя продає {DiplomacyRules.Name(w, rules.Faction)}");
        if (here.Count > 0 && WorgRules.Room(w) == 0) text.AppendLine("Для цуценят місця немає");
        return text.ToString().TrimEnd();
    }

    /// <summary>The hint of the button at a hunter's lodge.</summary>
    public static string HuntHint(GameWorld w) =>
        $"Мисливець бере вільного лютововка: здобичі за раз на {(WorgRules.Settings(w).Hunt.Yield - 1) * 100:0}% більше.\nАле вночі після полювання вовк спить і села не стереже";

    /// <summary>On the card of a rider.</summary>
    public static string Rider(GameWorld w, Settler s) =>
        s.Soldier is not { } q || !w.Defs.Unit(q.Unit).Mount ? "" : WorgRules.Of(w, s) is not { } wolf ? "Без лютововка: ходить пішки, доки не з'явиться вільний"
            : q.Mounted ? $"Верхи: {wolf.Name}, удар ×{WorgRules.Settings(w).Power:0.##}" : $"Його лютововк: {wolf.Name}. Сяде, коли загін отримає наказ";
}
