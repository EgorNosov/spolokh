using System.Collections.Generic;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;

namespace Settlement.Game.View;

/// <summary>How far the workers of a building go, and the deposits they would find there; on the ground while it is being placed.</summary>
public partial class ReachView : Node2D
{
    private static readonly Color Rim = new(1f, 0.95f, 0.7f, 0.75f);
    private static readonly Color Fill = new(1f, 0.95f, 0.7f, 0.05f);
    private static readonly Color Found = new(1f, 0.7f, 0.15f, 0.5f);

    private IReadOnlyList<Vec2> _cells = [];
    private Vec2 _centre;
    private double _radius;
    private float _size;

    public int Cells => Visible ? _cells.Count : 0;

    public static ReachView Create(double cellSize) => new() { _size = Units.ToPixels(cellSize), Visible = false };

    public void Show(Vec2 centre, double radius, IReadOnlyList<Vec2> cells)
    {
        (_centre, _radius, _cells, Visible) = (centre, radius, cells, true);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var c = Units.ToFlat(_centre);
        var r = Units.ToPixels(_radius);
        DrawCircle(c, r, Fill);
        foreach (var p in _cells)
        {
            var at = Units.ToFlat(p);
            DrawRect(new Rect2(at.X - _size / 2, at.Y - _size / 2, _size, _size), Found);
        }
        DrawArc(c, r, 0, Mathf.Tau, 72, Rim, 2.5f, true);
    }
}
