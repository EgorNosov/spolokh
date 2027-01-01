using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Core.Defs;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The factions' own fighters (stage "New troops", Д2): who comes, their leader, arrows in the air, a house set on fire (--troops: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckTroops()
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        _keepFed = true;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        _main.Menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        await ClickButton("menu:creative");
        await Frames(5);
        var world = _main.Sim.World;
        _main.Sim.Clock.Pause();
        void Send(IGameCommand command) => _main.Sim.Enqueue(command);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        var start = world.Map.StartPosition;
        foreach (var id in new[] { "house", "storehouse" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(4, 4);
        var house = world.Buildings.First(b => b.DefId == "house");
        var look = PeopleSprites.Look;

        // ---- Each faction sends its own ----
        foreach (var faction in new[] { "chornogor", "brama", "lisovyky" })
        {
            var spot = SpotNear(world, house.Position, 34);
            Send(new SendBandCommand(faction, 7, spot));
            await Step(1);
            var raid = world.Raids.Last();
            await Frames(10);
            cam.CenterOn(Units.ToScreen(spot));
            await Frames(10);
            var kinds = raid.Members.Select(id => world.GetEnemy(id)!).ToList();
            var troops = TroopRules.Of(world, faction);
            Check($"{faction} sends its own fighters", troops.Kinds.All(k => kinds.Any(e => e.DefId == k.Unit)) && kinds.All(e => view.GetEnemyView(e.Id) is not null),
                TroopRules.Band(world, raid));
            Check($"{faction}'s band has its leader", EnemyLooks.NameOf(look, world, kinds[0]) == troops.Leader!.Name && EnemyLooks.For(look, world, kinds[0])!.HeightScale > EnemyLooks.For(look, world, kinds[1])!.HeightScale);
            await Shot($"104_{faction}");
            Send(new ClearEnemiesCommand());
            await Step(2);
        }

        // ---- Archers ----
        var man = world.Settlers.First(s => !s.IsSoldier);
        var place = SpotNear(world, house.Position, 22);
        (man.Position, man.PreviousPosition, man.Path) = (place, place, null);
        Send(new SendBandCommand("lisovyky", 3, place + new Vec2(9, 0), "bowman"));
        cam.CenterOn(Units.ToScreen(place + new Vec2(5, 0)));
        var shot = view.Arrows.Shot;
        await StepUntil(() => view.Arrows.Shot > shot, 60, 1);
        await Step(1);
        await Frames(5);
        Check("arrows fly", view.Arrows.Shot > shot && view.Arrows.Flying > 0, $"{view.Arrows.Shot - shot}, {view.Arrows.Flying} in the air");
        await Shot("104_arrows");
        Send(new ClearEnemiesCommand());

        // ---- One with a torch ----
        Send(new SetTimeOfDayCommand(DayPhase.Night));
        await Step(3);
        var near = SpotNear(world, house.Position, 9);
        foreach (var s in world.Settlers) if (s.Position.DistanceTo(near) < 20) (s.Position, s.PreviousPosition, s.Path) = (near + new Vec2(28, 0), near + new Vec2(28, 0), null);
        Send(new SendBandCommand("kaptur", 1, near, "torcher"));
        await Step(1);
        var torcher = world.Enemies.Last();
        cam.CenterOn(Units.ToScreen(near));
        await Frames(10);
        Check("he comes with a torch in his hand", view.GetEnemyView(torcher.Id) is { Torch: true });
        await Shot("104_torch");
        var burns = await StepUntil(() => world.Buildings.Any(b => world.GetState(b.Id)!.Burning) || world.GetEnemy(torcher.Id) is null, 600, 1);
        await Frames(10);
        Check("he sets a house on fire", burns && torcher.Torched && view.GetEnemyView(torcher.Id) is null or { Torch: false } && world.Buildings.Any(b => world.GetState(b.Id)!.Burning));
        await Shot("104_fire");
    }
}
