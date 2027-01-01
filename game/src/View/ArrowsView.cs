using System.Collections.Generic;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;

namespace Settlement.Game.View;

/// <summary>
/// Arrows in the air (stage "New troops", Д2): each flies in a low arc from who shot it to who it hit. Only the picture: the hurt is done by the
/// simulation at the moment of the shot. They fly by game time, so they hang still while the game is paused.
/// </summary>
public partial class ArrowsView : Node2D
{
    private const double MetresPerSecond = 32, ShoulderHeight = 1.3;
    private const int Most = 64;
    private static readonly Color Shaft = new(0.25f, 0.18f, 0.1f), Tip = new(0.72f, 0.74f, 0.78f);
    private readonly List<(Vec2 From, Vec2 To, double At)> _flying = [];
    private double _now;

    /// <summary>How many were shot so far (tests).</summary>
    public int Shot { get; private set; }
    public int Flying => _flying.Count;

    public override void _Ready() => ZIndex = 1;

    public void Shoot(Vec2 from, Vec2 to, double now)
    {
        Shot++;
        if (_flying.Count < Most) _flying.Add((from, to, now));
    }

    public void Advance(double now)
    {
        if (_flying.Count == 0) return;
        _now = now;
        _flying.RemoveAll(a => Through(a) is < -0.5 or >= 1);
        QueueRedraw();
    }

    private double Through((Vec2 From, Vec2 To, double At) a) => (_now - a.At) * MetresPerSecond / System.Math.Max(3, a.From.DistanceTo(a.To));

    public override void _Draw()
    {
        foreach (var a in _flying)
        {
            var t = Mathf.Clamp((float)Through(a), 0, 1);
            var (at, before) = (Point(a, t), Point(a, Mathf.Max(0, t - 0.02f)));
            var way = (at - before).Normalized();
            if (way == Vector2.Zero) way = (Units.ToScreen(a.To) - Units.ToScreen(a.From)).Normalized();
            var length = Units.ToPixels(1.1);
            DrawLine(at - way * length, at, Shaft, Units.ToPixels(0.07), true);
            DrawLine(at - way * length * 0.18f, at, Tip, Units.ToPixels(0.1), true);
        }
    }

    private static Vector2 Point((Vec2 From, Vec2 To, double At) a, float t)
    {
        var high = ShoulderHeight + a.From.DistanceTo(a.To) * 0.12 * 4 * t * (1 - t);
        return Units.ToScreen(a.From + (a.To - a.From) * t) - new Vector2(0, Units.ToPixels(high * Units.Iso.HeightScale));
    }
}
