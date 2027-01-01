using System.Collections.Generic;
using System.Linq;
using Godot;
using Settlement.Core.Defs;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Presentation.Sound;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.World;

namespace Settlement.Game.View;

/// <summary>The herd, the wandering herder with his animals and the grazed meadows (stage С5).</summary>
public partial class WorldView
{
    private readonly Dictionary<int, AnimalView> _animals = new();
    private Node2D _animalLayer = null!;
    private GrazedView _grazed = null!;
    private PartyView? _drover;
    private int? _selectedAnimal;
    private AnimalView? _fox;
    public AnimalView? FoxView => _fox;

    public int AnimalViewCount => _animals.Count;
    public AnimalView? GetAnimalView(int id) => _animals.GetValueOrDefault(id);
    public PartyView? DroverView => _drover;
    public GrazedView Grazed => _grazed;

    private readonly Dictionary<int, HaycockView> _cocks = new();
    public IReadOnlyDictionary<int, HaycockView> Haycocks => _cocks;

    private void SyncHaycocks(GameWorld world)
    {
        foreach (var cock in world.Livestock.Cocks.Values)
        {
            if (!_cocks.TryGetValue(cock.Id, out var view)) _settlerLayer.AddChild(_cocks[cock.Id] = view = HaycockView.Create(cock));
            view.Show(cock, HayRules.IsRaining(world) || cock.Rotten > 0 && cock.Dry < 1, (float)Season.Snow);
        }
        if (_cocks.Count == world.Livestock.Cocks.Count) return;
        foreach (var id in _cocks.Keys.Where(id => !world.Livestock.Cocks.ContainsKey(id)).ToList())
        {
            _cocks.Remove(id, out var view);
            view!.QueueFree();
        }
    }

    private readonly Dictionary<int, TeamView> _teams = new();
    /// <summary>Carts and ploughs by their driver.</summary>
    public IReadOnlyDictionary<int, TeamView> Teams => _teams;

    private static readonly Color Dung = new(0.33f, 0.24f, 0.14f);

    private void SyncTeams(GameWorld world, double alpha)
    {
        foreach (var id in _teams.Keys.Where(id => !world.Livestock.Teams.ContainsKey(id)).ToList())
        {
            _teams.Remove(id, out var view);
            view!.Remove();
        }
        foreach (var (id, team) in world.Livestock.Teams)
        {
            if (!_teams.TryGetValue(id, out var view)) _teams[id] = view = TeamView.Create(_settlerLayer, "Team" + id);
            var ground = team.PreviousRig + (team.Rig - team.PreviousRig) * alpha;
            var oxen = team.PreviousOxen + (team.Oxen - team.PreviousOxen) * alpha;
            view.Position = Units.ToScreen(ground);
            if (view.LastGround is { } last) view.Rolled += ground.DistanceTo(last);
            view.LastGround = ground;
            if (team.Cart && team.Rig.DistanceTo(team.PreviousRig) > 1e-4 && Sounds?.Frame is { } heard)
            {
                // The nearest cart gives the tone.
                var strain = Math.Clamp(OxRules.Mud(world, team.Rig) / 1.5, 0, 1);
                if (heard.Sources.Where(x => x.Sound == "creak").All(x => x.At.DistanceTo(heard.Listener) > ground.DistanceTo(heard.Listener))) heard.Strain = strain;
                heard.Sources.Add(("creak", ground, 0.6 + 0.4 * strain));
            }
            var driver = world.GetSettler(new Settlement.Simulation.Population.SettlerId(id));
            var (amount, goods) = team.Dung > 0 ? (team.Dung, null) : (driver?.CargoAmount ?? 0, driver?.CargoResource);
            var loose = team.Dung > 0 || goods == world.Defs.Livestock.Hay.Resource;
            view.Show(team.Cart, oxen - ground, team.Cart ? Math.Min(1f, amount / (float)world.Defs.Livestock.Cart.Load) : 0,
                team.Dung > 0 ? Dung : goods is null ? Colors.White : Color.FromHtml(world.Defs.Resource(goods).Color), loose);
        }
    }

