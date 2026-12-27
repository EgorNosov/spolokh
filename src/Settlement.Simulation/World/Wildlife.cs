using Settlement.Core.Defs;
using Settlement.Core.Geometry;

namespace Settlement.Simulation.World;

/// <summary>
/// The game of the forests, in units of meat: the map is split into squares, each feeds as many beasts as it has trees.
/// Plain data, saved as it is; <see cref="WildlifeRules"/> does the reckoning.
/// </summary>
public sealed class Wildlife
{
    /// <summary>Squares across the map; 0 = not reckoned yet.</summary>
    public int Columns { get; internal set; }
    /// <summary>What lives in each square, row by row.</summary>
    public double[] Stock { get; internal set; } = [];
    /// <summary>What its trees could feed, as of the last morning.</summary>
    public double[] Room { get; internal set; } = [];
    public long Day { get; internal set; } = -1;
}

/// <summary>A stock of wild creatures, its settings and where it lives: the game of the forests or the fish of the waters.</summary>
public sealed record Grounds(Wildlife Life, WildlifeSettings Rules, Func<GameWorld, int, int, bool> Lives);

/// <summary>Where there is game, how much is left and how it breeds. Pure functions of the state but for the two that change it.</summary>
public static class WildlifeRules
{
    private const string Wood = "wood";

    public static WildlifeSettings Settings(GameWorld w) => w.Defs.WorldGen.Wildlife;

    /// <summary>The game of the forests: what every function here is about unless told otherwise.</summary>
    public static Grounds Game(GameWorld w) => new(w.Wildlife, w.Defs.WorldGen.Wildlife, IsForest);
    public static Grounds Fish(GameWorld w) => new(w.Fish, w.Defs.WorldGen.Fish, IsWater);

    /// <summary>The square of a cell.</summary>
    public static int SquareOf(GameWorld w, int x, int y, Grounds? of = null)
    {
        of ??= Game(w);
        var side = Side(w, of);
        return y / side * of.Life.Columns + x / side;
    }

    private static int Side(GameWorld w, Grounds of) => Math.Max(1, (int)(of.Rules.Square / w.Map.CellSize));

    /// <summary>What lives here compared with what could: 0..1.</summary>
    public static double ShareAt(GameWorld w, int square, Grounds? of = null)
    {
        var life = of?.Life ?? w.Wildlife;
        return life.Room[square] <= 0 ? 0 : Math.Min(1, life.Stock[square] / life.Room[square]);
    }

    public static bool IsWater(GameWorld w, int x, int y) => w.Defs.Terrain(w.Map.TerrainAt(x, y)).Water;

    public static bool IsForest(GameWorld w, int x, int y) =>
        w.Map.Deposits.HasDeposit(x, y) && w.Defs.Resources[w.Map.Deposits.ResourceAt(x, y)].Id == Wood;

    /// <summary>The squares this hunter reaches: what lives there and what could, by the part of each within the radius.</summary>
    public static (double Stock, double Room) Around(GameWorld w, Vec2 centre, double radius, Grounds? of = null)
    {
        of ??= Game(w);
        var life = of.Life;
        if (life.Columns == 0) return (0, 0);
        var (stock, room) = (0.0, 0.0);
        var side = Side(w, of) * w.Map.CellSize;
        for (var i = 0; i < life.Room.Length; i++)
        {
            var middle = new Vec2((i % life.Columns + 0.5) * side, (i / life.Columns + 0.5) * side);
            if (middle.DistanceTo(centre) > radius) continue;
            stock += life.Stock[i];
            room += life.Room[i];
        }
        return (stock, room);
    }

    /// <summary>A hunt takes longer where little is left.</summary>
    public static double HuntTime(GameWorld w, double workTime, double share, Grounds? of = null) => workTime / Math.Max((of?.Rules ?? Settings(w)).SlowestHunt, share);

    /// <summary>Takes game from a square; returns what was there to take.</summary>
    internal static int Take(GameWorld w, int square, int amount, Grounds? of = null)
    {
        var life = of?.Life ?? w.Wildlife;
        var taken = Math.Min(amount, (int)life.Stock[square]);
        life.Stock[square] -= taken;
        return taken;
    }

    /// <summary>
    /// A new morning: the trees are counted again (a felled forest feeds nobody) and the beasts breed: fast while there is
    /// room, hardly at all where few are left or in winter. From fuller squares some wander to emptier ones beside them.
    /// </summary>
    internal static void Morning(GameWorld w, Grounds? of = null)
    {
        of ??= Game(w);
        var (life, rules) = (of.Life, of.Rules);
        var side = Side(w, of);
        var columns = (w.Map.Width + side - 1) / side;
        var rows = (w.Map.Height + side - 1) / side;
        var room = new double[columns * rows];
        for (var y = 0; y < w.Map.Height; y++)
        for (var x = 0; x < w.Map.Width; x++)
            if (of.Lives(w, x, y)) room[y / side * columns + x / side] += rules.PerCell;
        var fresh = life.Columns == 0;
        (life.Columns, life.Room) = (columns, room);
        if (fresh)
        {
            life.Stock = [.. room];
            return;
        }

        var stock = life.Stock;
        var growth = rules.Growth * w.Season.Growth;
        for (var i = 0; i < stock.Length; i++)
            stock[i] = room[i] <= 0 ? 0 : Math.Clamp(stock[i] + growth * stock[i] * (1 - stock[i] / room[i]), 0, room[i]);
        var next = (double[])stock.Clone();
        void Wander(int a, int b)
        {
            if (room[a] <= 0 || room[b] <= 0) return;
            var flow = rules.Wander * (stock[a] / room[a] - stock[b] / room[b]) * Math.Min(room[a], room[b]) / 4;
            (next[a], next[b]) = (next[a] - flow, next[b] + flow);
        }
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < columns; x++)
        {
            if (x + 1 < columns) Wander(y * columns + x, y * columns + x + 1);
            if (y + 1 < rows) Wander(y * columns + x, (y + 1) * columns + x);
        }
        life.Stock = next;
    }
}
