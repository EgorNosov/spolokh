using System;
using Godot;

namespace Settlement.Game.View;

/// <summary>A tall pole and a swallow-tailed cloth that stirs as its bearer moves (stage С7).</summary>
public static class BannerArt
{
    public static void Carried(CanvasItem on, float side, float h, Color cloth, float alpha, float phase)
    {
        var (foot, top) = (new Vector2(side, 0), new Vector2(side, -h * 1.95f));
        on.DrawLine(foot, top, new Color(0.36f, 0.25f, 0.15f, alpha), Mathf.Max(1f, h * 0.045f), true);
        on.DrawCircle(top, Mathf.Max(0.8f, h * 0.04f), new Color(0.85f, 0.7f, 0.35f, alpha), true, -1, true);
        var (long_, high, stir) = (h * 0.72f, h * 0.46f, h * 0.05f * Mathf.Sin(phase * 1.7f));
        var at = top + new Vector2(0, h * 0.06f);
        on.DrawColoredPolygon([at, at + new Vector2(-long_ * 0.5f, stir), at + new Vector2(-long_, 0), at + new Vector2(-long_ * 0.72f, high * 0.5f + stir), at + new Vector2(-long_, high), at + new Vector2(-long_ * 0.5f, high + stir), at + new Vector2(0, high)], cloth with { A = alpha });
        on.DrawLine(at + new Vector2(0, high * 0.5f), at + new Vector2(-long_ * 0.72f, high * 0.5f + stir), new Color(0.95f, 0.88f, 0.65f, alpha), h * 0.07f, true);
    }
}

/// <summary>Heads of monsters on boards by the door of the barracks (Д4, Д5).</summary>
public partial class HeadView : Node2D
{
    private Vector2[] _places = [];
    private string[] _kinds = [];

    public int Count => _places.Length;

    /// <summary>Where on the wall each of them hangs, from here.</summary>
    public void Show(Vector2[] places, string[] kinds)
    {
        if (places.AsSpan().SequenceEqual(_places) && kinds.AsSpan().SequenceEqual(_kinds)) return;
        (_places, _kinds) = (places, kinds);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var h = Bridge.Units.ToPixels(1.7);
        var (wood, skin, dark, bone) = (new Color(0.36f, 0.25f, 0.15f), new Color(0.36f, 0.46f, 0.27f), new Color(0.2f, 0.27f, 0.15f), new Color(0.93f, 0.88f, 0.72f));
        for (var i = 0; i < Count; i++)
        {
            var at = _places[i];
            var r = h * 0.3f;
            // The board, the ears, the head with a heavy jaw, the nose, the tusks and shut eyes.
            DrawCircle(at, r * 1.32f, wood, true);
            DrawCircle(at, r * 1.18f, wood.Lightened(0.18f), true);
            if (_kinds.ElementAtOrDefault(i) is "upyr")
            {
                // Two long fangs on a red cloth.
                DrawCircle(at, r * 0.9f, new Color(0.45f, 0.1f, 0.1f), true);
                foreach (var side in new[] { -1, 1 }) DrawColoredPolygon([at + new Vector2(side * r * 0.12f, -r * 0.55f), at + new Vector2(side * r * 0.6f, -r * 0.55f), at + new Vector2(side * r * 0.3f, r * 0.75f)], bone);
                continue;
            }
            if (_kinds.ElementAtOrDefault(i) is "bog")
            {
                // A pale light that has not gone out.
                for (var ring = 3; ring >= 1; ring--) DrawCircle(at, r * 0.32f * ring, new Color(0.6f, 1f, 0.7f, 0.3f), true, -1, true);
                DrawCircle(at, r * 0.26f, new Color(0.92f, 1f, 0.88f), true, -1, true);
                continue;
            }
            foreach (var side in new[] { -1, 1 }) DrawColoredPolygon([at + new Vector2(side * r * 0.7f, -r * 0.35f), at + new Vector2(side * r * 1.5f, -r * 0.6f), at + new Vector2(side * r * 0.8f, r * 0.2f)], skin.Darkened(0.12f));
            DrawCircle(at + new Vector2(0, -r * 0.2f), r * 0.82f, skin, true);
            DrawCircle(at + new Vector2(0, r * 0.38f), r * 0.72f, skin.Darkened(0.08f), true);
            DrawCircle(at + new Vector2(0, r * 0.08f), r * 0.26f, skin.Lightened(0.12f), true);
            DrawLine(at + new Vector2(-r * 0.5f, r * 0.55f), at + new Vector2(r * 0.5f, r * 0.55f), dark, r * 0.12f);
            foreach (var side in new[] { -1, 1 })
            {
                DrawColoredPolygon([at + new Vector2(side * r * 0.28f, r * 0.6f), at + new Vector2(side * r * 0.52f, r * 0.6f), at + new Vector2(side * r * 0.44f, r * 0.02f)], bone);
                DrawLine(at + new Vector2(side * r * 0.2f, -r * 0.3f), at + new Vector2(side * r * 0.55f, -r * 0.4f), dark, r * 0.13f);
            }
        }
    }
}

/// <summary>Banners taken from enemies, on poles leaning head down beside the door of the barracks (stage С7, К3).</summary>
public partial class TrophyView : Node2D
{
    private Color[] _cloths = [];

    public int Count => _cloths.Length;

    public void Show(IReadOnlyList<Color> cloths)
    {
        if (cloths.SequenceEqual(_cloths)) return;
        _cloths = [.. cloths];
        QueueRedraw();
    }

    public override void _Draw()
    {
        var h = Bridge.Units.ToPixels(1.7);
        for (var i = 0; i < _cloths.Length; i++)
        {
            var x = i * h * 0.62f;
            var (foot, top) = (new Vector2(x, 0), new Vector2(x + h * 0.1f, -h * 1.5f));
            DrawLine(foot, top, new Color(0.36f, 0.25f, 0.15f), Mathf.Max(1f, h * 0.05f), true);
            // Hung down along the pole, torn at the end.
            var at = top + new Vector2(0, h * 0.05f);
            var (w, l) = (h * 0.42f, h * 0.85f);
            DrawColoredPolygon([at, at + new Vector2(w, h * 0.04f), at + new Vector2(w * 0.95f, l), at + new Vector2(w * 0.7f, l * 0.86f), at + new Vector2(w * 0.45f, l * 1.05f), at + new Vector2(w * 0.2f, l * 0.9f), at + new Vector2(-h * 0.03f, l)], _cloths[i]);
            DrawLine(at + new Vector2(w * 0.5f, h * 0.06f), at + new Vector2(w * 0.46f, l * 0.85f), new Color(0.95f, 0.88f, 0.65f), h * 0.05f, true);
        }
    }
}
