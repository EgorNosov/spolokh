using Godot;
using Settlement.Game.Bridge;
using Settlement.Simulation.Military;

namespace Settlement.Game.View;

/// <summary>A weapon or armour lying where its owner fell (stage С7, К2). Looks only.</summary>
public partial class DroppedView : Node2D
{
    private Texture2D _icon = null!;
    private float _turn;

    public static DroppedView Create(FieldGear gear, Texture2D icon) =>
        new() { Name = "Gear" + gear.Id, Position = Units.ToScreen(gear.Position), _icon = icon, _turn = gear.Id * 2.4f };

    public override void _Draw()
    {
        var size = Units.ToPixels(2.1) * (float)PeopleSprites.Look.FigureScale;
        PeopleSprites.Shadow(this, Vector2.Zero, 0.3, 0.8f);
        DrawSetTransform(Vector2.Zero, Mathf.Sin(_turn) * 0.9f, new Vector2(1, 0.7f));
        DrawTextureRect(_icon, new Rect2(-size / 2, -size / 2, size, size), false);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}

/// <summary>The ring in which the leaders fight, or wait for the answer (stage С7, К2).</summary>
public partial class DuelView : Node2D
{
    private float _radius;

    /// <summary>Around both of them; its node lies at the far edge, so the fighters are drawn over it.</summary>
    public void Show(Vector2 at, float radius)
    {
        Position = at - new Vector2(0, radius / 2);
        if (Mathf.Abs(radius - _radius) < 1) return;
        _radius = radius;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawSetTransform(new Vector2(0, _radius / 2), 0, new Vector2(1, 0.5f));
        DrawCircle(Vector2.Zero, _radius, new Color(0.35f, 0.24f, 0.12f, 0.16f));
        DrawArc(Vector2.Zero, _radius, 0, Mathf.Tau, 48, new Color(0.95f, 0.78f, 0.35f, 0.75f), Units.ToPixels(0.09), true);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
