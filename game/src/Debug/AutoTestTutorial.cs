using Settlement.Core.Geometry;
using Godot;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The first game, the advice, what a building is for and the hunter (stage «Перші кроки»); alone with --tutorial.</summary>
public sealed partial class AutoTest
{
    private async Task CheckTutorial()
    {
        var (menus, hud, cam) = (_main.Menus, _main.Hud, _main.Camera);
        _keepFed = false;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        menus.Show(GameMenus.Screen.Main);
        await Frames(3);

        // ---- Whoever is here for the first time is asked first ----
        menus.OfferTutorial = true;
        await ClickButton("menu:new");
        Check("the first new game asks about the tutorial", menus.Current == GameMenus.Screen.Welcome && menus.Buttons["welcome:tutorial"].IsVisibleInTree());
        await Shot("50_welcome");
        await ClickButton("welcome:back");
        Check("one may go back from it", menus.Current == GameMenus.Screen.Main && menus.OfferTutorial);
        await ClickButton("menu:new");
        await ClickButton("welcome:tutorial");
        await Frames(5);
        var world = _main.Sim.World;
        var steps = world.Defs.Tutorial.Steps;
        Check("the tutorial begins", !menus.IsOpen && !menus.OfferTutorial && TutorialRules.Current(world) == steps[0] && !world.ThreatsEnabled && world.Seed == world.Defs.Tutorial.Seed);
        _main.Sim.Clock.Pause();
        await WaitFor(() => hud.Guide.Words.Contains(steps[0].Title), 3);
        Check("the guide tells the first step", hud.Guide.IsVisibleInTree() && hud.Guide.Words.Contains(steps[0].Title) && !hud.Guide.Words.Contains('{'), hud.Guide.Words);
        await Shot("51_tutorial");

        // ---- Reading on, and the button that is meant ----
        await ClickButton("guide:next");
        await Step();
        await WaitFor(() => hud.Guide.Building == "house", 3);
        Check("the next step asks for houses", TutorialRules.Current(world)?.Id == "houses" && hud.Guide.Words.Contains("0/2"), hud.Guide.Words);
        await ClickButton("cat:storage");
        await Frames(2);
        Check("while another category is open its tab glows", hud.Buttons["cat:residential"].SelfModulate != Colors.White);
        await ClickButton("guide:show");
        await Frames(2);
        Check("\"show\" opens the category and the button glows", hud.Bar.OpenCategory == "residential" && hud.Buttons["build:house"].SelfModulate != Colors.White);
        Check("the hint tells what a house is for", hud.Buttons["build:house"].TooltipText.Contains(PurposeText.Wrap(world.Defs.Building("house").About, 60)), hud.Buttons["build:house"].TooltipText);
        for (var i = 0; i < 2; i++) await PlaceNear("house", world.Map.StartPosition);
        var ticksPerDay = (int)(world.Defs.Calendar.SecondsPerDay * _main.Sim.Clock.TicksPerSecond);
        var built = await StepUntil(() => TutorialRules.Current(world)?.Id == "wood", ticksPerDay * 4, 20);
        await WaitFor(() => hud.Guide.Building == "woodcutter", 3);
        Check("two houses stand and it goes on to the wood", built && hud.Guide.Building == "woodcutter", hud.Guide.Words);
        var house = world.Buildings.First(b => b.DefId == "house");
        _main.Tools.ShowBuilding(house.Id);
        await WaitFor(() => hud.InfoText.Contains(world.Defs.Building("house").About), 3);
        Check("the panel tells what the building is for", hud.InfoText.Contains(world.Defs.Building("house").About), hud.InfoText);
        await Shot("52_purpose");
        await CancelTool();

        // ---- Leaving it: the advice takes its place ----
        await ClickButton("guide:end");
        await Step();
        await WaitFor(() => hud.Guide.Building == Advisor.Of(world)?.Building && !hud.Buttons["guide:end"].Visible, 3);
        Check("leaving it brings the dangers and the advice", TutorialRules.Current(world) is null && world.ThreatsEnabled
            && Advisor.Of(world) is { } said && hud.Guide.IsVisibleInTree() && hud.Guide.Words.Contains(said.Text), hud.Guide.Words);
        await Shot("53_advice");
        await ClickButton("guide:hush");
        await Frames(20);
        Check("understood: it is silent", !hud.Guide.Visible, hud.Guide.Words);
        await PlaceNear("woodcutter", world.Map.StartPosition, 0, p => Trees(world, p) > 30);
        await Step();
        await WaitFor(() => hud.Guide.Visible, 3);
        Check("it speaks again when it has something else to say", hud.Guide.Visible && Advisor.Of(world) is { } next && hud.Guide.Words.Contains(next.Text), hud.Guide.Words);
        hud.Guide.AdviceShown = false;
        await WaitFor(() => !hud.Guide.Visible, 3);
        Check("the settings silence it for good", !hud.Guide.Visible);
        hud.Guide.AdviceShown = true;

        // ---- What a quarry would find, before it is built ----
        var quarry = world.Defs.Building("quarry").Harvest!;
        Vec2? spot = null;
        for (var r = 20.0; r < 200 && spot is null; r += 6)
        for (var k = 0; k < 24 && spot is null; k++)
        {
            var p = world.Map.StartPosition + new Vec2(Math.Cos(k * Math.Tau / 24), Math.Sin(k * Math.Tau / 24)) * r;
            if (world.CheckBuildingPlacement("quarry", p, 0) == PlacementError.None && DepositRules.Around(world, p, quarry.Radius, "stone").Amount > 400) spot = p;
        }
        if (spot is { } rocks)
        {
            cam.CenterOn(Units.ToScreen(rocks));
            await Frames(3);
            await ClickButton("cat:production");
            await ClickButton("build:quarry");
            await MoveTo(rocks);
            await Frames(5);
            var seen = _main.Tools.GhostWorld is { } g ? DepositRules.Around(world, g, quarry.Radius, "stone") : null;
            Check("the ghost of a quarry tells how much stone is in reach", seen is { Amount: > 0 } && _main.Tools.GhostNote.Contains($"Камінь поруч: {seen.Amount}"), $"{_main.Tools.GhostNote} | {seen?.Amount}");
            Check("and marks it on the ground", seen is not null && _main.Tools.ReachCells == seen.Cells.Count, $"{_main.Tools.ReachCells}");
            await Shot("53b_reach");
            await CancelTool();
            await Frames(3);
            Check("put away, the marks are gone", _main.Tools.ReachCells == 0);
        }
        else Fail("the reach of a quarry", "no place by the rocks");

        // ---- The hunter ----
        world.ThreatsEnabled = false;
        await ClickButton("cat:agricultural");
        await PlaceNear("hunter", world.Map.StartPosition, 0, p => WildlifeRules.Around(world, p, 80).Stock > 60);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "hunter") is not { } lodge) { Fail("the hunter", "no place"); return; }
        world.GetState(lodge.Id)!.Priority = BuildingState.MaxPriority;
        var hunting = await StepUntil(() => world.Settlers.Any(s => s.Activity == SettlerActivity.Hunting && s.StepStarted), ticksPerDay * 5, 5);
        if (world.Settlers.FirstOrDefault(s => s.Activity == SettlerActivity.Hunting) is { } hunter)
        {
            cam.CenterOn(Units.ToScreen(hunter.Position));
            cam.Zoom = new Vector2(3, 3);
            await Frames(15);
            await Shot("54_hunting");
            cam.Zoom = Vector2.One;
        }
        var meat = await StepUntil(() => world.StockTotal("meat") > 0, ticksPerDay, 5);
        Check("the hunter brings meat", hunting && meat, $"{world.GetState(lodge.Id)!.Status}, {Activities(world)}");
        _main.Tools.ShowBuilding(lodge.Id);
        await WaitFor(() => hud.InfoText.Contains("Дичини довкола"), 3);
        Check("the lodge tells how much game is left", hud.InfoText.Contains("Дичини довкола"), hud.InfoText);
        cam.CenterOn(Units.ToScreen(lodge.Position));
        cam.Zoom = new Vector2(2, 2);
        await Frames(10);
        await Shot("55_hunter");
        cam.Zoom = Vector2.One;
        await CancelTool();
    }

    private async Task PlaceNear(string def, Settlement.Core.Geometry.Vec2 centre, int days = 0, Func<Settlement.Core.Geometry.Vec2, bool>? good = null)
    {
        var world = _main.Sim.World;
        for (var ring = 14.0; ring < 150; ring += 4)
        for (var k = 0; k < 24; k++)
        {
            var p = centre + new Settlement.Core.Geometry.Vec2(Math.Cos(k * Math.Tau / 24), Math.Sin(k * Math.Tau / 24)) * ring;
            if (world.CheckBuildingPlacement(def, p, 0) != PlacementError.None || world.Buildings.Any(b => b.Position.DistanceTo(p) < 13) || good?.Invoke(p) == false) continue;
            _main.Camera.CenterOn(Units.ToScreen(p));
            await Frames(3);
            await ClickButton("build:" + def);
            await ClickWorld(p);
            await Step();
            await CancelTool();
            return;
        }
        Fail("a place for " + def, "none");
    }

    private static int Trees(GameWorld world, Settlement.Core.Geometry.Vec2 at)
    {
        var (cx, cy) = world.Map.CellOf(at);
        var n = 0;
        for (var y = cy - 10; y <= cy + 10; y++)
        for (var x = cx - 10; x <= cx + 10; x++)
            if (world.Map.InBounds(x, y) && WildlifeRules.IsForest(world, x, y)) n++;
        return n;
    }
}
