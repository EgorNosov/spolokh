using Godot;

namespace Settlement.Game.View;

/// <summary>The torch held up at the side of a figure: a short stick and its flame, which the scene's light does not darken.</summary>
public static class TorchArt
{
    private static readonly Color Stick = new(0.22f, 0.15f, 0.09f), Flame = new(1f, 0.62f, 0.25f, 0.9f), Core = new(1f, 0.9f, 0.6f);

    /// <param name="radius">Half the width of the figure, pixels at zoom 1.</param>
    public static void Draw(CanvasItem item, float radius, float height, float alpha = 1)
    {
        var side = radius * 1.05f;
        var hand = new Vector2(side, -height * 0.55f);
        var tip = hand + new Vector2(side * 0.25f, -height * 0.28f);
        item.DrawLine(hand, tip, Stick, Mathf.Max(1f, height * 0.05f));
        var size = Mathf.Max(1.2f, height * 0.065f);
        var a = PeopleSprites.Ambient;
        Color Shine(Color c) => new(c.R / Mathf.Max(a.R, 0.05f), c.G / Mathf.Max(a.G, 0.05f), c.B / Mathf.Max(a.B, 0.05f), c.A * alpha);
        item.DrawCircle(tip + new Vector2(0, -size * 0.6f), size, Shine(Flame), true, -1, true);
        item.DrawCircle(tip + new Vector2(0, -size * 0.5f), size * 0.5f, Shine(Core), true, -1, true);
    }
}
