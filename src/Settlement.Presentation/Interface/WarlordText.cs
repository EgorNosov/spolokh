using Settlement.Core.Defs;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>The warlord in words (stage "New troops", Д4), and the heads of monsters on the barracks.</summary>
public static class WarlordText
{
    /// <summary>"удар +15%": what a temper gives to those beside a warlord.</summary>
    public static string Gives(TemperDef t) => string.Join(", ", new[]
    {
        t.Strike > 1 ? $"удар +{(t.Strike - 1) * 100:0}%" : "",
        t.Harm < 1 ? $"шкода −{(1 - t.Harm) * 100:0}%" : "",
        t.Holds < 1 ? $"страх −{(1 - t.Holds) * 100:0}%" : "",
    }.Where(x => x.Length > 0));

    /// <summary>What the army panel says: who leads it all, who may, or why nobody yet.</summary>
    public static string Of(GameWorld w)
    {
        var rules = WarlordRules.Settings(w);
        if (!rules.Enabled || !w.Settlers.Any(s => s.IsSoldier) && w.Warlord is null) return "";
        if (w.Warlord is { } lord)
        {
            var temper = WarlordRules.Temper(w, lord.Temper);
            var chief = WarlordRules.Of(w);
            var gear = rules.Pieces.Where(p => chief is not null && LeaderRules.PieceOf(chief, p) is not null).Select(p => GearRules.NameOf(w, p.Gear).ToLowerInvariant()).ToList();
            return $"Полководець: {lord.Name}, {temper.Name.ToLowerInvariant()}. Хто б'ється ближче ніж за {rules.Near:0} м від нього: {Gives(temper)}." + (gear.Count > 0 ? $" Має: {string.Join(", ", gear)}." : "");
        }
        if (w.WarlordBids.Count > 0) return "Військо просить полководця. Кого поставите, той вестиме його до кінця:";
        if (w.Day < w.WarlordNotBefore) return $"Полководця немає. За новим військо піде не раніше ніж за {w.WarlordNotBefore - w.Day} дн.";
        if (!WarlordRules.IsArmy(w)) return $"Полководця просить велике військо: від {rules.Squads} загонів.";
        return $"Полководця ще немає з кого вибрати: треба, щоб один солдат вистояв у {rules.Battles} боях, а ще хтось у {rules.OtherBattles}.";
    }

    /// <summary>The button that chooses one of them.</summary>
    public static string Bid(GameWorld w, WarlordBid bid) =>
        w.GetSettler(new SettlerId(bid.Settler)) is { } s ? $"{ClanRules.KnownAs(w, s)}: {WarlordRules.Temper(w, bid.Temper).Name.ToLowerInvariant()} (боїв {s.Battles})" : "";

    public static string About(GameWorld w, WarlordBid bid)
    {
        var rules = WarlordRules.Settings(w);
        return $"Поруч із ним, до {rules.Near:0} м: {Gives(WarlordRules.Temper(w, bid.Temper))}. На штурмі так само.\nСам стане міцнішим на {(rules.Hp - 1) * 100:0}% і битиме сильніше на {(rules.Power - 1) * 100:0}%.\n" +
               $"Якщо загине, дух упаде в усього війська, а нового не буде {rules.MourningDays} дн.";
    }

    /// <summary>What the warlord's armour or weapon gives and costs, and why it cannot be ordered.</summary>
    public static string Piece(GameWorld w, Squad? squad, LeaderPiece piece)
    {
        if (GearRules.Def(w, piece.Gear) is not { } def) return "";
        var shop = w.Defs.Building(piece.Building).Name;
        var why = !LeaderRules.HasShop(w, piece) ? $"\nСпершу поставте: {shop}"
            : squad is not null && LeaderRules.Owner(w, squad, piece) is { } owner && !LeaderRules.Suits(w, owner, piece) ? "\nВін не б'ється зброєю, яку можна замінити"
            : squad is not null && !squad.Orders.Contains(piece.Gear) && LeaderRules.Refuses(w, squad, piece) == PlacementError.NotEnoughResources ? "\nБракує матеріалу" : "";
        return $"{(def.Armour > 0 ? $"Захист +{def.Armour:0.#}, удар" : "Удар")} +{(def.Power - 1) * 100:0}%.\nРобить {shop.ToLowerInvariant()}: {string.Join(", ", piece.Cost.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"))}." + why;
    }

    /// <summary>On the card of a soldier: the warlord, or one beside them.</summary>
    public static string Of(GameWorld w, Settler s)
    {
        if (WarlordRules.Over(w, s) is not { } temper) return WarlordRules.Is(w, s) ? "Полководець" : "";
        return WarlordRules.Is(w, s) ? $"Полководець, {temper.Name.ToLowerInvariant()}. Йому й тим, хто поруч: {Gives(temper)}" : $"Полководець поруч: {Gives(temper)}";
    }

    /// <summary>In the window of a march.</summary>
    public static string March(GameWorld w, IEnumerable<Settler> people) =>
        WarlordRules.Among(w, people) is { } t ? $" Веде полководець ({t.Name.ToLowerInvariant()}): {Gives(t)}." : "";

    /// <summary>What our warlord says of the march being planned (Д5); empty = there is no warlord.</summary>
    public static string Counsel(GameWorld w, double ours, double theirs)
    {
        if (WarlordRules.Advises(w, ours, theirs) is not { } advice || w.Warlord is not { } lord) return "";
        var (never, wait, go) = lord.Temper switch
        {
            "bold" => ("Навіть я туди не поліз би. Дайте більше людей.", "Ще кілька мечів, і вони побіжать. Готуймось швидше!", "Чого чекаємо? Ходімо, поки вони не чекають!"),
            "careful" => ("Там ми всі й ляжемо. Не поведу людей, поки не буде іншої ради.", "Ризик завеликий. Почекаймо, зберімо ще людей або сядьмо довшою облогою.", "Тепер можна йти: людей досить, більшість вернеться."),
            _ => ("Стояти вміємо, а здиратися на стіни такою силою — ні.", "Сили рівні. Вистоїмо, але дорого. Краще підсилитись.", "Загони тримаються, можна рушати."),
        };
        return $"{lord.Name} каже: «{advice switch { WarlordRules.Counsel.Go => go, WarlordRules.Counsel.Wait => wait, _ => never }}»";
    }

    /// <summary>On the card of an enemy who is a warlord or stands near one.</summary>
    public static string Of(GameWorld w, Enemy e) =>
        WarlordRules.Over(w, e) is not { } t ? "" : WarlordRules.Leads(w, e) ? $"Веде все військо, {t.Name.ToLowerInvariant()}: поруч із ним {Gives(t)}. Загине він — злякаються всі" : $"Їхній полководець поруч: {Gives(t)}";

    /// <summary>Heads of monsters brought home.</summary>
    public static string Heads(GameWorld w)
    {
        if (w.Heads.Count == 0) return "";
        var names = string.Join(", ", w.Heads.GroupBy(h => h.Kind).Select(g => w.Defs.Enemy(g.Key).Head + (g.Count() > 1 ? $" ×{g.Count()}" : "")));
        return $"Трофеї ловців: {names}. " + (HeadRules.Hung(w) > 0 ? $"Висять на казармі, настрій у всіх +{HeadRules.Mood(w) * 100:0}%. Або віддайте майстрові, тоді на стіні трофея не буде" : "Повісити їх ніде: потрібна казарма");
    }
}
