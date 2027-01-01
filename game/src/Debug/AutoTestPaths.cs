using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Simulation.Commands;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Buildings over dirt roads, the warning about a closed way out, and paths people tread (--paths: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckPaths()
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        _keepFed = false;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        _main.Menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        await ClickButton("menu:creative");
        await Frames(5);
        var world = _main.Sim.World;
        _main.Sim.Clock.Pause();
        var ticksPerDay = (int)(world.Defs.Calendar.SecondsPerDay * _main.Sim.Clock.TicksPerSecond);
        void Send(IGameCommand command) => _main.Sim.Enqueue(command);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        await Step(10);
        cam.Zoom = new Vector2(2.5f, 2.5f);

        // ---- A house over a dirt road ----
        var start = world.Map.StartPosition;
        var house = world.Defs.Building("house");
        // A free place so many metres about its middle, near the start.
        Vec2? Free(int halfX, int halfY)
        {
            for (var ring = 20.0; ring < 240; ring += 5)
            for (var k = 0; k < 24; k++)
            {
                var p = start + new Vec2(Math.Cos(k * Math.Tau / 24), Math.Sin(k * Math.Tau / 24)) * ring;
                var free = true;
                for (var y = -halfY; y <= halfY && free; y += 4)
                for (var x = -halfX; x <= halfX && free; x += 4)
                    free = world.CheckBuildingPlacement("house", p + new Vec2(x, y), 0) == PlacementError.None;
                if (free) return p;
            }
            return null;
        }
        if (Free(12, 4) is not { } site) { Fail("a free place for the road", "none"); return; }
        var (from, to) = (site + new Vec2(-12, 0), site + new Vec2(12, 0));
        cam.CenterOn(Units.ToScreen(site));
        await Frames(5);
        await ClickButton("tool:road");
        await ClickWorld(from);
        await ClickWorld(to);
        await Step(3);
        await CancelTool();
        await Frames(5);
        var roads = world.RoadCount;
        await ClickButton("cat:" + house.Category);
        await ClickButton("build:house");
        await MoveTo(site);
        await Frames(5);
        Check("a house may stand on a dirt road, and the ghost tells of it", roads > 0 && _main.Tools.GhostError == PlacementError.None && _main.Tools.GhostNote.Contains("Дорогу під будівлею"), $"{_main.Tools.GhostError} {_main.Tools.GhostNote}");
        await Shot("78_house_on_road_ghost");
        await ClickWorld(site);
        await Step(3);
        await CancelTool();
        await Frames(10);
        var b = world.Buildings.Last();
        Check("only the part under it is gone", world.RoadCount == roads + 1 && world.Roads.All(r => !r.Footprint.Intersects(b.Footprint)) && view.Roads.Shape!.Paths.Count >= 2, $"{world.RoadCount} roads, {view.Roads.Shape!.Paths.Count} drawn");
        await Shot("78_house_on_road");

        // ---- Closing the only way out of a house ----
        var (w, d) = (house.Width, house.Depth);
        if (Free((int)Math.Ceiling(1.5 * w), (int)Math.Ceiling(2.5 * d)) is not { } home) { Fail("a free place for the houses", "none"); return; }
        Send(new PlaceBuildingCommand("house", home, 0));
        foreach (var (x, y) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0) }) Send(new PlaceBuildingCommand("house", home + new Vec2(x * w, y * d), 0));
        foreach (var x in new[] { -1, 1 }) Send(new PlaceBuildingCommand("house", home + new Vec2(x * w, d), 0));
        foreach (var x in new[] { -1, 1 }) Send(new PlaceBuildingCommand("house", home + new Vec2(x * w, 2 * d), 0));
        await Step(5);
        cam.CenterOn(Units.ToScreen(home));
        await Frames(5);
        await ClickButton("build:house");
        await MoveTo(home + new Vec2(0, d + 4));
        await Frames(5);
        Check("the ghost warns that it closes the way out", _main.Tools.GhostError == PlacementError.None && _main.Tools.GhostNote.Contains("Закриє прохід"), $"{_main.Tools.GhostError} {_main.Tools.GhostNote}");
        await Shot("79_closes_the_way");
        await MoveTo(home + new Vec2(0, 2 * d + 8));
        await Frames(5);
        Check("and says nothing where it closes none", !_main.Tools.GhostNote.Contains("УВАГА"), _main.Tools.GhostNote);
        await CancelTool();

        // ---- Paths trodden by walking ----
        await PlaceNear("well", start);
        await PlaceNear("woodcutter", start);
        Send(new FinishAllConstructionCommand());
        Send(new ChangePopulationCommand(12));
        _keepFed = true;
        var trodden = await StepUntil(() => world.Trails.All.Count(t => t.Value.Stage == 2) > 15, ticksPerDay * 12, 100);
        _keepFed = false;
        Send(new SetTimeOfDayCommand(Settlement.Core.Defs.DayPhase.Day));
        await Step(5);
        var most = world.Trails.All.Where(t => t.Value.Stage > 0).Select(t => world.Map.CellCenter(t.Key % world.Map.Width, t.Key / world.Map.Width)).ToList();
        if (most.Count > 0) cam.CenterOn(Units.ToScreen(most.Aggregate((a, c) => a + c) * (1.0 / most.Count)));
        await WaitFor(() => view.Trails.Cells > 0, 6);
        await Frames(30);
        Check("people tread paths by themselves, and they are drawn", trodden && view.Trails.Cells > 15, $"{world.Trails.All.Count()} trodden cells, {most.Count} paths, {view.Trails.Cells} drawn");
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        await Frames(10);
        await Shot("80_paths");
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "winter")));
        Send(new SetSnowCommand(1));
        await Step(20);
        await Frames(40);
        await Shot("80_paths_winter");
    }
}
