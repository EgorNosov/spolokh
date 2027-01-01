using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the panels tell of hunger, thefts and the larder for the poor (stage С8).</summary>
public static class LawText
{
    /// <summary>Less than this many days of hunger is not worth a word.</summary>
    private const double Worth = 0.3;

    public static string Of(GameWorld w, Settler s)
    {
        var lines = new List<string>();
        if (LawRules.WantOf(w, s) is >= Worth and var want) lines.Add($"{(s.Sex == Core.Defs.Sex.Female ? "Натерпілася" : "Натерпівся")} голоду: {want:0.#} дн.");
        foreach (var x in LawRules.KnownOf(w, s).TakeLast(2))
            lines.Add($"Крадіжка, день {x.Day + 1}: {w.Defs.Resource(x.Resource).Name} {x.Amount}{(x.ForChildren ? ", для голодних дітей" : "")}. Свідок: {x.WitnessName}.");
        return string.Join("\n", lines);
    }

    /// <summary>What is known to lie hidden in a house; nothing while the thief is unknown.</summary>
    public static string House(GameWorld w, BuildingId house)
    {
        var hoard = LawRules.HoardIn(w, house);
        return hoard.Count == 0 || !w.Law.Cases.Any(x => x.House == house.Value && x.Hidden && LawRules.IsKnown(x)) ? ""
            : $"Схована крадена їжа: {string.Join(", ", hoard.Select(x => $"{w.Defs.Resource(x.Key).Name} {x.Value}"))}";
    }

    public static string Larder(GameWorld w) => w.Law.Larder == 0 ? "немає" : $"{w.Law.Larder}";

    public static string LarderHint(GameWorld w) =>
        "Комора для бідних: останню їжу громади лишають тим, хто вже не може чекати, насамперед дітям, хворим і пораненим. Решта їдять, коли зовсім зголодніють. Ніхто довго не голодує, тож і красти не йдуть, але настрій гірший."
        + (w.Law.Larder > 0 ? $" Відкладено {w.Law.Larder} із тієї їжі, що показано вгорі." : "");
}
