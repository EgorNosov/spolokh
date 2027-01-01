using Godot;
using Settlement.Game.Bridge;
using Settlement.Simulation.Livestock;

namespace Settlement.Game.View;

/// <summary>A cock of mown hay on the meadow (stage С5, Х3): green when fresh, golden when dry, dark when the rain has spoilt some of it. Looks only.</summary>
public partial class HaycockView : Node2D
{
    private static readonly Color Fresh = new(0.52f, 0.6f, 0.26f), DryHay = new(0.83f, 0.7f, 0.36f), Rotten = new(0.42f, 0.36f, 0.24f);
    private int _amount;
    private float _dry, _spoilt, _snow;
    private int _seed;

    public static HaycockView Create(HayCock cock)
    {
        var view = new HaycockView { Name = "Cock" + cock.Id, Position = Units.ToScreen(cock.Place), _seed = cock.Id };
        return view;
    }

    public void Show(HayCock cock, bool spoilt, float snow)
    {
        var dry = Mathf.Snapped((float)cock.Dry, 0.1f);
        var dark = spoilt ? 0.35f : 0;
        snow = Mathf.Snapped(snow, 0.1f);
        if (cock.Amount == _amount && dry == _dry && dark == _spoilt && snow == _snow) return;
        (_amount, _dry, _spoilt, _snow) = (cock.Amount, dry, dark, snow);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Mathf.Clamp(Mathf.Sqrt(_amount / 8f), 0.5f, 1.5f) * (float)PeopleSprites.Look.FigureScale;
        var half = Units.ToPixels(0.75) * size;
        var high = Units.ToPixels(1.25 * Units.Iso.HeightScale) * size;
        var body = Fresh.Lerp(DryHay, _dry).Lerp(Rotten, _spoilt);
        PeopleSprites.Shadow(this, Vector2.Zero, 0.62 * size, 1);
        // A rounded cone, lit from the left like the houses.
        const int steps = 12;
        var outline = new Vector2[steps + 9];
        for (var i = 0; i <= steps; i++) outline[i] = Side(i / (float)steps * 2 - 1);
        for (var i = 0; i < 8; i++)
        {
            var a = (i + 0.5f) / 8 * Mathf.Pi;
            outline[steps + 1 + i] = new Vector2(half * Mathf.Cos(a), half * 0.42f * Mathf.Sin(a));
        }
        DrawColoredPolygon(outline, body);
        DrawColoredPolygon([Side(0.1f), Side(0.4f), Side(0.7f), Side(1), new Vector2(half * 0.7f, half * 0.3f), new Vector2(half * 0.1f, half * 0.42f)], body.Darkened(0.16f));
        // Stalks run down from the top.
        for (var i = 0; i < 22; i++)
        {
            var x = (i + 0.5f) / 11 - 1 + ((i * 7 + _seed) % 5 - 2) * 0.03f;
            var from = 0.15f + (i * 13 + _seed * 3) % 10 / 14f;
            var top = new Vector2(half * x * 0.25f, -high);
            var foot = new Vector2(half * x, half * 0.42f * Mathf.Sqrt(Mathf.Max(0, 1 - x * x)));
            DrawLine(top.Lerp(foot, from), top.Lerp(foot, Mathf.Min(1, from + 0.28f)), i % 2 == 0 ? body.Lightened(0.18f) : body.Darkened(0.24f), Units.ToPixels(0.035), true);
        }
        if (_snow > 0.2f) DrawColoredPolygon([Side(-0.55f), Side(-0.3f), Side(0), Side(0.3f), Side(0.55f), new Vector2(0, -high * 0.45f)], new Color(0.95f, 0.97f, 1, _snow));

        Vector2 Side(float t) => new(half * t, -high * Mathf.Pow(1 - t * t, 0.75f));
    }
}
