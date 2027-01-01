using Settlement.Core.Geometry;
using Settlement.Simulation.Climate;

namespace Settlement.Simulation.World;

/// <summary>Where fishers stand and what is before them (stage С5, Х3). The fish themselves are reckoned by <see cref="WildlifeRules"/>.</summary>
public static class FishRules
{
    private static readonly (int X, int Y)[] Ways = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>Dry cells by the water within a radius that can be walked to, each with the water it looks at.</summary>
    /// <param name="region">Of the navigation; null = whichever.</param>
    public static IEnumerable<(int X, int Y, Vec2 Water)> Banks(GameWorld w, Vec2 centre, double radius, int? region = null)
    {
        var map = w.Map;
        var reach = Math.Max(1, (int)(w.Defs.WorldGen.Fish.Reach / map.CellSize));
        var (x0, y0) = map.CellOf(centre - new Vec2(radius, radius));
        var (x1, y1) = map.CellOf(centre + new Vec2(radius, radius));
        if (region < 0) yield break;
        for (var y = Math.Max(0, y0); y <= Math.Min(map.Height - 1, y1); y++)
        for (var x = Math.Max(0, x0); x <= Math.Min(map.Width - 1, x1); x++)
        {
            if (WildlifeRules.IsWater(w, x, y) || !w.Nav.IsGround(x, y) || region is { } r && w.Nav.RegionOf(x, y) != r || map.CellCenter(x, y).DistanceTo(centre) > radius) continue;
            foreach (var (dx, dy) in Ways)
            {
                if (!Wet(x + dx, y + dy)) continue;
                // As far out as the line goes over open water.
                var far = 1;
                while (far < reach && Wet(x + dx * (far + 1), y + dy * (far + 1))) far++;
                yield return (x, y, map.CellCenter(x + dx * far, y + dy * far));
                break;
            }
        }
        bool Wet(int x, int y) => map.InBounds(x, y) && WildlifeRules.IsWater(w, x, y);
    }

    /// <summary>Still water lies under ice there now.</summary>
    public static bool IsUnderIce(GameWorld w, Vec2 water) =>
        w.Climate.IceState != IceState.None && w.Map.TerrainAtWorld(water) is >= 0 and var t && w.Defs.Terrain(t).Freezes;
}
