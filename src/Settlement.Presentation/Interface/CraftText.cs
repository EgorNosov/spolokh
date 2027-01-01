using Settlement.Core.Defs;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Words about what workshops make of the trophies of monsters (stage "New troops", Д5).</summary>
public static class CraftText
{
    /// <summary>On the button: what is made of it and for what, or that it is being made.</summary>
    public static string Order(GameWorld w, CraftDef x) => CraftRules.IsOrdered(w, x)
        ? $"Не робити: {x.Name.ToLowerInvariant()}"
        : $"Зробити: {x.Name.ToLowerInvariant()} ({string.Join(", ", x.Cost.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"))})";

    public static string About(GameWorld w, CraftDef x)
    {
        var shop = w.Defs.Building(x.Building).Name;
        var state = CraftRules.IsOrdered(w, x) ? $"Майстер візьметься до роботи: {shop}. Доки не готово, трофей можна повернути на стіну."
            : !CraftRules.HasShop(w, x) ? $"Спершу потрібна будівля: {shop}."
            : CraftRules.Refuses(w, x) != Settlement.Simulation.World.PlacementError.None ? "Бракує матеріалів на складі."
            : $"Робить {shop}. Трофей ({w.Defs.Enemy(x.From).Head}) зніметься зі стіни назавжди.";
        return $"{x.About}.\n{state}";
    }

    /// <summary>What the village keeps of them; empty = nothing.</summary>
    public static string Relics(GameWorld w) =>
        w.Relics.Count == 0 ? "" : "Обереги села: " + string.Join("; ", w.Relics.Select(id => CraftRules.Def(w, id)).OfType<CraftDef>().Select(x => $"{x.Name.ToLowerInvariant()} ({x.About.ToLowerInvariant()})"));
}
