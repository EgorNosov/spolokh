using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.World;

/// <summary>Whom a new building would wall in: nobody walks through walls, and a family without a way out dies of thirst.</summary>
public static class PassageRules
{
    /// <summary>
    /// Buildings that the village could no longer walk to if one stood on the plot, and whether that one itself
    /// could not be reached. The village is where most doors are. Walls and gates are not asked about: they are there to close ways.
    /// </summary>
    public static (List<Building> Closed, bool Itself) Check(GameWorld w, BuildingDef def, OrientedRect plot, BuildingId? moved = null)
    {
        var closed = new List<Building>();
        if (def.Wall || def.Gate) return (closed, false);
        var nav = w.Nav;
        OrientedRect? taken = def.Walkable ? null : plot;
        var doors = new List<(Building B, Vec2? Door)>();
        var votes = new SortedDictionary<int, int>(); // area now → doors in it
        foreach (var b in w.Buildings)
        {
            var d = w.Defs.Building(b.DefId);
            if (b.Id == moved || d.Wall || d.Gate || w.DoorOf(b, null) is not { } now) continue;
            var region = nav.RegionOf(now);
            votes[region] = votes.GetValueOrDefault(region) + 1;
            doors.Add((b, w.DoorOf(b, taken)));
        }
        if (doors.Count == 0) return (closed, false);
        var village = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key;
        doors.RemoveAll(x => nav.RegionOf(w.DoorOf(x.B, null)!.Value) != village);

        // Areas with the plot taken, found from the doors.
        var area = new int[nav.Width * nav.Height];
        var sizes = new List<int> { 0 };
        int AreaOf(Vec2 p)
        {
            var (x, y) = nav.CellOf(p);
            var i = y * nav.Width + x;
            if (area[i] == 0)
            {
                sizes.Add(0);
                Flood(w, taken, area, i, sizes.Count - 1);
            }
            return area[i];
        }
        var after = doors.Select(x => (x.B, Area: x.Door is { } p ? AreaOf(p) : 0)).ToList();
        foreach (var (_, a) in after) if (a > 0) sizes[a]++;
        var main = 0;
        for (var a = 1; a < sizes.Count; a++) if (main == 0 || sizes[a] > sizes[main]) main = a;
        closed.AddRange(after.Where(x => x.Area != main || main == 0).Select(x => x.B));
        var own = w.DoorOf(new Building(default, def.Id, plot.Center, plot.Rotation, plot), taken);
        return (closed, main > 0 && (own is not { } o || AreaOf(o) != main));
    }

    private static void Flood(GameWorld w, OrientedRect? taken, int[] area, int from, int mark)
    {
        var nav = w.Nav;
        bool Open(int x, int y) => nav.IsGround(x, y) && taken?.Contains(nav.CellCenter(x, y)) != true;
        var stack = new Stack<int>();
        area[from] = mark;
        stack.Push(from);
        while (stack.TryPop(out var i))
        {
            int cx = i % nav.Width, cy = i / nav.Width;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 || !nav.InBounds(cx + dx, cy + dy)) continue;
                var n = (cy + dy) * nav.Width + cx + dx;
                if (area[n] != 0 || !Open(cx + dx, cy + dy)) continue;
                if (dx != 0 && dy != 0 && (!Open(cx + dx, cy) || !Open(cx, cy + dy))) continue;
                area[n] = mark;
                stack.Push(n);
            }
        }
    }
}
