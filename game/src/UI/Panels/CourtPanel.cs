using Godot;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Law;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>A case before the community (stage С8, Л2): who, why and who saw it; the player says what is to be done. Opens by itself when people have gathered.</summary>
public sealed partial class CourtPanel : HudPanel
{
    private Label _text = null!, _when = null!;
    private Trial? _shown;
    private bool _sat;

    public string Said => _text.Text + "\n" + _when.Text;

    protected override void Build()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft); // aside: the people it is about stand in the middle
        (OffsetLeft, OffsetRight) = (10, 440);
        var column = new VBoxContainer();
        AddChild(column);
        var head = AddRow(column);
        var title = AddLabel(head, "Суд громади");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddButton(head, "court:show", "Показати", () => { if (World.Law.Court is { } t) Tools.ShowSettler(new(t.Accused)); });
        AddButton(head, "court:close", "×", () => Visible = false);
        _text = AddBody(column, wrap: true);
        _when = AddBody(column, wrap: true);
        var row = AddFlow(column);
        foreach (var v in Enum.GetValues<Verdict>())
            AddButton(row, $"court:{v}", CourtText.Name(v), () => { Sim.Enqueue(new JudgeCommand(v)); RequestRefresh(); }).ToggleMode = true;
    }

    public override void Bind() => (Visible, _shown, _sat) = (false, null, false);

    public void Toggle()
    {
        Visible = !Visible && World.Law.Court is not null;
        Refresh();
    }

    public override void Refresh()
    {
        var t = World.Law.Court;
        if (!ReferenceEquals(t, _shown)) (_shown, _sat) = (t, false);
        if (t is null) { Visible = false; return; }
        if (t is { Sits: true, Said: null } && !_sat) Visible = true;
        _sat = t.Sits;
        if (!Visible) return;
        (_text.Text, _when.Text) = (CourtText.Of(World, t), CourtText.When(World, t));
        foreach (var v in Enum.GetValues<Verdict>())
        {
            var button = Buttons[$"court:{v}"];
            button.Visible = v switch { Verdict.LetGo => t.Doubt, Verdict.Forgive => !t.Doubt, _ => true };
            button.Disabled = !CourtRules.May(World, t, v);
            button.TooltipText = CourtText.About(World, t, v);
            button.SetPressedNoSignal(t.Said == v);
        }
    }
}
