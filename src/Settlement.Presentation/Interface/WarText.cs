using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Wages, weariness, veterans, the fallen and named weapons in words (stage С7, К4).</summary>
public static class WarText
{
    /// <summary>What the army costs and whether there is enough for it.</summary>
    public static string Pay(GameWorld w)
    {
        var (wages, debt) = (WarRules.Wages(w), WarRules.Debt(w));
        if (wages == 0) return "";
        var have = w.StockTotal(w.Defs.Trade.Currency);
        return $"Плата щосезону: {wages} монет, через {WarRules.DaysToPay(w)} дн. (є {have}{(have < wages + debt ? ", замало!" : "")})"
            + (debt > 0 ? $"\nСолдатам винні: {debt} монет. Дух у них нижчий, а після {w.Defs.Military.Pay.LeavesAfter} сезонів без плати складуть зброю" : "");
    }

    /// <summary>How weary of war the settlement is; empty while nobody feels it.</summary>
    public static string Weary(GameWorld w)
    {
        if (WarRules.Felt(w) <= 0) return "";
        return $"Втома від війни: {w.Weariness * 100:0}%. Настрій усіх −{WarRules.MoodLoss(w) * 100:0}%, дух солдатів −{WarRules.SpiritLoss(w) * 100:0}%. Минає з часом{(WarRules.HasStone(w) ? "" : ", швидше біля каменя пам'яті")}";
    }

    public static string Army(GameWorld w) => string.Join("\n", new[] { Pay(w), Weary(w) }.Where(x => x.Length > 0));

    private static string Arms(GameWorld w, GearPiece g) =>
        $"{w.Defs.Resource(g.Item).Name} «{g.Name}»{(g.Deed is { } deed ? $", названа {deed}" : "")}{(g.From is { } from ? $". Спадок: {from}" : "")}";

    /// <summary>What the panel of a person says of all this.</summary>
    public static string Of(GameWorld w, Settler s)
    {
        var lines = new List<string>();
        if (VeteranRules.IsVeteran(w, s)) lines.Add($"Ветеран, боїв: {s.Battles}{(s.IsSoldier ? $" (удар +{(VeteranRules.Strike(w, s) - 1) * 100:0}%)" : ". Вчить новобранців")}");
        else if (s.Battles > 0) lines.Add($"Боїв за плечима: {s.Battles}");
        if (s.Soldier is { Drilled: true }) lines.Add("Навчений ветераном: менше боїться");
        if (NamedArms.Of(s) is { } arms) lines.Add(Arms(w, arms) + (s.IsSoldier ? "" : ". Висить удома"));
        if (s.Soldier is { Unpaid: > 0 } owed) lines.Add($"Без плати сезонів: {owed.Unpaid}, дух нижчий на {WarRules.Grudge(w, s) * 100:0}%");
        if (WarRules.HasSpoils(w, s)) lines.Add("Має свою частку здобичі: веселіший і сміливіший");
        if (s.Charm is { } charm) lines.Add($"Носить оберіг, дарунок з дому ({charm.Name}): менше боїться");
        if (s.Keepsake is { } fallen) lines.Add($"Береже оберіг, що повернувся з війни: {fallen}");
        return string.Join("\n", lines);
    }

    /// <summary>The names on the stone, the last ones first.</summary>
    public static string Stone(GameWorld w, int most = 12)
    {
        if (w.Fallen.Count == 0) return "Імен ще немає. Хай так і буде.";
        var lines = w.Fallen.AsEnumerable().Reverse().Take(most)
            .Select(x => $"{x.Name}, день {x.Day + 1}: {(x.Town is { } town ? $"похід на {town}" : Chronicle.CauseName(w, x.Cause))}").ToList();
        if (w.Fallen.Count > most) lines.Add($"…і ще {w.Fallen.Count - most}");
        return $"Полягло: {w.Fallen.Count}\n" + string.Join("\n", lines);
    }
}
