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
        var share = stock / room;
        var word = share > 0.75 ? "вдосталь" : share > 0.5 ? "чимало" : share > 0.33 ? "мало, полюють довше" : "майже немає, дайте їй розплодитися";
        return $"Дичини довкола: {word} ({share * 100:0}%)";
    }
}
