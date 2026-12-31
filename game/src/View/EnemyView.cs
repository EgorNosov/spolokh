using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;

namespace Settlement.Game.View;

/// <summary>
/// An enemy: people (bandits, factions' warriors) as figures from the people atlas in the pose of
/// what they do, beasts and monsters
/// from the beast atlas, all with a thin red ring at their feet.
/// </summary>
public partial class EnemyView : Node2D
{
    /// <summary>Whose body it is (Д5); 0 = nobody's.</summary>
    public Settlement.Simulation.Population.SettlerId Risen { get; set; }

    private static readonly Color Rim = new(0.9f, 0.15f, 0.1f);
    private static readonly Color Yielded = new(0.92f, 0.9f, 0.82f);
    private static readonly Color SelectionColour = new(1f, 0.85f, 0.2f);

    private string _name = "";
    private float _radius;
    private float _hp = 1f;
    private float _eyes;
    private bool _selected;
    private Marks? _marks;
    private PersonLook? _person;
    private BeastFigure? _beast;
    private BeastFigure? _mount;
    private MountPose _mountPose;
    private int _beastAnim = -1;
    private readonly PersonLayer[] _layers = new PersonLayer[PersonDrawList.MaxLayers];
    private int _layerCount;
    private PersonAction _action = new(-1, null, null, false);
    private int _frame = -1;
    private Facing _facing = Facing.SouthWest;
    private bool _simplified;

    /// <summary>Metres walked (walking frames).</summary>
    public double Walked;
    public Settlement.Core.Geometry.Vec2? LastGround;

    /// <summary>The person drawn; null for a beast.</summary>
    public PersonLook? Person => _person;
    /// <summary>The beast drawn; null for people.</summary>
    public BeastFigure? Beast => _beast;
    /// <summary>The beast under a rider; null = on foot.</summary>
    public BeastFigure? Mount => _mount;
    public MountPose MountPose => _mountPose;
    public string? BeastAction => _beast is { } b && _beastAnim >= 0 ? b.Look.Animations[_beastAnim].Name : null;
    /// <summary>The beast's way in eighths of a circle.</summary>
    public int BeastFacing { get; private set; } = 2;
    public PersonAction Action => _action;
    public Facing Facing => _facing;
    public int Frame => _frame;
    /// <summary>Screen height of what is drawn (pixels at zoom 1).</summary>
    public float FigureHeight => _person is { } p ? Units.ToPixels(PeopleSprites.Look.HeightOf(p) * Units.Iso.HeightScale) * (_mount is null ? 1 : MountSprites.Taller)
        : _beast is { } b ? Units.ToPixels(b.Look.Height * 1.3 * BeastSprites.ScaleOf(b) * Units.Iso.HeightScale) : _radius;
    /// <summary>Half the width of what is drawn.</summary>
    public float HalfWidth => _radius;

    /// <summary>Gives a figure made without one its person.</summary>
    public void Wear(PersonLook person, string name) => (_person, _name, _radius) = (person, name, Units.ToPixels(PeopleSprites.Look.RadiusOf(person)) * 1.3f);

    /// <param name="mount">The beast it rides; null = on foot.</param>
    public static EnemyView Create(PersonLook person, string name, BeastFigure? mount = null) =>
        new()
        {
            _person = person, _name = name, _mount = mount,
            _radius = mount is null ? Units.ToPixels(PeopleSprites.Look.RadiusOf(person)) * 1.3f : Units.ToPixels(mount.Look.Radius * BeastSprites.ScaleOf(mount)),
        };

    public static EnemyView Create(BeastFigure beast, string name) =>
        new() { _beast = beast, _name = name, _radius = Units.ToPixels(beast.Look.Radius * BeastSprites.ScaleOf(beast)) };

    /// <summary>Sets the pose of a beast; redraws only when something visible changed.</summary>
    public void SetBeastPose(int anim, int frame, int facing)
    {
        if (anim == _beastAnim && frame == _frame && facing == BeastFacing) return;
        (_beastAnim, _frame, BeastFacing) = (anim, frame, facing);
        QueueRedraw();
    }

