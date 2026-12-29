using System;
using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Roads;
using Settlement.Simulation.World;

namespace Settlement.Game.View;

/// <summary>Paths trodden by people: a small picture of how worn the ground is, two pixels per map cell, turned to bare earth by a shader. Only tiles with trails are drawn.</summary>
public partial class TrailView : Node2D
{
    private const double Every = 2; // seconds between looks
    private const int Tile = 16;

    private readonly ShaderMaterial _material = new();
    private byte[] _cells = []; // wear of every map cell
    private byte[] _wear = [];  // the same with the ways between cells
    private bool[] _tiles = [];
    private Image? _image;
    private ImageTexture? _texture;
    private int _width, _height;
    private float _cell;
    private double _wait;

    /// <summary>Map cells seen as a path or better.</summary>
    public int Cells { get; private set; }

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Linear;
        _material.Shader = GD.Load<Shader>("res://shaders/trail.gdshader");
        _material.SetShaderParameter("noise", SoftNoise.Texture);
        _material.SetShaderParameter("px_per_metre", Units.PixelsPerMetre);
        Material = _material;
    }

    public void Clear()
    {
        (_image, _texture, _wait, Cells) = (null, null, 0, 0);
        QueueRedraw();
    }

    public void SetLook(RoadLook look, Rgb snowShade)
    {
        _material.SetShaderParameter("dirt_color", Units.ToColor(look.Dirt));
        _material.SetShaderParameter("dirt_dark", Units.ToColor(look.DirtDark));
        _material.SetShaderParameter("snow_shade", Units.ToColor(snowShade));
    }

    public void SetSeason(float snow, float wet)
    {
        _material.SetShaderParameter("snow", snow);
        _material.SetShaderParameter("wet", wet);
    }

    public void Show(GameWorld world, double delta)
    {
        if ((_wait -= delta) > 0) return;
        _wait = Every;
        if (_image is null)
        {
            (_width, _height, _cell) = (world.Map.Width, world.Map.Height, Units.ToPixels(world.Map.CellSize));
            _cells = new byte[_width * _height];
            _wear = new byte[_width * _height * 4];
            _tiles = new bool[((_width + Tile - 1) / Tile) * ((_height + Tile - 1) / Tile)];
        }
        Array.Clear(_cells);
        Array.Clear(_wear);
        Array.Clear(_tiles);
        Cells = 0;
        foreach (var (cell, _) in world.Trails.All)
        {
            var (x, y) = (cell % _width, cell / _width);
            var trail = world.TrailAt(x, y);
            if (trail.Wear < 0.05) continue;
            if (trail.Stage > 0) Cells++;
            _cells[cell] = (byte)(trail.Wear * 255);
            // The softened edge reaches half a cell into the neighbours.
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                int nx = Math.Clamp(x + dx, 0, _width - 1), ny = Math.Clamp(y + dy, 0, _height - 1);
                _tiles[ny / Tile * TilesX + nx / Tile] = true;
            }
        }
        // Even pixels are the cells, odd ones the ways between them: also across a corner, so slanting paths do not break into dots.
        byte Worn(int x, int y) => x < _width && y < _height ? _cells[y * _width + x] : (byte)0;
        foreach (var (cell, _) in world.Trails.All)
            for (var dy = -1; dy <= 0; dy++)
            for (var dx = -1; dx <= 0; dx++)
            {
                int x = cell % _width + dx, y = cell / _width + dy;
                if (x < 0 || y < 0) continue;
                var (a, b, c, d) = (Worn(x, y), Worn(x + 1, y), Worn(x, y + 1), Worn(x + 1, y + 1));
                var i = y * 2 * _width * 2 + x * 2;
                _wear[i] = a;
                _wear[i + 1] = Math.Min(a, b);
                _wear[i + _width * 2] = Math.Min(a, c);
                _wear[i + _width * 2 + 1] = Math.Max(Math.Min(a, d), Math.Min(b, c));
            }
        if (_image is null) _image = Image.CreateFromData(_width * 2, _height * 2, false, Image.Format.R8, _wear);
        else _image.SetData(_width * 2, _height * 2, false, Image.Format.R8, _wear);
        if (_texture is null) _texture = ImageTexture.CreateFromImage(_image);
        else _texture.Update(_image);
        QueueRedraw();
    }

    private int TilesX => (_width + Tile - 1) / Tile;

    public override void _Draw()
    {
        if (_texture is null) return;
        for (var i = 0; i < _tiles.Length; i++)
        {
            if (!_tiles[i]) continue;
            int x = i % TilesX * Tile, y = i / TilesX * Tile;
            var part = new Rect2(x * 2, y * 2, Math.Min(Tile, _width - x) * 2, Math.Min(Tile, _height - y) * 2);
            // The middle of an even pixel is the middle of its cell.
            DrawTextureRectRegion(_texture, new Rect2((part.Position + Vector2.One * 0.5f) * _cell / 2, part.Size * _cell / 2), part);
        }
    }
}
