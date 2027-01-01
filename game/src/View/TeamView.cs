using System;
using System.Linq;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;

namespace Settlement.Game.View;

/// <summary>What a pair of oxen draws (stage С5, Х4): the plough, or the cart with its load. Drawn from boxes turned to any side. Looks only.</summary>
public partial class TeamView : Node2D
{
    private const double Long = 1.15, Wide = 0.62, Floor = 0.62, Side = 0.42, Wheel = 0.5;
    private static readonly Color Wood = new(0.5f, 0.37f, 0.23f), Dark = new(0.31f, 0.22f, 0.14f), Iron = new(0.42f, 0.42f, 0.44f);

    /// <summary>Over the necks: sorted with the oxen, a thing of its own among the figures.</summary>
    private readonly YokeView _yoke;
    private bool _cart;

    private TeamView() => _yoke = new YokeView(this) { Name = "Yoke" };

    public static TeamView Create(Node layer, string name)
    {
        var view = new TeamView { Name = name };
        layer.AddChild(view);
        layer.AddChild(view._yoke);
        return view;
    }

    public void Remove()
    {
        _yoke.QueueFree();
        QueueFree();
    }
    private Vec2 _way, _pole;
    private Color _load;
    private float _full;
    private bool _heap;
    private int _spoke;

    /// <summary>Metres rolled, for the wheels.</summary>
    public double Rolled;
    public Vec2? LastGround;
    public bool Cart => _cart;
    /// <summary>How full the cart is, 0..1.</summary>
    public float Full => _full;

    /// <param name="oxen">From the cart to the middle between the oxen, metres.</param>
    /// <param name="heap">The load is loose (hay, dung) rather than piled up in pieces.</param>
    public void Show(bool cart, Vec2 oxen, float full, Color load, bool heap)
    {
        // In front of the oxen it lies on, whichever way they go.
        var place = Position + Units.ScreenOffset(oxen);
        var front = Math.Max(Units.ScreenOffset(oxen.Normalized()).Y, 0) + Units.ToPixels(0.4);
        _yoke.Position = new Vector2(place.X, place.Y + (float)front);
        // Redrawn only when it is seen to change.
        var pole = new Vec2(Math.Round(oxen.X * 20) / 20, Math.Round(oxen.Y * 20) / 20);
        var spoke = (int)Math.Floor(Rolled / (Wheel * Math.Tau) * 24) % 24;
        if (cart == _cart && pole == _pole && full == _full && load == _load && heap == _heap && spoke == _spoke) return;
        (_cart, _pole, _full, _load, _heap, _spoke) = (cart, pole, full, load, heap, spoke);
        if (pole.Length > 0.1) _way = pole.Normalized();
        QueueRedraw();
    }

    private static double Figure => PeopleSprites.Look.FigureScale;

    /// <summary>A point of the thing: ahead, to the left and up, in metres.</summary>
    private Vector2 P(double ahead, double left, double up) =>
        Units.ScreenOffset(new Vec2(_way.X * ahead + _way.Y * left, _way.Y * ahead - _way.X * left), up * Figure);

    public override void _Draw()
    {
        if (_way.Length < 0.5) return;
        if (_cart) DrawCart(); else DrawPlough();
        DrawLine(P(_cart ? Long : 0.3, 0, _cart ? Floor : 0.35), P(_pole.Length + 0.55, 0, 0.95), Dark, Units.ToPixels(0.1), true);
        _yoke.QueueRedraw();
    }

    private void DrawYoke()
    {
        if (_way.Length < 0.5) return;
        var far = _pole.Length + 0.5;
        var shift = -_yoke.Position + Position;
        _yoke.DrawLine(P(far, -0.85, 1.12) + shift, P(far, 0.85, 1.12) + shift, Dark, Units.ToPixels(0.19), true);
        _yoke.DrawLine(P(far, -0.85, 1.16) + shift, P(far, 0.85, 1.16) + shift, Wood.Lightened(0.1f), Units.ToPixels(0.09), true);
    }

    private sealed partial class YokeView(TeamView team) : Node2D
    {
        public override void _Draw() => team.DrawYoke();
    }

    private void DrawPlough()
    {
        PeopleSprites.Shadow(this, Vector2.Zero, 0.4, 1);
        DrawColoredPolygon(Hull([P(0.35, 0, 0.02), P(-0.15, -0.16, 0.02), P(-0.2, 0.16, 0.05), P(-0.1, 0, 0.36)]), Iron);
        DrawLine(P(0.3, 0, 0.35), P(-0.25, 0, 0.3), Wood, Units.ToPixels(0.13), true);
        foreach (var left in new[] { -0.24, 0.24 }) DrawLine(P(-0.1, 0, 0.2), P(-0.75, left, 0.82), Wood, Units.ToPixels(0.08), true);
    }

