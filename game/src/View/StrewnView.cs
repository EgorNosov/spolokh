using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Presentation.Buildings;
using Settlement.Presentation.Iso;
using Settlement.Presentation.Noise;

namespace Settlement.Game.View;

/// <summary>What a fight leaves on a building and by it (stage "New troops", Д3): arrows stuck in the walls, full buckets by the well. Each keeps its place.</summary>
public partial class StrewnView : Node2D
{
    private static readonly Color Shaft = new(0.2f, 0.13f, 0.07f), Fletching = new(0.86f, 0.83f, 0.74f), Hole = new(0.1f, 0.07f, 0.04f, 0.7f);
    private static readonly Color Staves = new(0.45f, 0.31f, 0.18f), Hoop = new(0.27f, 0.2f, 0.14f), Water = new(0.36f, 0.52f, 0.62f);
    private int _arrows, _buckets;
    private IReadOnlyList<DrawFace> _walls = [];
    private Vec2 _by, _along;
    private ulong _seed;

    public int Arrows => _arrows;
    public int Buckets => _buckets;

    /// <param name="by">Where the buckets stand, and the way their row goes.</param>
    public void Set(int arrows, int buckets, IReadOnlyList<DrawFace> faces, Vec2 by, Vec2 along, ulong seed)
    {
        if (arrows == _arrows && buckets == _buckets) return;
        (_arrows, _buckets, _by, _along, _seed) = (arrows, buckets, by, along, seed);
        _walls = [.. faces.Where(f => f.Kind is FaceKind.Wall && !f.Indoors && f.Points.Length == 4)];
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 At(Vec3 p) => Units.ToScreen(p.Ground, p.Z) - ((Node2D)GetParent()).Position;
        if (_walls.Count > 0)
            for (var i = 0; i < _arrows; i++)
            {
                double Roll(int salt) => LatticeHash.Unit(i, salt, _seed ^ 0xA2205UL);
                var wall = _walls[(int)(Roll(0) * _walls.Count) % _walls.Count];
                var (u, v) = (0.12 + 0.76 * Roll(1), 0.3 + 0.55 * Roll(2));
                var p = wall.Points;
                var low = p.Min(x => x.Z);
                var high = p.Max(x => x.Z);
                var (a, b) = (p.MinBy(x => x.X + x.Y * 1.01), p.MaxBy(x => x.X + x.Y * 1.01));
                var spot = new Vec3(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u, low + (high - low) * v);
                var tail = spot + wall.Normal * 1.0 + new Vec3((Roll(3) - 0.5) * 0.35, (Roll(4) - 0.5) * 0.35, 0.12 + 0.35 * Roll(5));
                var (from, to) = (At(spot), At(tail));
                DrawCircle(from, Units.ToPixels(0.09), Hole);
                DrawLine(from, to, Shaft, Units.ToPixels(0.085), true);
                DrawLine(from.Lerp(to, 0.76f), to, Fletching, Units.ToPixels(0.17), true);
            }
        for (var i = 0; i < _buckets; i++)
        {
            var g = _by + _along * ((i % 4 - 1.5) * 0.62) + new Vec2(-_along.Y, _along.X) * (i / 4 * 0.6);
            var foot = At(new Vec3(g.X, g.Y, 0));
            var (w, h) = (Units.ToPixels(0.24), Units.ToPixels(0.42));
            DrawColoredPolygon([foot + new Vector2(-w * 0.8f, 0), foot + new Vector2(w * 0.8f, 0), foot + new Vector2(w, -h), foot + new Vector2(-w, -h)], Staves);
            DrawLine(foot + new Vector2(-w * 0.9f, -h * 0.45f), foot + new Vector2(w * 0.9f, -h * 0.45f), Hoop, h * 0.12f, true);
            DrawSetTransform(foot + new Vector2(0, -h), 0, new Vector2(1, 0.5f));
            DrawCircle(Vector2.Zero, w, Hoop, true, -1, true);
            DrawCircle(Vector2.Zero, w * 0.8f, Water, true, -1, true);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }
}
