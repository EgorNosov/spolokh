using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;

namespace Settlement.Game.View;

/// <summary>A cow or a sheep (stage С5), drawn from the beast atlas in the pose of what it does.</summary>
public partial class AnimalView : Node2D
{
    private static readonly Color SelectionColour = new(1f, 0.85f, 0.2f);

    private BeastFigure _figure = null!;
    private Marks? _marks;
    private int _anim = -1, _frame = -1;
    private bool _selected;

    /// <summary>Metres walked (walking frames).</summary>
    public double Walked;
    /// <summary>When its bell was last thought of (every few game seconds); -1 = not yet.</summary>
    public int Beat = -1;
    public Settlement.Core.Geometry.Vec2? LastGround;
    public string Caption { get; set; } = "";
    /// <summary>What a fox has in its teeth, lying.</summary>
    public BeastFigure? Carried { get; set; }
    /// <summary>Its way in eighths of a circle.</summary>
    public int Facing { get; private set; } = 7;
    public BeastFigure Figure => _figure;
    public string? Action => _anim >= 0 ? _figure.Look.Animations[_anim].Name : null;
    public float FigureHeight => Units.ToPixels(_figure.Look.Height * 1.2 * BeastSprites.ScaleOf(_figure) * Units.Iso.HeightScale);
    public float HalfWidth => Units.ToPixels(_figure.Look.Radius * BeastSprites.ScaleOf(_figure));

    public static AnimalView Create(BeastFigure figure, int facing) => new() { _figure = figure, Facing = facing };

    /// <summary>Sets size and pose; redraws only when something visible changed.</summary>
    public void Show(BeastFigure figure, int anim, int frame, int facing)
    {
        if (figure == _figure && anim == _anim && frame == _frame && facing == Facing) return;
        (_figure, _anim, _frame, Facing) = (figure, anim, frame, facing);
        QueueRedraw();
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; QueueRedraw(); }
    }

    public override void _Draw()
    {
        if (_anim < 0) return;
        PeopleSprites.Shadow(this, Vector2.Zero, _figure.Look.Radius * BeastSprites.ScaleOf(_figure), 1);
        BeastSprites.Draw(this, Vector2.Zero, _figure, _anim, _frame, Facing);
        if (Carried is { } prey)
        {
            var ahead = Mathf.Tau * Facing / BeastLooks.Facings;
            var mouth = Units.ToScreen(new Settlement.Core.Geometry.Vec2(Mathf.Cos(ahead), Mathf.Sin(ahead))) * (float)(_figure.Look.Length * 1.3 * BeastSprites.ScaleOf(_figure));
            BeastSprites.Draw(this, mouth - new Vector2(0, FigureHeight * 0.3f), prey, prey.Look.AnimationIndex("lie"), 0, (Facing + 2) % BeastLooks.Facings);
        }
        if (_marks is null)
        {
            if (!_selected) return;
            _marks = new Marks(DrawMarks);
            AddChild(_marks);
        }
        _marks.QueueRedraw();
    }

    private void DrawMarks(Marks m)
    {
        if (!_selected) return;
        m.DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.5f));
        m.DrawArc(Vector2.Zero, HalfWidth + 3, 0, Mathf.Tau, 24, SelectionColour, 2f);
        m.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        var font = ThemeDB.FallbackFont;
        var width = font.GetStringSize(Caption, HorizontalAlignment.Left, -1, 12).X;
        m.DrawString(font, new Vector2(-width / 2, -FigureHeight - 6), Caption, HorizontalAlignment.Left, -1, 12, Colors.White);
    }
}
