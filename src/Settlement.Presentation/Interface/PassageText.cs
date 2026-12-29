using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>Under a building about to be placed: whom it would wall in, and what becomes of the road below it.</summary>
public static class PassageText
{
    /// <summary>Empty when nobody is cut off.</summary>
    public static string Placement(GameWorld w, BuildingDef def, OrientedRect plot, BuildingId? moved = null)
    {
        var (closed, itself) = PassageRules.Check(w, def, plot, moved);
        var lines = new List<string>();
        if (closed.Count > 0)
        {
            var names = string.Join(", ", closed.Take(2).Select(b => WaterText.Title(w, b.Id) ?? w.Defs.Building(b.DefId).Name));
            lines.Add($"УВАГА! Закриє прохід: {names}" + (closed.Count > 2 ? $" і ще {closed.Count - 2}" : ""));
        }
        if (itself) lines.Add("УВАГА! Сюди люди не дійдуть");
        return string.Join("\n", lines);
    }

    /// <summary>Empty when no road lies there.</summary>
    public static string Roads(GameWorld w, BuildingDef def, OrientedRect plot) =>
        w.RoadsUnder(def, plot).Any() ? "Дорогу під будівлею буде прибрано" : "";
}
