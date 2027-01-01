using Godot;
using Settlement.Game.Bridge;
using Settlement.Simulation.World;

namespace Settlement.Game.View;

/// <summary>Meadows grazed short and trodden (stage С5): one small picture, a pixel per square of grass, spread softly over the ground.</summary>
public partial class GrazedView : Node2D
{
    private const double Every = 1; // seconds between looks at the grass
    private static readonly Color Trodden = new(0.44f, 0.36f, 0.2f);

    private Image? _image;
    private ImageTexture? _texture;
    private Rect2 _area;
    private double _wait;

    /// <summary>Squares seen as grazed.</summary>
    public int Squares { get; private set; }

    public override void _Ready() => TextureFilter = TextureFilterEnum.Linear;

    public void Clear()
    {
        (_image, _texture, _wait, Squares) = (null, null, 0, 0);
        QueueRedraw();
    }

    public void Show(GameWorld world, double delta, float snow)
    {
        Modulate = Colors.White with { A = 1 - Mathf.SmoothStep(0.05f, 0.6f, snow) };
        if ((_wait -= delta) > 0 || world.Livestock.Columns == 0) return;
        _wait = Every;
        var columns = world.Livestock.Columns;
        var rows = world.Livestock.Room.Length / columns;
        if (_image is null)
        {
            _image = Image.CreateEmpty(columns, rows, false, Image.Format.Rgba8);
            var side = Units.ToPixels(world.Defs.Livestock.Grass.Square);
            _area = new Rect2(0, 0, columns * side, rows * side);
        }
        Squares = 0;
        for (var i = 0; i < world.Livestock.Room.Length; i++)
        {
            var gone = world.Livestock.Room[i] <= 0 ? 0 : 1 - (float)HerdRules.ShareAt(world, i);
            if (gone > 0.25f) Squares++;
            _image.SetPixel(i % columns, i / columns, Trodden with { A = Mathf.SmoothStep(0.03f, 0.7f, gone) * 0.7f });
        }
        if (_texture is null) _texture = ImageTexture.CreateFromImage(_image);
        else _texture.Update(_image);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_texture is not null && Squares > 0) DrawTextureRect(_texture, _area, false);
    }
}