    /// <summary>Sets the pose of a figure; redraws only when something visible changed.</summary>
    public void SetPose(PersonAction action, int frame, Facing facing, bool simplified)
    {
        if (_person is null || action == _action && frame == _frame && facing == _facing && simplified == _simplified) return;
        (_action, _frame, _facing, _simplified) = (action, frame, facing, simplified);
        _layerCount = PersonDrawList.Build(PeopleSprites.Atlas, PeopleSprites.Look, _person, action, frame, facing, _layers, simplified);
        QueueRedraw();
    }

    /// <summary>Sets the pose of the beast under a rider; redraws only when something visible changed.</summary>
    public void SetMountPose(MountPose pose)
    {
        if (pose == _mountPose) return;
        _mountPose = pose;
        QueueRedraw();
    }

    /// <summary>Share of hit points left, 0..1.</summary>
    public float HpShare
    {
        get => _hp;
        set { if (Mathf.IsEqualApprox(_hp, value, 0.01f)) return; _hp = value; QueueRedraw(); }
    }

    /// <summary>How much a beast's eyes shine now, 0 by day..1 in the dark.</summary>
    public float EyeGlow
    {
        get => _eyes;
        set { if ((_beast ?? _mount) is not { Look.EyesGlow: true } || Mathf.IsEqualApprox(_eyes, value, 0.01f)) return; _eyes = value; QueueRedraw(); }
    }

    /// <summary>One who yielded: a white ring instead of the red one, no health bar (stage С7, К3).</summary>
    public bool Tame { get; init; }

    /// <summary>The colour of the banner it carries, null = none.</summary>
    public Color? Banner
    {
        get => _banner;
        set { if (_banner == value) return; _banner = value; QueueRedraw(); }
    }

    private Color? _banner;

    private bool _loot;
    /// <summary>A rider's booty hangs behind the saddle (Д6).</summary>
    public bool Loot
    {
        get => _loot;
        set { if (_loot == value) return; _loot = value; QueueRedraw(); }
    }

    private bool _torch;
    /// <summary>One who came to burn holds a torch until it is thrown (Д2).</summary>
    public bool Torch
    {
        get => _torch;
        set { if (_torch == value) return; _torch = value; QueueRedraw(); }
    }

    private bool _far;
    /// <summary>Seen from afar: no health bar (the marks on the map tell who is there); the selected one keeps it.</summary>
    public bool Far
    {
        get => _far;
        set { if (_far == value) return; _far = value; QueueRedraw(); }
    }

    /// <summary>The bare shape for the silhouette of a hidden enemy.</summary>
    public void DrawShape(CanvasItem item, Vector2 foot)
    {
        if (_person is { } person)
        {
            if (_mount is { } mount) BeastSprites.Draw(item, foot, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing, near: false);
            if (_layerCount > 0) PeopleSprites.Draw(item, RiderAt(foot), person, _layers.AsSpan(0, 1), 1);
        }
        else if (_beast is { } beast && _beastAnim >= 0) BeastSprites.Draw(item, foot, beast, _beastAnim, _frame, BeastFacing, near: false);
    }

    /// <summary>The whole figure, for a mark on the map.</summary>
    public void DrawFigure(CanvasItem item, Vector2 foot)
    {
        if (_person is { } person)
        {
            if (_mount is { } mount) BeastSprites.Draw(item, foot, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing, near: false);
            PeopleSprites.Draw(item, RiderAt(foot), person, _layers.AsSpan(0, _layerCount), 1);
        }
        else DrawShape(item, foot);
    }

    private Vector2 RiderAt(Vector2 foot) => _mount is { } mount ? MountSprites.RiderAt(foot, mount, _mountPose, _facing) : foot;

    /// <summary>The great wolf that falls with its rider; null = on foot.</summary>
    public FallenView? FallenMount(double now) => _mount is { } mount && _layerCount > 0
        ? FallenView.Create(Position + new Vector2(0, -0.1f), now, _facing is Facing.SouthEast or Facing.NorthEast, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing) : null;

