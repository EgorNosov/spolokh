using System.Linq;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The herd (stage С5): the pen, the wandering herder, buying, grazing and the night; alone with --herd.</summary>
public partial class AutoTest
{
    private async Task CheckHerd()
    {
        var (menus, hud, cam, view) = (_main.Menus, _main.Hud, _main.Camera, _main.WorldView);
        _keepFed = false;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        await ClickButton("menu:creative");
        await Frames(5);
        var world = _main.Sim.World;
        _main.Sim.Clock.Pause();
        var ticksPerDay = (int)(world.Defs.Calendar.SecondsPerDay * _main.Sim.Clock.TicksPerSecond);
        var herding = world.Defs.Building("pen").Herding!;
        await Step(10);

        // ---- The pen: the ghost tells how many the meadows feed ----
        await ClickButton("cat:agricultural");
        await PlaceNear("pen", world.Map.StartPosition, 0, p => HerdRules.Feeds(world, p, herding.Radius, world.Defs.Animal("cow")) >= 5);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "pen") is not { } pen) { Fail("the pen", "no place"); return; }
        cam.CenterOn(Units.ToScreen(pen.Position));
        await Frames(3);
        await ClickButton("build:pen");
        await MoveTo(pen.Position + new Vec2(20, 0));
        await Frames(5);
        Check("the ghost of a pen tells how many cows the meadows feed", _main.Tools.GhostNote.Contains("Паші довкола"), _main.Tools.GhostNote);
        await Shot("56_pen_ghost");
        await CancelTool();

        // ---- The wandering herder ----
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:drover");
        await Step(60);
        Check("the wandering herder sets out", world.Livestock.Drover is { Phase: DroverPhase.Arriving });
        await ClickButton("trade");
        await Frames(3);
        Check("the trade panel says that he is coming", !hud.Buttons["drover_coins"].IsVisibleInTree() && Words(hud.TradePanel).Contains("Мандрівний пастух жене худобу"));
        var here = await StepUntil(() => world.Livestock.Drover is { Phase: DroverPhase.Staying }, ticksPerDay * 2, 20);
        Check("he comes", here && view.DroverView is not null && view.AnimalViewCount == world.Defs.Livestock.Drover.Offers.Count, $"{view.AnimalViewCount}");
        if (!here) return;
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.35 and < 0.6, ticksPerDay, 50); // to see him by daylight
        cam.CenterOn(Units.ToScreen(world.Livestock.Drover!.Position));
        cam.Zoom = new Vector2(3, 3);
        await Frames(20);
        await Shot("57_drover");
        // One of his animals is looked at.
        var shown = world.Livestock.Drover.Offers.Select(o => o.Animal).First(a => view.AnimalAtCanvas(view.GetAnimalView(a.Id)!.Position + new Vector2(0, -6)) == a.Id);
        await ClickScreen(GetViewport().GetCanvasTransform() * (view.GetAnimalView(shown.Id)!.Position + new Vector2(0, -6)));
        await WaitFor(() => hud.InfoText.Contains("Продається"), 3);
        Check("an animal for sale tells its price", _main.Tools.SelectedAnimal == shown.Id && hud.InfoText.Contains("Продається") && hud.InfoText.Contains("Ситість"), hud.InfoText);
        await CancelTool();
        if (!hud.TradePanel.Visible) await ClickButton("trade");
        for (var left = world.Livestock.Drover.Offers.Count; left > 0; left--)
        {
            await WaitFor(() => !hud.Buttons["drover_coins"].Disabled, 3);
            if (left == 5) { await ClickButton("drover_next"); await ClickButton("drover_barter"); }
            else await ClickButton("drover_coins");
            await Step(2);
            await Frames(8);
        }
        var herd = world.Livestock.Animals.Values.ToList();
        Check("all his animals are bought", herd.Count == world.Defs.Livestock.Drover.Offers.Count && herd.All(a => a.Pen == pen.Id), $"{herd.Count}");
        await ClickButton("trade");

        // ---- Out on the grass by day ----
        foreach (var a in herd) a.Satiety = 0.4;
        bool Out() => herd.All(a => !pen.Footprint.Contains(a.Position)) && herd.Count(a => a.Activity == AnimalActivity.Grazing) >= herd.Count - 2
            && world.Settlers.Any(s => s.Activity == SettlerActivity.Herding && s.StepStarted);
        var grazing = await StepUntil(Out, ticksPerDay * 2, 5);
        Check("the herd grazes by its herder", grazing, $"{world.GetState(pen.Id)!.Status}, {string.Join(", ", herd.Select(a => a.Activity))}, {Activities(world)}");
        if (world.Settlers.FirstOrDefault(s => s.Activity == SettlerActivity.Herding) is { } herder)
        {
            cam.CenterOn(Units.ToScreen(herder.Position));
            await Frames(20);
            Check("they are drawn grazing", herd.Where(a => a.Activity == AnimalActivity.Grazing).All(a => view.GetAnimalView(a.Id)!.Action == "graze"));
            await Shot("58_herd");
        }
        _main.Tools.ShowBuilding(pen.Id);
        await WaitFor(() => hud.InfoText.Contains("Місць зайнято"), 3);
        Check("the pen names its herd", hud.InfoText.Contains("Місць зайнято") && herd.Where(a => a.Name is not null).All(a => hud.InfoText.Contains(a.Name!)) && hud.InfoText.Contains("Паші довкола"), hud.InfoText);
        cam.CenterOn(Units.ToScreen(pen.Position));
        await Frames(10);
        await Shot("59_pen");
        await CancelTool();

        // ---- Home for the night ----
        var home = await StepUntil(() => world.Night && herd.All(a => pen.Footprint.Contains(a.Position) && a.Activity == AnimalActivity.Lying), ticksPerDay, 10);
        Check("at night the herd lies in the pen", home, string.Join(", ", herd.Select(a => $"{a.Activity} {pen.Footprint.Contains(a.Position)}")));
        cam.CenterOn(Units.ToScreen(pen.Position));
        await Frames(20);
        await Shot("60_pen_night");

        // ---- A calf, and meadows grazed for days ----
        var cow = herd.First(a => a is { Kind: "cow", Sex: Sex.Female });
        cow.Due = world.Day + 1;
        var born = await StepUntil(() => world.Livestock.Animals.Count > herd.Count, ticksPerDay * 2, 20);
        Check("a calf is born", born && world.EventLog.Any(e => e.EventId == "animal_born:cow"));
        _main.Sim.Enqueue(new Settlement.Simulation.Commands.SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        await StepUntil(() => false, ticksPerDay * 5, 200);
        await StepUntil(() => world.Livestock.Animals.Values.Count(a => a.Activity == AnimalActivity.Grazing) >= 5, ticksPerDay, 10);
        cam.Zoom = new Vector2(1.5f, 1.5f);
        cam.CenterOn(Units.ToScreen(pen.Position));
        await Frames(90);
        Check("the grazed meadows are seen", view.Grazed.Squares > 0, $"{view.Grazed.Squares} squares");
        Check("the herder keeps the herd fed", world.Livestock.Animals.Values.All(a => a.Health > 0.8), string.Join(", ", world.Livestock.Animals.Values.Select(a => $"{a.Satiety:0.0}/{a.Health:0.0}")));
        await Shot("61_grazed");
        cam.Zoom = Vector2.One;
    }

    /// <summary>All the words of the labels in a panel.</summary>
    private static string Words(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
}
