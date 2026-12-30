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
