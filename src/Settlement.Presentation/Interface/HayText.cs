using System.Text;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of hay (stage С5, Х2).</summary>
public static class HayText
{
    /// <summary>For the bar at the top: "Сіно: 120/260"; empty while nobody eats hay.</summary>
    public static string Short(GameWorld w, HayOutlook o) => o.Need == 0 ? "" : $"{w.Defs.Resource(HayRules.Resource(w)).Name}: {o.Have}/{o.Need}";

    /// <summary>It is short of hay and there is little time left, or none.</summary>
    public static bool IsPressing(GameWorld w, HayOutlook o) => o.Missing > 0 && o.DaysToWinter <= w.Defs.Seasons.First(s => s.Growth > 0).Days;

    public static string Explain(GameWorld w, HayOutlook o)
    {
        var text = new StringBuilder();
        text.AppendLine(o.DaysToWinter == 0 ? $"До весни худобі й коням треба ще {o.Need} сіна, є {o.Have}." : $"На зиму худобі й коням треба {o.Need} сіна, є {o.Have}. До зими {o.DaysToWinter} дн.");
        if (o.Drying > 0) text.AppendLine($"Сохне в копицях на луці: {o.Drying}. Дощ може його зіпсувати.");
        if (HayLoanRules.Owed(w) is > 0 and var owed) text.AppendLine($"Повернути сусідам: {owed}.");
        if (o.Missing <= 0) text.AppendLine("Вистачить, якщо стадо не виросте.");
        else if (o.DaysToWinter == 0) text.AppendLine($"Бракує {o.Missing}: частина стада загине з голоду.");
        else text.AppendLine($"Бракує {o.Missing}. Косять улітку й восени, у сіннику мають бути люди й місце.");
        var heads = w.Livestock.Animals.Values.Count(a => a.Pen is not null);
        if (o.Missing > 0 && heads > 0 && o.Need > 0)
            text.AppendLine($"Цього сіна стане приблизно на {heads * (o.Have + o.Drying) / o.Need} з {heads} голів. У загоні можна сказати, скільки лишити: зайвих заріжуть восени.");
        var bare = w.Buildings.Count(b => w.PlacesOf(b.Id) > 0 && w.BarnOf(b.Id) <= 0 && HerdRules.HerdOf(w, b.Id).Any());
        if (bare > 0) text.AppendLine($"Без хліва худоба їсть на {(w.Defs.Livestock.Cold.Eats - 1) * 100:0}% більше й хворіє від морозу: покращте загін.");
        return text.ToString().TrimEnd();
    }

    /// <summary>What the mowers of a hay barn find around it.</summary>
    public static string Around(GameWorld w, HarvestDef harvest, Vec2 at)
    {
        var hay = HayRules.Around(w, at, harvest.Radius);
        return hay < harvest.AmountPerTrip * 10 ? $"Трави на сіно поруч мало: {hay}" : $"Трави на сіно поруч: {hay}";
    }
}
