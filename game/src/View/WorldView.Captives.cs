using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Presentation.People;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Game.View;

/// <summary>Those who yielded, the banner of an enemy band and the banners taken (stage С7, К3).</summary>
public partial class WorldView
{
    private readonly Dictionary<int, EnemyView> _captives = new();
    private readonly Dictionary<BuildingId, TrophyView> _trophies = new();
    public IReadOnlyDictionary<int, EnemyView> CaptiveViews => _captives;
    public IReadOnlyDictionary<BuildingId, TrophyView> TrophyViews => _trophies;

    private void SyncCaptives(GameWorld world, double alpha)
    {
        var look = PeopleSprites.Look;
        foreach (var x in world.Captives)
        {
            if (!_captives.TryGetValue(x.Id, out var view))
            {
                _enemyLayer.AddChild(_captives[x.Id] = view = new EnemyView { Tame = true, Name = "Captive" + x.Id });
                view.Wear(EnemyLooks.For(look, world, x), x.Name);
            }
            var action = EnemyLooks.Action(look, world, x);
            view.Visible = action is not null;
            if (action is not { } does) continue;
            var ground = x.PreviousPosition + (x.Position - x.PreviousPosition) * alpha;
            view.Position = Units.ToScreen(ground);
            if (view.LastGround is { } last) view.Walked += ground.DistanceTo(last);
            view.LastGround = ground;
            var way = x.Position - x.PreviousPosition;
            var anim = look.Animation(view.Person!.Race, look.AnimationNames[does.Anim]);
            view.SetPose(does, PersonAnimator.Frame(anim, way.Length > 1e-6, view.Walked, (_sim!.Clock.CurrentTick + alpha) * _sim.Clock.TickDuration, view.Person.Phase),
                PersonAnimator.FacingOf(way, view.Facing), (GetViewport()?.GetCamera2D()?.Zoom.X ?? 1f) < SimplifiedZoom);
        }
        if (_captives.Count > world.Captives.Count)
            foreach (var id in _captives.Keys.Where(id => CaptiveRules.Find(world, id) is null).ToList())
            {
                _captives.Remove(id, out var gone);
                gone!.QueueFree();
            }
        SyncTrophies(world);
        SyncHeads(world);
    }

    /// <summary>In an opened stockade they lie on the bunks (their ids are below zero: they are no settlers).</summary>
    private void LockedUp(GameWorld world)
    {
        var look = PeopleSprites.Look;
        foreach (var x in world.Captives)
        {
            if (x is not { State: CaptiveState.Held, Prison: { } prison } || CaptiveRules.IsAtWork(world, x)
                || !_buildings.TryGetValue(prison, out var room) || room.Open <= 0 || _captives.GetValueOrDefault(x.Id)?.Person is not { } person) continue;
            if (!_roomGuests.TryGetValue(prison, out var list)) _roomGuests[prison] = list = [];
            list.Add(new Settlement.Presentation.Interiors.RoomGuest(-x.Id, RoomTask.Lie, list.Count, true, look.HeightOf(person) / look.FigureScale, person.Tint(TintKey.Skin), person.Tint(TintKey.Hair)));
        }
    }

    /// <summary>The colour of a faction's banner carried by the leader of its band; null = he has none.</summary>
    private static Color? BandBanner(GameWorld world, Enemy e) =>
        world.Raids.FirstOrDefault(r => r.Id == e.Raid) is { } raid && MoraleRules.IsChief(raid, e) && CaptiveRules.HasBanner(world, raid) ? FactionColour(world, raid.Faction!) : null;

    private static Color FactionColour(GameWorld world, string faction) => new(world.Defs.Factions.FirstOrDefault(f => f.Id == faction)?.Color ?? "#8a1f1a");

    private void SyncTrophies(GameWorld world)
    {
        if (world.Trophies.Count == 0 && _trophies.Count == 0) return;
        var hung = CaptiveRules.Hung(world);
        // All hang at the first barracks.
        var barracks = hung == 0 ? null : world.Buildings.FirstOrDefault(b => world.Defs.Building(b.DefId).Barracks is not null && world.IsComplete(b.Id));
        foreach (var id in _trophies.Keys.Where(id => id != barracks?.Id).ToList())
        {
            _trophies.Remove(id, out var gone);
            gone!.QueueFree();
        }
        if (barracks is null) return;
        if (!_trophies.TryGetValue(barracks.Id, out var view))
        {
            _settlerLayer.AddChild(_trophies[barracks.Id] = view = new TrophyView { Name = "Trophies" });
            var def = world.Defs.Building(barracks.DefId);
            view.Position = Units.ToScreen(barracks.Footprint.ToWorld(new Vec2(def.Width * 0.28, def.Depth / 2 + 0.5)));
        }
        view.Show([.. world.Trophies.TakeLast(hung).Select(t => FactionColour(world, t.Faction))]);
    }

    private HeadView? _heads;

    /// <summary>On the other side of the door from the banners.</summary>
    private void SyncHeads(GameWorld world)
    {
        var hung = world.Heads.Count == 0 ? 0 : HeadRules.Hung(world);
        if (hung == 0) { _heads?.QueueFree(); _heads = null; return; }
        if (_heads is null) _settlerLayer.AddChild(_heads = new HeadView { Name = "Heads" });
        var barracks = world.Buildings.First(b => world.Defs.Building(b.DefId).Barracks is not null && world.IsComplete(b.Id));
        var def = world.Defs.Building(barracks.DefId);
        // On the wall under the eaves: over the door, or at the back when that is what the camera sees. The node itself stands before the house, to be drawn over it.
        Vector2 At(double x, double y) => Units.ToScreen(barracks.Footprint.ToWorld(new Vec2(x, y * def.Depth)));
        var front = At(0, 0.5).Y > At(0, -0.5).Y;
        var (yard, wall) = front ? (0.5, 0.235) : (-0.5, -0.435);
        _heads.Position = At(0, yard);
        _heads.Show([.. Enumerable.Range(0, hung).Select(i => At(i * 1.3, wall) - At(0, yard) - new Vector2(0, Units.ToPixels(2.75)))], [.. world.Heads.TakeLast(hung).Select(h => h.Kind)]);
    }

    /// <summary>Heads of monsters seen on the barracks.</summary>
    public int HeadsShown => _heads?.Count ?? 0;

    private void ClearCaptives()
    {
        _heads?.QueueFree();
        _heads = null;
        foreach (var v in _captives.Values) v.QueueFree();
        foreach (var v in _trophies.Values) v.QueueFree();
        _captives.Clear();
        _trophies.Clear();
    }
}
