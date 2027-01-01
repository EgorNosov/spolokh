using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Weapons, banners and duels in words (stage С7, К2).</summary>
public static class GearText
{
    private static string Name(GameWorld w, string item) => GearRules.NameOf(w, item).ToLowerInvariant();

    /// <summary>What the army panel says of a squad's gear; nothing while it is good.</summary>
    public static string Of(GameWorld w, Squad squad)
    {
        var worn = squad.Members.Select(w.GetSettler).OfType<Settler>().Count(s => s.Soldier!.Gear.Any(g => GearRules.IsWorn(w, g)));
        return (squad.Banner ? "; з прапором" : "") + (worn > 0 ? $"; спорядження зношене у {worn}" : "");
    }

    /// <summary>What a soldier carries and how good it is.</summary>
    public static string Of(GameWorld w, Settler s)
    {
        if (s.Soldier is not { } soldier) return "";
        var lines = new List<string>();
        if (soldier.Gear.Count > 0)
            lines.Add("Спорядження: " + string.Join(", ", soldier.Gear.Select(g => $"{Name(w, g.Item)}{(g.Name is { } called ? $" «{called}»" : "")} {g.Condition * 100:0}%{(GearRules.IsWorn(w, g) ? " (зношено)" : "")}")));
        var (attack, defense) = (1 - GearRules.Attack(w, s), 1 - GearRules.Defense(w, s));
        var less = new List<string>();
        if (LeaderRules.PieceOf(w, s) is not null) lines.Add($"Обладунок командира: захист +{GearRules.Armour(w, s):0.#}, удар сильніший");
        if (LeaderRules.PieceOf(s, LeaderRules.Settings(w).Weapon) is { } arm) lines.Add($"{GearRules.NameOf(w, arm.Item)}: удар сильніший");
        foreach (var piece in WarlordRules.Settings(w).Pieces)
            if (LeaderRules.PieceOf(s, piece) is { } own) lines.Add($"{GearRules.NameOf(w, own.Item)}: {(GearRules.Def(w, own.Item)!.Armour > 0 ? $"захист +{GearRules.Armour(w, s):0.#}, " : "")}удар сильніший");
        if (attack > 0.005) less.Add($"удар −{attack * 100:0}%");
        if (defense > 0.005 && w.Defs.Unit(soldier.Unit).Defense > 0) less.Add($"захист −{defense * 100:0}%");
        if (less.Count > 0) lines.Add($"Через знос: {string.Join(", ", less)}. Лагодять у майстерні, коли солдат удома й не на посту");
        if (w.Squads.GetValueOrDefault(soldier.Squad) is { Banner: true } squad && squad.Bearer == s.Id.Value) lines.Add("Несе прапор загону: хто його бачить, той б'ється краще й менше боїться");
        return string.Join("\n", lines);
    }

    /// <summary>Worn things at home, for the panel of a barracks.</summary>
    public static string Chest(GameWorld w)
    {
        // The leader's armour as good as new waits for its leader, not for the smith.
        var worn = w.WornGear.Where(g => !GearRules.IsOrdered(w, g.Item) || g.Condition < GearRules.Settings(w).AsNewFrom).ToList();
        if (worn.Count == 0) return "";
        return "Зношене чекає на майстра: " + string.Join(", ", worn.GroupBy(g => g.Item).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{Name(w, g.Key)} ×{g.Count()}"));
    }

    /// <summary>What a workshop has to mend; empty for others.</summary>
    public static string Shop(GameWorld w, Building b)
    {
        var lines = new List<string>();
        foreach (var item in GearRules.MadeIn(w, b.DefId).Distinct())
            if (GearRules.Def(w, item) is { } def)
            {
                var waiting = GearRules.ToMend(w, item).Count;
                lines.Add($"Лагодить: {Name(w, item)}, {string.Join(", ", def.Mend.Select(kv => $"{kv.Value} {w.Defs.Resource(kv.Key).Name.ToLowerInvariant()}"))} на {def.Pieces} шт. " + (waiting > 0 ? $"Чекає ремонту: {waiting}" : "Зараз лагодити нічого"));
            }
        if (LeaderRules.HasOrder(w, b.DefId)) lines.Add($"Замовлено для командирів: {w.Squads.Values.Sum(q => q.Orders.Count(o => LeaderRules.Def(w, o)?.Building == b.DefId))}");
        return string.Join("\n", lines);
    }

    /// <summary>What the player is asked when a commander is called out.</summary>
    public static string Call(GameWorld w, Duel duel)
    {
        if (w.GetSettler(new SettlerId(duel.Champion)) is not { } ours || w.GetEnemy(duel.Chief) is not { } chief) return "";
        var odds = DuelRules.Odds(w, ours, chief);
        var chance = odds switch { >= 1.6 => "наш значно сильніший", >= 1.15 => "наш трохи сильніший", >= 0.85 => "сили рівні", >= 0.6 => "отаман сильніший", _ => "отаман значно сильніший" };
        return $"Отаман кличе на поєдинок: {ClanRules.FullName(w, ours)}. На око: {chance}.\n" +
               "Б'ються, доки хтось не ослабне. Програє отаман — його ватага злякається, а то й піде додому без бою. Програє наш — злякається загін. Поки вони б'ються, решта чекає.";
    }

    /// <summary>Seconds left to answer, in words.</summary>
    public static string Left(Duel duel) => $"Чекає відповіді: {Math.Max(0, duel.Left):0} с";
}