    private void ClearLivestock()
    {
        foreach (var v in _teams.Values) v.Remove();
        _teams.Clear();
        foreach (var v in _cocks.Values) v.QueueFree();
        _cocks.Clear();
        foreach (var v in _animals.Values) v.QueueFree();
        _animals.Clear();
        ClearWorgs();
        _drover?.QueueFree();
        _drover = null;
        _fox?.QueueFree();
        _fox = null;
        _selectedAnimal = null;
        _grazed.Clear();
        _trails.Clear();
        _trailsSeen = 0;
        _animalLayer.TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    public void SetSelectedAnimal(int? id)
    {
        if (_selectedAnimal is { } old && _animals.TryGetValue(old, out var oldView)) oldView.Selected = false;
        _selectedAnimal = id;
        if (id is { } now && _animals.TryGetValue(now, out var view)) view.Selected = true;
    }

    /// <summary>The animal whose drawn figure covers a canvas point: the one nearest the viewer.</summary>
    public int? AnimalAtCanvas(Vector2 canvas) => _animals
        .Where(kv => kv.Value.Visible && Math.Abs(canvas.X - kv.Value.Position.X) <= kv.Value.HalfWidth && canvas.Y <= kv.Value.Position.Y + kv.Value.HalfWidth / 2
            && canvas.Y >= kv.Value.Position.Y - kv.Value.FigureHeight)
        .OrderByDescending(kv => kv.Value.Position.Y).ThenBy(kv => kv.Key).Select(kv => (int?)kv.Key).FirstOrDefault();

    /// <summary>An animal of the herd or one of the wandering herder's.</summary>
    public static Animal? FindAnimal(GameWorld w, int id) =>
        w.Livestock.Animals.GetValueOrDefault(id) ?? w.Livestock.Drover?.Offers.FirstOrDefault(o => o.Animal.Id == id)?.Animal;

    private void SyncLivestock(GameWorld world, double alpha, double delta)
    {
        var gameTime = (_sim.Clock.CurrentTick + alpha) * _sim.Clock.TickDuration;
        var now = _sim.GameSeconds / world.Defs.Calendar.SecondsPerDay;
        var drover = world.Livestock.Drover;
        var count = world.Livestock.Animals.Count + (drover?.Offers.Count ?? 0);
        foreach (var a in world.Livestock.Animals.Values) Pose(a);
        if (drover is not null) foreach (var o in drover.Offers) Pose(o.Animal);
        if (_animals.Count > count)
        {
            _gone.Clear();
            foreach (var id in _animals.Keys) if (FindAnimal(world, id) is null) _gone.Add(id);
            foreach (var id in _gone)
            {
                _animals.Remove(id, out var view);
                view!.QueueFree();
                if (_selectedAnimal == id) _selectedAnimal = null;
            }
        }
        PoseDrover(world, drover, alpha, gameTime);
        PoseFox(world, alpha, gameTime);
        SyncWorgs(world, alpha);
        SyncHaycocks(world);
        SyncTeams(world, alpha);
        _grazed.Show(world, delta, (float)Season.Snow);
        _trails.Show(world, delta);

        void Pose(Animal a)
        {
            var figure = BeastSprites.Looks.For(world, a, now)!; // every kind has a look: checked at start
            if (!_animals.TryGetValue(a.Id, out var view))
            {
                view = AnimalView.Create(figure, a.Id * 3 % BeastLooks.Facings);
                view.Name = "Animal" + a.Id;
                _animalLayer.AddChild(view);
                _animals[a.Id] = view;
                view.Selected = _selectedAnimal == a.Id;
            }
            view.Visible = !HerdRules.IsUnderRoof(world, a) && !YardRules.IsIndoors(world, a);
            // Cows wear bells; they ring when one walks or shakes its head.
            if (a is { Kind: "cow", Activity: AnimalActivity.Walking or AnimalActivity.Grazing } && (int)(gameTime / 4 + a.Id * 0.37) is var beat && beat != view.Beat)
            {
                if (view.Beat >= 0 && (beat * 7 + a.Id * 3) % 5 < 2) Sounds?.Frame.Cues.Add(new SoundCue("cowbell", a.Position, 1_000_000 + a.Id));
                view.Beat = beat;
            }
            else if (a is { Kind: not "cow", Activity: AnimalActivity.Walking, Pen: { } pen } && HerdRules.HasBell(world, pen) && (int)(gameTime / 2.5) is var ring && ring != view.Beat && HerdRules.LeaderOf(world, pen)?.Id == a.Id)
            {
                Sounds?.Frame.Cues.Add(new SoundCue("cowbell", a.Position, 1_000_000 + a.Id));
                view.Beat = ring;
            }
            var ground = a.PreviousPosition + (a.Position - a.PreviousPosition) * alpha;
            view.Position = Units.ToScreen(ground);
            if (view.LastGround is { } last) view.Walked += ground.DistanceTo(last);
            view.LastGround = ground;
            if (view.Selected) view.Caption = LivestockText.Title(world, a, now);
            var index = figure.Look.AnimationIndex(BeastLooks.Action(a));
            var steps = figure.Look.Animations[index];
            var moving = a.Activity == AnimalActivity.Walking;
            view.Show(figure, index, PersonAnimator.Frame(steps.Frames.Count, steps.Stride * figure.Size, steps.Fps, moving, view.Walked, gameTime, figure.Phase),
                BeastLooks.FacingOf(a.Position - a.PreviousPosition, view.Facing));
        }
    }

    private void PoseFox(GameWorld world, double alpha, double gameTime)
    {
        if (world.Livestock.Fox is not { } fox || BeastSprites.Looks.Beast(BeastLooks.Fox) is not { } look)
        {
            _fox?.QueueFree();
            _fox = null;
            return;
        }
        var figure = BeastLooks.Figure(look, world.Seed, world.Day);
        if (_fox is null)
        {
            _fox = AnimalView.Create(figure, 0);
            _fox.Name = "Fox";
            _animalLayer.AddChild(_fox);
        }
        if (fox.Carries && _fox.Carried is null && BeastSprites.Looks.Beast(world.Defs.Livestock.Fox.Kind) is { } hen)
        {
            _fox.Carried = BeastLooks.Figure(hen, world.Seed, 1_000_000L + fox.Prey);
            _fox.QueueRedraw();
        }
        var ground = fox.PreviousPosition + (fox.Position - fox.PreviousPosition) * alpha;
        _fox.Position = Units.ToScreen(ground);
        if (_fox.LastGround is { } last) _fox.Walked += ground.DistanceTo(last);
        _fox.LastGround = ground;
        var moving = fox.Position.DistanceTo(fox.PreviousPosition) > 1e-6;
        var index = look.AnimationIndex(moving ? "walk" : "idle");
        var steps = look.Animations[index];
        _fox.Show(figure, index, PersonAnimator.Frame(steps.Frames.Count, steps.Stride * figure.Size, steps.Fps, moving, _fox.Walked, gameTime, figure.Phase),
            BeastLooks.FacingOf(fox.Position - fox.PreviousPosition, _fox.Facing));
    }

    private void PoseDrover(GameWorld world, Drover? drover, double alpha, double gameTime)
    {
        if (drover is null)
        {
            _drover?.QueueFree();
            _drover = null;
            return;
        }
        if (_drover is null)
        {
            var look = PeopleSprites.Look;
            var race = world.Defs.Race(world.PlayerRace);
            var key = PersonLooks.PartyMemberKey(1_000_000 + (int)world.Livestock.LastDroverYear, 0);
            var person = PersonLooks.For(look, race.Id, AppearanceTypes.For(race, world.Seed, (int)(key % int.MaxValue)), world.Seed, key, new SoldierGear(null, "envoy_cloak", null, null), null)
                with { Weapon = look.Prop(look.EnvoyProp) };
            _drover = PartyView.Create(Colors.White, _ => person, strength: false);
            _drover.Name = "Drover";
            _enemyLayer.AddChild(_drover);
        }
        var ground = drover.PreviousPosition + (drover.Position - drover.PreviousPosition) * alpha;
        _drover.Position = Units.ToScreen(ground);
        if (_drover.LastGround is { } last) _drover.Walked += ground.DistanceTo(last);
        _drover.LastGround = ground;
        _drover.Far = Far;
        var moving = drover.Position.DistanceTo(drover.PreviousPosition) > 1e-6;
        var name = moving ? "walk" : "idle";
        var anim = PeopleSprites.Look.AnimationIndex(name);
        _drover.Show("Мандрівний пастух", 1, 1, false);
        _drover.SetPose(anim, PersonAnimator.Frame(PeopleSprites.Look.Animation(_drover.People[0].Race, name), moving, _drover.Walked, gameTime, 0),
            PersonAnimator.FacingOf(drover.Position - drover.PreviousPosition, _drover.Facing));
    }
}
