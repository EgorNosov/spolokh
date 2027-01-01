using System;
using Godot;

namespace Settlement.Game.View;

/// <summary>
/// What is drawn over the world but is not lit by it (stage R8): selection rings, bars, names,
/// warnings, placement ghosts, and things that give light themselves (flames). A child item with an
/// unshaded material, so the scene light (Atmosphere's CanvasModulate) leaves it as drawn, while it
/// still sorts with the object it belongs to. Its owner draws into it and asks it to redraw.
/// </summary>
public partial class Marks : Node2D
{
    /// <summary>The one material of everything the scene light must not darken.</summary>
    public static readonly CanvasItemMaterial Unlit = new() { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };

    private readonly Action<Marks>? _draw;

    public Marks() { }

    public Marks(Action<Marks> draw)
    {
        _draw = draw;
        Material = Unlit;
        Name = "Marks";
        VisibilityLayer = Layer;
    }

    /// <summary>Rendering layer of the marks: the viewport leaves it out while the interface is hidden (stage R12e).</summary>
    public const uint Layer = 2;

    public static void Show(Viewport viewport, bool shown) =>
        viewport.CanvasCullMask = shown ? viewport.CanvasCullMask | Layer : viewport.CanvasCullMask & ~Layer;

    public override void _Draw()
    {
        // What does not grow with the picture is drawn again when the zoom changes.
        _zoom = GetGlobalTransformWithCanvas().Scale.Y;
        _sized = false;
        _draw?.Invoke(this);
        SetProcess(_sized);
    }

    public override void _Ready() => SetProcess(false);

    public override void _Process(double delta)
    {
        if (Mathf.Abs(GetGlobalTransformWithCanvas().Scale.Y / Mathf.Max(_zoom, 0.01f) - 1) > 0.03f) QueueRedraw();
    }

    /// <summary>Zoom up to which marks grow with the picture; nearer they keep their size on the screen.</summary>
    private const float Grown = 1.5f;
    private float _zoom = 1;
    private bool _sized;

    /// <summary>Size of a line or a sign against its size at zoom 1.</summary>
    public float Small
    {
        get
        {
            _sized = true;
            return Mathf.Min(1, Grown / Mathf.Max(_zoom, 0.01f));
        }
    }

    /// <summary>A line of text over a point, about as big on the screen from any near zoom, its letters drawn at that very size.</summary>
    /// <param name="up">How far above the point its baseline is, in the text's own units.</param>
    /// <returns>Width of the text in the text's own units.</returns>
    public float Caption(Vector2 at, string text, int size, Color colour, float up = 0, int outline = 0)
    {
        var small = Small;
        var sharp = Mathf.RoundToInt(size * Mathf.Clamp(_zoom, 1, Grown));
        var letters = small * size / sharp;
        var font = ThemeDB.FallbackFont;
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, sharp).X;
        DrawSetTransform(at - new Vector2(0, up * small), 0, new Vector2(letters, letters));
        var from = new Vector2(-width / 2, 0);
        if (outline > 0) DrawStringOutline(font, from, text, HorizontalAlignment.Left, -1, sharp, outline, Colors.Black with { A = 0.75f });
        DrawString(font, from, text, HorizontalAlignment.Left, -1, sharp, colour);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        return width * size / sharp;
    }

    /// <summary>Makes a whole item unlit (an overlay that is nothing but marks).</summary>
    public static T Unshaded<T>(T item) where T : CanvasItem
    {
        item.Material = Unlit;
        return item;
    }
}