    /// <summary>The body it leaves when killed; null = it was never drawn.</summary>
    public FallenView? Fallen(double now) =>
        _person is { } person ? _layerCount == 0 ? null : _mount is not null ? FallenView.Thrown(Position + new Vector2(_radius * 0.7f, _radius * 0.35f), now, person, _facing) : FallenView.Create(Position, now, _facing is Facing.SouthEast or Facing.NorthEast, person, new PersonPose(_action, _frame, _facing), _layers.AsSpan(0, _layerCount))
        : _beast is { } beast && _beastAnim >= 0 ? FallenView.Create(Position, now, BeastFacing is 0 or 1 or 7, beast, _beastAnim, _frame, BeastFacing) : null;

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; QueueRedraw(); }
    }

    public override void _Draw()
    {
        if (_person is { } person)
        {
            PeopleSprites.Shadow(this, Vector2.Zero, _mount is { } under ? under.Look.Radius * BeastSprites.ScaleOf(under) : PeopleSprites.Look.RadiusOf(person), 1);
            DrawRing();
            if (_mount is { } mount)
            {
                BeastSprites.Draw(this, Vector2.Zero, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing);
                if (_eyes > 0) BeastSprites.DrawEyes(this, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing, _eyes);
            }
            // The sacks are behind the rider: hidden by him when he comes, before him when he rides away.
            var away = _facing is Facing.NorthEast or Facing.NorthWest;
            if (_loot && !away) MountSprites.DrawLoot(this, _mount!, _mountPose, _facing);
            PeopleSprites.Draw(this, RiderAt(Vector2.Zero), person, new PersonPose(_action, _frame, _facing), _layers.AsSpan(0, _layerCount), 1);
            if (_loot && away) MountSprites.DrawLoot(this, _mount!, _mountPose, _facing);
            if (_torch) TorchArt.Draw(this, Units.ToPixels(PeopleSprites.Look.RadiusOf(person)), FigureHeight);
            if (_banner is { } cloth) BannerArt.Carried(this, -_radius * 0.8f, FigureHeight, cloth, 1, _frame);
        }
        else if (_beast is { } beast)
        {
            PeopleSprites.Shadow(this, Vector2.Zero, beast.Look.Radius * BeastSprites.ScaleOf(beast), 1);
            DrawRing();
            BeastSprites.Draw(this, Vector2.Zero, beast, _beastAnim, _frame, BeastFacing);
            if (_eyes > 0) BeastSprites.DrawEyes(this, beast, _beastAnim, _frame, BeastFacing, _eyes);
        }

        if (_marks is null)
        {
            _marks = new Marks(DrawMarks);
            AddChild(_marks);
        }
        _marks.QueueRedraw();
    }

    /// <summary>The red ring under an enemy's feet: tells foe from settler at a glance, by night as well. A mark: not drawn while the interface is hidden.</summary>
    private void DrawRing()
    {
        if ((GetViewport().CanvasCullMask & Marks.Layer) == 0) return;
        var a = PeopleSprites.Ambient;
        var rim = Tame ? Yielded : Rim;
        var c = new Color(rim.R / Mathf.Max(a.R, 0.05f), rim.G / Mathf.Max(a.G, 0.05f), rim.B / Mathf.Max(a.B, 0.05f), 0.75f);
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.5f));
        DrawArc(Vector2.Zero, _radius, 0, Mathf.Tau, 24, c, Mathf.Min(1.4f, 3.5f / Mathf.Max(0.1f, GetGlobalTransformWithCanvas().Scale.Y)), true);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>Health bar, selection and name: not darkened by the scene light.</summary>
    private void DrawMarks(Marks m)
    {
        var r = _radius;
        if (!Tame && _hp < 0.999f && (!_far || _selected))
        {
            var bar = new Rect2(-r, 3, 2 * r, 3);
            m.DrawRect(bar, new Color(0, 0, 0, 0.7f));
            m.DrawRect(bar with { Size = new Vector2(2 * r * Mathf.Clamp(_hp, 0, 1), 3) }, new Color(0.9f, 0.2f, 0.15f));
        }

        if (_selected)
        {
            m.DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.5f));
            m.DrawArc(Vector2.Zero, r + 3, 0, Mathf.Tau, 24, SelectionColour, 2f * m.Small);
            m.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            m.Caption(new Vector2(0, -FigureHeight), _name, 12, Colors.White, up: 6);
        }
    }
}