    private void DrawCart()
    {
        PeopleSprites.Shadow(this, Vector2.Zero, 1.15, 1);
        // Which side is nearer to the viewer: the one lower on the screen.
        var near = P(0, 1, 0).Y > P(0, -1, 0).Y ? 1 : -1;
        var front = P(1, 0, 0).Y > P(-1, 0, 0).Y ? 1 : -1;
        DrawWheel(-near);
        DrawColoredPolygon([P(-Long, -Wide, Floor), P(Long, -Wide, Floor), P(Long, Wide, Floor), P(-Long, Wide, Floor)], Dark);
        Board(P(-Long, -near * Wide, Floor), P(Long, -near * Wide, Floor), Wood.Darkened(0.3f));
        Board(P(-front * Long, -Wide, Floor), P(-front * Long, Wide, Floor), Wood.Darkened(0.25f));
        if (_full > 0) DrawLoad(near);
        Board(P(-Long, near * Wide, Floor), P(Long, near * Wide, Floor), Wood);
        Board(P(front * Long, -Wide, Floor), P(front * Long, Wide, Floor), Wood.Darkened(0.12f));
        DrawWheel(near);
    }

    private void Board(Vector2 a, Vector2 b, Color colour)
    {
        var up = new Vector2(0, -Units.ToPixels(Side * Figure * Units.Iso.HeightScale));
        if (Math.Abs(a.X - b.X) > 0.2f) DrawColoredPolygon([a, b, b + up, a + up], colour); // seen edge-on it has no face to fill
        DrawLine(a + up * 0.5f, b + up * 0.5f, colour.Darkened(0.25f), Units.ToPixels(0.03), true);
        DrawLine(a + up, b + up, colour.Lightened(0.15f), Units.ToPixels(0.06), true);
    }

    private void DrawLoad(int near)
    {
        var top = Floor + 0.15 + 0.75 * _full;
        if (_heap)
        {
            // A rounded heap over the boards.
            var points = new Vector2[25];
            for (var i = 0; i <= 8; i++)
            {
                var t = i / 8.0 * 2 - 1;
                points[i] = P(t * Long, 0, Floor + (top - Floor) * Math.Pow(1 - t * t, 0.6));
                points[16 + i] = P(t * Long, -near * Wide, Floor + (top - Floor) * 0.35);
                if (i < 8) points[15 - i] = P(t * Long, near * Wide, Floor + (top - Floor) * 0.35);
            }
            DrawColoredPolygon(Hull(points), _load);
            for (var i = 0; i < 9; i++)
            {
                var at = -0.8 + i * 0.2;
                foreach (var left in new[] { -near, near }) DrawLine(P(at * Long, 0, Floor + (top - Floor) * 0.8 * (1 - at * at)), P(at * Long + 0.12, left * Wide * 0.8, Floor + (top - Floor) * 0.4), i % 2 == 0 ? _load.Lightened(0.15f) : _load.Darkened(0.2f), Units.ToPixels(0.05), true);
            }
            return;
        }
        // Pieces in rows, the far ones first.
        var rows = Math.Max(1, (int)Math.Ceiling(_full * 3));
        for (var row = 0; row < rows; row++)
        for (var side = -1; side <= 1; side++)
        {
            var (left, up) = (near * side * Wide * 0.6, Floor + 0.18 + row * 0.24);
            DrawLine(P(-Long * 0.88, left, up), P(Long * 0.88, left, up), _load.Darkened(0.3f), Units.ToPixels(0.32), true);
            DrawLine(P(-Long * 0.86, left, up + 0.03), P(Long * 0.86, left, up + 0.03), _load.Lightened(0.04f * (side + row)), Units.ToPixels(0.22), true);
        }
    }

    private static Vector2[] Hull(Vector2[] points)
    {
        var hull = Geometry2D.ConvexHull(points);
        return hull.Take(hull.Length - 1).ToArray(); // the last repeats the first
    }

    private void DrawWheel(int side)
    {
        const int steps = 20;
        var rim = new Vector2[steps + 1];
        for (var i = 0; i <= steps; i++) rim[i] = At(i / (double)steps * Math.Tau, Wheel);
        DrawPolyline(rim, Dark, Units.ToPixels(0.13), true);
        for (var i = 0; i < 6; i++) DrawLine(At(0, 0), At(i / 6.0 * Math.Tau + _spoke / 24.0 * Math.Tau, Wheel), Wood.Darkened(0.1f), Units.ToPixels(0.06), true);
        DrawCircle(At(0, 0), Units.ToPixels(0.1), Dark);

        Vector2 At(double angle, double r) => P(-0.15 + Math.Cos(angle) * r, side * (Wide + 0.12), Wheel - Math.Sin(angle) * r);
    }
}
