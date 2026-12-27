using System.Text;
using Godot;
using Settlement.Core.Defs;
using Settlement.Game.Controls;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>
/// At the upper left: the present step of the tutorial, else what the village needs most now (stage «Перші кроки»).
/// The button it speaks of glows in the building bar.
/// </summary>
public sealed partial class GuidePanel : HudPanel
{
    public const float PanelWidth = 330;

    private Label _title = null!, _text = null!, _why = null!, _goals = null!, _paused = null!;
    private string? _hushed;

    /// <summary>The advice line is wanted (settings).</summary>
    public bool AdviceShown { get; set; } = true;
    /// <summary>There is something to say.</summary>
    public bool HasWords { get; private set; }
    /// <summary>The building it speaks of.</summary>
    public string? Building { get; private set; }
    public string Words => string.Join("\n", new[] { _title.Text, _text.Text, _goals.Text, _why.Text });
    /// <summary>"Show": the player wants to see the button of this building.</summary>
    public event Action<string>? BuildingRequested;

    protected override void Build()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        OffsetLeft = 10;
        CustomMinimumSize = new Vector2(PanelWidth, 0);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        AddChild(column);
        _title = AddBody(column, 18, wrap: true);
        _text = AddBody(column, 14, wrap: true);
        _goals = AddBody(column, 14, wrap: true);
        _why = AddBody(column, 13, wrap: true);
        _why.AddThemeColorOverride("font_color", Shell.Art.Faint);
        _paused = AddBody(column, 13, wrap: true);
        _paused.AddThemeColorOverride("font_color", Shell.Art.Bad);
        var row = AddFlow(column);
        AddButton(row, "guide:show", "Показати", () => { if (Building is { } b) BuildingRequested?.Invoke(b); }, "Відкрити цю будівлю внизу");
        AddButton(row, "guide:next", "Далі", () => { Sim.Enqueue(new NextTutorialStepCommand()); RequestRefresh(); });
        AddButton(row, "guide:end", "Пропустити навчання", () => { Sim.Enqueue(new EndTutorialCommand()); RequestRefresh(); }, "Село лишиться вашим, але почнуться напади");
        AddButton(row, "guide:hush", "Зрозуміло", () => { _hushed = _said; RequestRefresh(); }, "Сховати, поки порадник не скаже чогось іншого. Зовсім вимкнути його можна в налаштуваннях");
    }

    private string? _said;

    public override void Bind() => (_hushed, _said) = (null, null);

    public override void Refresh()
    {
        if (TutorialRules.Current(World) is { } step) ShowStep(step);
        else ShowAdvice(AdviceShown ? Advisor.Of(World) : null);
        foreach (var label in new[] { _title, _text, _goals, _why, _paused }) label.Visible = label.Text.Length > 0;
        Buttons["guide:show"].Visible = Building is not null;
        ResetSize();
    }

    private void ShowStep(TutorialStepDef step)
    {
        HasWords = true;
        var steps = Defs.Tutorial.Steps;
        _title.Text = $"{steps.IndexOf(step) + 1}/{steps.Count}. {step.Title}";
        _text.Text = WithKeys(step.Text);
        _why.Text = step.Why.Length > 0 ? "Навіщо: " + step.Why : "";
        var goals = new StringBuilder();
        foreach (var goal in step.Goals)
        {
            var met = TutorialRules.IsMet(World, goal);
            goals.AppendLine($"{(met ? "✔" : "•")} {TutorialText.Of(Defs, goal)}: {Math.Min(goal.Count, TutorialRules.Have(World, goal))}/{goal.Count}");
        }
        _goals.Text = goals.ToString().TrimEnd();
        Building = step.Goals.FirstOrDefault(g => g.OfBuilding && World.Buildings.Count(b => b.DefId == g.Id) < g.Count)?.Id;
        _paused.Text = Sim.Clock.IsPaused ? $"Гра на паузі. {InputActions.Text(InputActions.TogglePause)} — продовжити." : "";
        Buttons["guide:next"].Visible = step.Goals.Count == 0;
        Buttons["guide:end"].Visible = step != steps[^1];
        Buttons["guide:hush"].Visible = false;
    }

    private void ShowAdvice(Advice? advice)
    {
        _said = advice?.Id;
        if (_said != _hushed) _hushed = null;
        HasWords = advice is not null && _hushed is null;
        Building = HasWords ? advice!.Building : null;
        (_title.Text, _text.Text, _goals.Text, _why.Text, _paused.Text) = ("", advice?.Text ?? "", "", advice?.Why ?? "", "");
        Buttons["guide:next"].Visible = Buttons["guide:end"].Visible = false;
        Buttons["guide:hush"].Visible = true;
    }

    /// <summary>The keys as the player has them now.</summary>
    private static string WithKeys(string text) => text
        .Replace("{camera}", string.Concat(new[] { InputActions.CameraUp, InputActions.CameraLeft, InputActions.CameraDown, InputActions.CameraRight }.Select(InputActions.Text)))
        .Replace("{pause}", InputActions.Text(InputActions.TogglePause))
        .Replace("{rotate}", $"{InputActions.Text(InputActions.RotateLeft)} і {InputActions.Text(InputActions.RotateRight)}");
}
