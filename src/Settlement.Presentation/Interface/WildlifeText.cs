using Settlement.Core.Geometry;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of the game around a hunter's lodge.</summary>
public static class WildlifeText
{
    /// <summary>"Дичини довкола: вдосталь (90%)"; where there is no forest it says so.</summary>
    public static string Around(GameWorld w, Vec2 at, double radius)
    {
        var (stock, room) = WildlifeRules.Around(w, at, radius);
        if (room < 1) return "Дичини довкола немає: потрібен ліс.";
        return $"Дичини довкола: {Word(stock / room, "полюють")} ({stock / room * 100:0}%)";
    }

    /// <summary>"Риби довкола: чимало (62%)"; away from the water it says so.</summary>
    public static string Fish(GameWorld w, Vec2 at, double radius)
    {
        if (!FishRules.Banks(w, at, radius).Any()) return "Риби довкола немає: потрібна річка чи озеро поруч.";
        var (stock, room) = WildlifeRules.Around(w, at, radius, WildlifeRules.Fish(w));
        return room < 1 ? "Риби довкола майже немає: води замало." : $"Риби довкола: {Word(stock / room, "ловлять")} ({stock / room * 100:0}%)";
    }

    private static string Word(double share, string work) =>
        share > 0.75 ? "вдосталь" : share > 0.5 ? "чимало" : share > 0.33 ? $"мало, {work} довше" : "майже немає, дайте їй розплодитися";
}
