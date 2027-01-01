using System;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;

namespace Settlement.Game.View;

/// <summary>
/// A settler drawn as a figure of its race (stage R6): layered sprites from the people atlas,
/// tinted with the person's colours, in the pose of its task. The node sits at the foot, so
/// depth sorting against buildings and plants uses the same ground point as theirs. It only shows
/// what <see cref="WorldView"/> tells it; nothing here decides anything about the settler.
/// </summary>
public partial class SettlerView : Node2D
{
    internal static readonly Color SelectionColour = new(1f, 0.85f, 0.2f);
    internal static readonly Color SickColour = new(0.3f, 0.85f, 0.3f);

    private PersonLook _person = null!;
    private string _name = "";
    private readonly PersonLayer[] _layers = new PersonLayer[PersonDrawList.MaxLayers];
    private int _layerCount;
    private PersonAction _action = new(-1, null, null, false);
    private int _frame = -1;
    private Facing _facing;
    private bool _simplified;
    private float _alpha = 1;
    private bool _selected;
    private string? _soldier;
    private bool _sick;
    private float _health = 1f;
    private Marks? _marks;

    // Presentation-only state kept between frames (WorldView updates it).
    /// <summary>Metres walked so far (drives the walking frames).</summary>
    public double Walked;
    /// <summary>Last drawn ground position (to measure walking).</summary>
    public Vec2? LastGround;
    /// <summary>Current crowd offset (metres), eased towards <see cref="TargetOffset"/>.</summary>
    public Vec2 Offset;
    public Vec2 TargetOffset;
    /// <summary>In a building, at its door or outside (stage R11a).</summary>
    public Doorway Door = Doorway.Outside;
    /// <summary>What the person does in the opened building they are in (stage R11d), null elsewhere.</summary>
    public (Settlement.Simulation.Buildings.BuildingId Building, PersonAction Action, bool Asleep)? RoomAction;
    /// <summary>Written over the selected person, so it is brought up to date when somebody is selected or the families' names change.</summary>
    public string PersonName
    {
        get => _name;
        set { if (_name == value) return; _name = value; _marks?.QueueRedraw(); }
    }
    /// <summary>0 = fully inside a building (hidden) .. 1 = outside.</summary>
    public double Presence => Door.Presence;

    public PersonLook Person => _person;
    /// <summary>Wears winter clothes now (stage R7, looks only).</summary>
    public bool Winter { get; set; }
    /// <summary>Wears the hat of fox fur now.</summary>
    public bool Fur { get; set; }
    /// <summary>The last cough that was heard (<see cref="Coughs"/>).</summary>
    public long CoughTurn = -1;
    /// <summary>What is read in its face from close by (stage С6).</summary>
    public Face Face { get; set; }
    /// <summary>How grey the drawn hair is, 0..1.</summary>
    public double Grey { get; set; }
    /// <summary>Drawn size against a grown-up's: children are smaller (С3).</summary>
    public double Size { get; set; } = 1;
    public Facing Facing => _facing;
    public PersonAction Action => _action;
    public int Frame => _frame;
    public float Alpha => _alpha;
    public int LayerCount => _layerCount;
    public ReadOnlySpan<PersonLayer> Layers => _layers.AsSpan(0, _layerCount);
    public bool Simplified => _simplified;
    /// <summary>Times the figure was redrawn (the bench and the autotest check it stays low).</summary>
    public int Redraws { get; private set; }

    /// <summary>Unit whose gear the figure wears (null = civilian clothes).</summary>
    public string? GearUnit { get; private set; }

    public static SettlerView Create(PersonLook person, string name, string? gearUnit) => new() { _person = person, _name = name, GearUnit = gearUnit };

    /// <summary>Changes the look (a settler joined or left the army).</summary>
    public void SetPerson(PersonLook person, string? gearUnit)
    {
        _person = person;
        GearUnit = gearUnit;
        _action = new PersonAction(-1, null, null, false);
        QueueRedraw();
        _marks?.QueueRedraw();
    }

