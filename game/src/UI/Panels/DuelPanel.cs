using Godot;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>The leader of a band calls our commander out (stage С7, К2): the player answers for them.</summary>
public sealed partial class DuelPanel : HudPanel
{
    private Label _text = null!, _left = null!;

    public string Said => _text.Text;

    protected override void Build()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        OffsetLeft = -240;
        OffsetRight = 240;
        OffsetTop = -190;
        OffsetBottom = -190;
        var column = new VBoxContainer();
        AddChild(column);
        _text = AddLabel(column, "", 460);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _left = AddBody(column);
        var row = AddRow(column);
        AddButton(row, "duel:yes", "Прийняти виклик", () => Answer(true));
        AddButton(row, "duel:no", "Відмовитись", () => Answer(false), "Загін трохи занепаде духом");
    }

    public override void Refresh()
    {
        var offered = DuelRules.Now(World) is { Duel: { Phase: DuelPhase.Offered } duel } ? duel : null;
        var text = offered is null ? "" : GearText.Call(World, offered);
        Visible = text.Length > 0;
        if (!Visible) return;
        _text.Text = text;
        _left.Text = GearText.Left(offered!);
    }

    private void Answer(bool accept)
    {
        if (DuelRules.Now(World) is { } now) Sim.Enqueue(new AnswerDuelCommand(now.Raid.Id, accept));
        Visible = false;
        RequestRefresh();
    }
}
