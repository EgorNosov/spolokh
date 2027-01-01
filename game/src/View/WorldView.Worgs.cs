using System.Collections.Generic;
using System.Linq;
using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;
using Settlement.Presentation.Sound;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;
using Settlement.Simulation.Worgs;

namespace Settlement.Game.View;

/// <summary>The settlement's great wolves, on their own feet and under their riders (stage "New troops", Д7).</summary>
public partial class WorldView
{
    private const string WorgLook = "worg";
    private readonly Dictionary<int, AnimalView> _worgs = new();
    private int? _selectedWorg;

    public AnimalView? GetWorgView(int id) => _worgs.GetValueOrDefault(id);

    public int? WorgAtCanvas(Vector2 canvas) => _worgs
        .Where(kv => kv.Value.Visible && Math.Abs(canvas.X - kv.Value.Position.X) <= kv.Value.HalfWidth && canvas.Y <= kv.Value.Position.Y + kv.Value.HalfWidth / 2
            && canvas.Y >= kv.Value.Position.Y - kv.Value.FigureHeight)
        .OrderByDescending(kv => kv.Value.Position.Y).ThenBy(kv => kv.Key).Select(kv => (int?)kv.Key).FirstOrDefault();

    public void SetSelectedWorg(int? id)
    {
        if (_selectedWorg is { } old && _worgs.TryGetValue(old, out var view)) view.Selected = false;
        _selectedWorg = id;
        if (id is { } now && _worgs.TryGetValue(now, out var chosen)) chosen.Selected = true;
    }

    private void ClearWorgs()
    {
        foreach (var v in _worgs.Values) v.QueueFree();
        _worgs.Clear();
        _selectedWorg = null;
    }

    private static BeastFigure WorgFigure(GameWorld w, Worg x) =>
        BeastLooks.Figure(BeastSprites.Looks.Beast(WorgLook)!, w.Seed, 2_000_000L + x.Id) with { Size = Math.Round(WorgRules.Size(w, x), 2) };

    private void SyncWorgs(GameWorld world, double alpha)
    {
        foreach (var id in _worgs.Keys.Where(id => !world.Worgs.All.ContainsKey(id)).ToList())
        {
            _worgs.Remove(id, out var view);
            view!.QueueFree();
            if (_selectedWorg == id) _selectedWorg = null;
        }
        var time = (_sim.Clock.CurrentTick + alpha) * _sim.Clock.TickDuration;
        foreach (var x in world.Worgs.All.Values)
        {
            var figure = WorgFigure(world, x);
            if (!_worgs.TryGetValue(x.Id, out var view))
            {
                view = AnimalView.Create(figure, x.Id * 3 % BeastLooks.Facings);
                view.Name = "Worg" + x.Id;
                _animalLayer.AddChild(view);
                _worgs[x.Id] = view;
                view.Selected = _selectedWorg == x.Id;
            }
            view.Visible = !x.Out && !x.Mounted;
            var ground = x.PreviousPosition + (x.Position - x.PreviousPosition) * alpha;
            view.Position = Units.ToScreen(ground);
            if (view.LastGround is { } last) view.Walked += ground.DistanceTo(last);
            view.LastGround = ground;
            if (view.Selected) view.Caption = x.Name;
            var moving = x.Position.DistanceTo(x.PreviousPosition) > 1e-6;
            var index = figure.Look.AnimationIndex(moving ? x.Activity == WorgActivity.Running ? "run" : "walk" : x.Activity == WorgActivity.Fighting ? "strike" : x.Activity == WorgActivity.Lying ? "lie" : "idle");
            var steps = figure.Look.Animations[index];
            view.Show(figure, index, x.Activity == WorgActivity.Fighting && !moving
                    ? EnemyLooks.StrikeFrame(steps.Frames.Count, x.Cooldown, WorgRules.Def(world).Cooldown)
                    : PersonAnimator.Frame(steps.Frames.Count, steps.Stride * figure.Size, steps.Fps, moving, view.Walked, time, figure.Phase),
                BeastLooks.FacingOf(x.Position - x.PreviousPosition, view.Facing));
        }
    }

    private void WorgFalls(WorgDied e)
    {
        if (!_worgs.TryGetValue(e.Id, out var view)) return;
        var stand = view.Figure.Look.AnimationIndex("idle");
        AddFallen(FallenView.Create(view.Position, GameTime, view.Facing is 0 or 1 or 7, view.Figure, stand, 0, view.Facing));
    }

    private void WorgSounds(WorgHeard e) => Sounds?.Frame.Cues.Add(new SoundCue(e.Growls ? "bark" : "howl", e.At, 3_000_000 + e.Id));

    /// <summary>A rider sits in the saddle: his wolf is drawn with him, in one figure. Returns what he does there; null = he is on foot.</summary>
    private PersonAction? PoseRider(GameWorld world, Settler s, SettlerView view, bool moving, double time)
    {
        if (s.Soldier is not { Mounted: true } soldier || WorgRules.Of(world, s) is not { } wolf)
        {
            view.SetMount(null, default);
            return null;
        }
        var figure = WorgFigure(world, wolf);
        var fights = !moving && soldier.Target is not null && s.Activity == SettlerActivity.Fighting;
        var unit = world.Defs.Unit(soldier.Unit);
        view.SetMount(figure, MountSprites.Pose(figure, moving ? "run" : fights ? "strike" : "idle", moving, view.Walked, time,
            fights ? EnemyLooks.StrikeFrame(3, soldier.Cooldown, unit.Cooldown) : 0, view.Facing));
        return EnemyLooks.Riding(PeopleSprites.Look, fights);
    }
}