    /// <summary>Sets the pose; rebuilds the layers and redraws only when something visible changed.</summary>
    public void SetPose(PersonAction action, int frame, Facing facing, float alpha, bool simplified)
    {
        alpha = Mathf.Clamp(alpha, 0, 1);
        if (action == _action && frame == _frame && facing == _facing && simplified == _simplified && Mathf.Abs(alpha - _alpha) < 0.04f
            && (alpha > 0 || _alpha == 0))
            return;
        (_action, _frame, _facing, _alpha, _simplified) = (action, frame, facing, alpha, simplified);
        _layerCount = PersonDrawList.Build(PeopleSprites.Atlas, PeopleSprites.Look, _person, action, frame, facing, _layers, simplified);
        QueueRedraw();
    }

    private BeastFigure? _mount;
    private MountPose _mountPose;
    /// <summary>The great wolf under a rider (Д7); null = on foot.</summary>
    public BeastFigure? Mount => _mount;
    public MountPose MountPose => _mountPose;

    public void SetMount(BeastFigure? mount, MountPose pose)
    {
        if (mount == _mount && pose == _mountPose) return;
        var height = _mount is null != mount is null;
        (_mount, _mountPose) = (mount, pose);
        QueueRedraw();
        if (height) _marks?.QueueRedraw();
    }

    /// <summary>Where the figure is drawn against the view's own place: up in the saddle.</summary>
    public Vector2 Seat => _mount is { } m ? MountSprites.RiderAt(Vector2.Zero, m, _mountPose, _facing) : Vector2.Zero;

    /// <summary>Half the width of what is drawn.</summary>
    public float HalfWidth => _mount is { } m ? Units.ToPixels(m.Look.Radius * BeastSprites.ScaleOf(m)) : Units.ToPixels(PeopleSprites.Look.RadiusOf(_person));

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; _marks?.QueueRedraw(); }
    }

    /// <summary>Letter of the soldier's unit, null for a civilian (the gear itself is in the figure).</summary>
    public string? Soldier
    {
        get => _soldier;
        set { if (_soldier == value) return; _soldier = value; _marks?.QueueRedraw(); }
    }

    public bool Sick
    {
        get => _sick;
        set { if (_sick == value) return; _sick = value; _marks?.QueueRedraw(); }
    }

    /// <summary>Health 0..1; a bar is drawn below full health.</summary>
    public float Health
    {
        get => _health;
        set { if (Mathf.IsEqualApprox(_health, value, 0.01f)) return; _health = value; _marks?.QueueRedraw(); }
    }

    /// <summary>Sits on a log by the bonfire (stage С4).</summary>
    public bool OnLog
    {
        get => _onLog;
        set { if (_onLog == value) return; _onLog = value; QueueRedraw(); }
    }
    private bool _onLog;

    /// <summary>How far it is bent by a cough, 0..1 (stage С6); there is a puff of breath at its mouth.</summary>
    public float Cough
    {
        get => _cough;
        set { if (_cough == value || Mathf.Abs(_cough - value) < 0.08f && value > 0) return; _cough = value; QueueRedraw(); }
    }
    private float _cough;

    /// <summary>Badly wounded: lies on the ground, or in the arms of the neighbour who carries it.</summary>
    public bool Lying
    {
        get => _lying;
        set { if (_lying == value) return; _lying = value; QueueRedraw(); }
    }

    /// <summary>In somebody's arms (while <see cref="Lying"/>).</summary>
    public bool InArms
    {
        get => _inArms;
        set { if (_inArms == value) return; _inArms = value; QueueRedraw(); }
    }

    private bool _lying, _inArms;

    /// <summary>
    /// Carries a torch (stage R8: walking outdoors by night). The flame is drawn with the figure, its
    /// colour divided by the ambient so the scene light leaves it bright; its pool of light on the
    /// ground is drawn with the others (LightPoolsView).
    /// </summary>
    public bool Torch
    {
        get => _torch;
        set
        {
            if (_torch == value) return;
            _torch = value;
            QueueRedraw();
        }
    }

    private bool _torch;


    /// <summary>Bears a weapon with a name (stage С7, К5).</summary>
    public bool Named;
    /// <summary>0 = no leader, 1 = leads a squad, 2 = in the armour of a leader (Д1).</summary>
    public int Leads;

    /// <summary>How brightly it gleams now, 0..1.</summary>
    public float Gleam
    {
        get => _gleam;
        set { if (_gleam == value || Mathf.Abs(_gleam - value) < 0.1f && value > 0) return; _gleam = value; QueueRedraw(); }
    }

    private float _gleam;

    /// <summary>A small star on the tip of the blade, as bright by night as by day.</summary>
    private void DrawGleam()
    {
        if (WeaponGleam.At(PeopleSprites.Look, _person, _action, _frame, _facing, Units.Iso) is not { } tip) return;
        var s = (float)PeopleSprites.Look.FigureScale;
        var at = new Vector2((float)(tip.X * _person.WidthScale), (float)(tip.Y * _person.HeightScale)) * s;
        var a = PeopleSprites.Ambient;
        var c = new Color(1f / Mathf.Max(a.R, 0.05f), 0.95f / Mathf.Max(a.G, 0.05f), 0.7f / Mathf.Max(a.B, 0.05f), _gleam * _alpha);
        // Four thin petals and a soft glow.
        var ray = FigureHeight * 0.085f * (0.5f + 0.5f * _gleam);
        var waist = ray * 0.13f;
        DrawCircle(at, ray * 0.55f, c with { A = c.A * 0.18f }, true, -1, true);
        DrawColoredPolygon([at + new Vector2(0, -ray * 1.4f), at + new Vector2(waist, -waist), at + new Vector2(ray, 0), at + new Vector2(waist, waist),
            at + new Vector2(0, ray * 1.4f), at + new Vector2(-waist, waist), at + new Vector2(-ray, 0), at + new Vector2(-waist, -waist)], c);
    }

    /// <summary>The colour of the banner it carries (stage С7, К2), null = none.</summary>
    public Color? Banner
    {
        get => _banner;
        set { if (_banner == value) return; _banner = value; QueueRedraw(); }
    }

    private Color? _banner;

    private void DrawBanner(Color cloth) => BannerArt.Carried(this, -Units.ToPixels(PeopleSprites.Look.RadiusOf(_person)) * 1.05f, FigureHeight, cloth, _alpha, _frame);

    /// <summary>A little breath before the mouth.</summary>
    private void DrawPuff()
    {
        var h = FigureHeight;
        var side = _facing == Facing.SouthEast ? 1f : -1f;
        var at = new Vector2(side * h * (0.12f + 0.1f * _cough), -h * 0.84f);
        DrawCircle(at, h * (0.02f + 0.035f * _cough), new Color(1, 1, 1, 0.5f * _cough * _alpha), true, -1, true);
        DrawCircle(at + new Vector2(side * h * 0.07f, -h * 0.02f), h * (0.015f + 0.025f * _cough), new Color(1, 1, 1, 0.35f * _cough * _alpha), true, -1, true);
    }

    /// <summary>Screen height of the figure (pixels at zoom 1), for marks above the head.</summary>
    public float FigureHeight => Units.ToPixels(PeopleSprites.Look.HeightOf(_person) * Units.Iso.HeightScale) * (_mount is null ? 1 : MountSprites.Taller);

    public override void _Ready()
    {
        _marks = new Marks(DrawMarks);
        AddChild(_marks);
    }

    /// <summary>The figure and its shadow, lit by the scene light.</summary>
    public override void _Draw()
    {
        Redraws++;
        var radius = PeopleSprites.Look.RadiusOf(_person);
        if (_alpha > 0.01f)
        {
            if (!_inArms) PeopleSprites.Shadow(this, Vector2.Zero, _mount is { } under ? under.Look.Radius * BeastSprites.ScaleOf(under) : radius, _alpha);
            if (_onLog)
            {
                // Half a leg high, as the sitting poses are.
                var half = Units.ToPixels(radius) * 0.75f;
                var high = Units.ToPixels(0.36 * Size * Units.Iso.HeightScale * PeopleSprites.Look.FigureScale);
                DrawRect(new Rect2(-half, -high, half * 2, high), new Color(0.36f, 0.25f, 0.16f, _alpha));
                DrawSetTransform(new Vector2(0, -high), 0, new Vector2(1, 0.5f));
                DrawCircle(Vector2.Zero, half, new Color(0.66f, 0.5f, 0.33f, _alpha));
                DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.5f));
                DrawCircle(Vector2.Zero, half, new Color(0.36f, 0.25f, 0.16f, _alpha));
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            if (_lying)
            {
                // As the fallen lie (FallenView), in the arms at their height.
                var pose = PeopleSprites.Look.Fall.At(PeopleSprites.Look.Fall.Fall, true);
                DrawSetTransform(_inArms ? new Vector2(-1, -1.5f) * (Units.ToPixels(radius) * 1.6f) : Vector2.Zero,
                    Mathf.DegToRad((float)pose.Angle), new Vector2(1, (float)pose.Height));
            }
            else if (_cough > 0) DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 1 - _cough * (float)PeopleSprites.Look.Coughs.Bow / FigureHeight));
            if (_mount is { } mount) BeastSprites.Draw(this, Vector2.Zero, mount, _mountPose.Anim, _mountPose.Frame, _mountPose.Facing);
            PeopleSprites.Draw(this, Seat, _person, new PersonPose(_action, _frame, _facing), _layers.AsSpan(0, _layerCount), _alpha);
            if (_lying || _cough > 0) DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            if (_cough > 0 && !_lying && _facing is not (Facing.NorthEast or Facing.NorthWest)) DrawPuff();
            if (_banner is { } cloth && !_lying) DrawBanner(cloth);
            if (_torch) TorchArt.Draw(this, Units.ToPixels(PeopleSprites.Look.RadiusOf(_person)), FigureHeight, _alpha);
            if (_gleam > 0 && !_lying) DrawGleam();
        }
    }

    /// <summary>Sickness, health bar, selection and name: drawn over the figure, never darkened by night.</summary>
    private void DrawMarks(Marks m)
    {
        var radius = PeopleSprites.Look.RadiusOf(_person);
        var top = -FigureHeight;
        if (_sick)
        {
            var c = new Vector2(-Units.ToPixels(0.6), top - 3);
            m.DrawLine(c + new Vector2(-3, 0), c + new Vector2(3, 0), SickColour, 2f);
            m.DrawLine(c + new Vector2(0, -3), c + new Vector2(0, 3), SickColour, 2f);
        }
        var r = Units.ToPixels(radius) * 1.3f;
        if (_health < 0.999f)
        {
            var bar = new Rect2(-r, 3, 2 * r, 2.5f);
            m.DrawRect(bar, new Color(0, 0, 0, 0.7f));
            m.DrawRect(bar with { Size = new Vector2(2 * r * Mathf.Clamp(_health, 0, 1), 2.5f) },
                new Color(1 - _health, 0.3f + 0.6f * _health, 0.2f));
        }
        if (_selected)
        {
            m.DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.5f));
            m.DrawArc(Vector2.Zero, r + 3, 0, Mathf.Tau, 24, SelectionColour, 2f * m.Small);
            m.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            var label = _soldier is { } letter ? $"{_name} [{letter}]" : _name;
            m.Caption(new Vector2(0, top), label, 12, Colors.White, up: 6);
        }
    }
}
