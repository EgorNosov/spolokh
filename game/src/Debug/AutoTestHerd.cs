using System.Collections.Generic;
using System.Linq;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The herd (stage С5): the pen, the wandering herder, buying, grazing and the night; alone with --herd.</summary>
public partial class AutoTest
{
    /// <summary>A clean well, mud in it and its clearing, and an evening in the bathhouse (С6, Б2).</summary>
    private async Task CheckBath(int ticksPerDay)
    {
        var (world, hud, view) = (_main.Sim.World, _main.Hud, _main.WorldView);
        var def = world.Defs.Building("well");
        await PlaceNear("well", world.Map.StartPosition, 0, p => WaterRules.Clashes(world, def, world.BuildingFootprint(def, p, 0)).Count == 0);
        var well = world.Buildings.Last(b => b.DefId == "well");
        await PlaceNear("bathhouse", well.Position);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "bathhouse") is not { } bath) { Fail("the bathhouse", "no place"); return; }
        if (!world.IsComplete(bath.Id)) { await ClickButton("cr:finish_all"); await Step(5); }
        _main.Sim.Enqueue(new Settlement.Simulation.Commands.AddResourceCommand("firewood", 60));

        world.GetState(well.Id)!.Silt = 0.5;
        await Step(12);
        _main.Tools.ShowBuilding(well.Id);
        await Frames(20);
        Check("a muddy well tells of the mud", hud.InfoText.Contains("Мулу"), hud.InfoText);
        Check("people talk of it", world.EventLog.Any(e => e.EventId == "water_foul"));
        var clearing = await StepUntil(() => world.Settlers.Any(s => s is { StepStarted: true, CurrentStep.Kind: StepKind.CleanWell }), ticksPerDay, 5);
        await Shot("59c_clearing");
        Check("somebody clears the well", clearing && await StepUntil(() => world.GetState(well.Id)!.Silt < 0.05, ticksPerDay, 5), $"{world.GetState(well.Id)!.Silt:0.00}");

        _main.Tools.ShowBuilding(bath.Id);
        await Frames(20);
        Check("the bathhouse tells how it does", hud.InfoText.Contains("Чистих людей"), hud.InfoText);
        var washing = await StepUntil(() => world.Settlers.Any(s => s is { StepStarted: true, CurrentStep.Kind: StepKind.Wash } && WaterRules.IsHot(world, bath.Id, _main.Sim.Clock.CurrentTick)), ticksPerDay * 2, 5);
        await Frames(20);
        Check("in the evening people wash", washing, string.Join(", ", world.Settlers.Select(s => $"{s.Name} {s.Activity} {s.CleanUntil:0.0}")));
        await Shot("59d_bath");
        _main.Sim.Clock.Resume(); // a paused village is silent
        await Frames(20);
        _main.Sim.Clock.Pause();
        Check("the hot bathhouse steams and water splashes", view.Steam.Count > 0 && (view.Sounds is null || view.Sounds.Scene.Loops.Any(l => l.Sound == "splash")),
            $"{view.Steam.Count}; {string.Join(", ", view.Sounds?.Scene.Loops.Select(l => l.Sound) ?? [])}");
        Check("they are clean for days", await StepUntil(() => world.Settlers.Count(s => s.CleanUntil > world.Day + 2) >= 2, ticksPerDay, 20));
        var clean = world.Settlers.First(s => s.CleanUntil > world.Day);
        _main.Tools.SelectSettler(clean.Id);
        await Frames(15);
        Check("the panel says so", hud.InfoText.Contains("Чистота: після лазні"), hud.InfoText);
        _main.Tools.ClearSelected();
    }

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
        // Those of the yards want a house, and there is none here yet.
        int Left() => world.Livestock.Drover!.Offers.Count(o => world.Defs.Animal(o.Animal.Kind).Yard == 0);
        for (int left = Left(), tries = 0; left > 0 && tries < 40; left = Left(), tries++)
        {
            await WaitFor(() => !hud.Buttons["drover_coins"].Disabled, 1);
            if (hud.Buttons["drover_coins"].Disabled) { await ClickButton("drover_next"); await Frames(8); continue; }
            if (left == 5) { await ClickButton("drover_next"); await ClickButton("drover_barter"); }
            else await ClickButton("drover_coins");
            await Step(2);
            await Frames(8);
        }
        var herd = world.Livestock.Animals.Values.ToList();
        Check("all his cows and sheep are bought", herd.Count == world.Defs.Livestock.Drover.Offers.Count(o => world.Defs.Animal(o.Kind).Yard == 0) && herd.All(a => a.Pen == pen.Id), $"{herd.Count}");
        for (var tries = 0; tries < 12 && !Words(hud.TradePanel).Contains("потрібна хата"); tries++) { await ClickButton("drover_next"); await Frames(8); }
        Check("a hen is not sold without a house", Words(hud.TradePanel).Contains("потрібна хата") && hud.Buttons["drover_coins"].Disabled, Words(hud.TradePanel));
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
        await ClickButton("build:well");
        await MoveTo(pen.Position + new Vec2(14, 0));
        await Frames(5);
        Check("the ghost of a well says what would spoil its water", _main.Tools.GhostNote.Contains("Воду зіпсує") && _main.Tools.GhostNote.Contains("загін"), _main.Tools.GhostNote);
        await Shot("59b_well_ghost");
        await CancelTool();
        await PlaceNear("well", pen.Position, 0, _ => true);
        if (world.Buildings.LastOrDefault(b => b.DefId == "well") is { } well)
        {
            if (!world.IsComplete(well.Id)) { await ClickButton("cr:finish_all"); await Step(5); }
            _main.Tools.ShowBuilding(well.Id);
            await Frames(20);
            var foul = WaterRules.Taints(world, well.Id).Count > 0;
            Check("a well by the pen tells of its foul water", foul && hud.InfoText.Contains("Вода: брудна") && hud.InfoText.Contains("загін"), $"{foul} {hud.InfoText}");
        }
        else Fail("a well by the pen tells of its foul water", "no place");
        await CheckBath(ticksPerDay);
        await ClickButton("cat:agricultural");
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
        await CheckHay(world, pen, ticksPerDay);
        await CheckGoods(world, pen, ticksPerDay);
        await CheckOxen(world, pen, ticksPerDay);
        cam.Zoom = Vector2.One;
    }

    /// <summary>Hay (Х2): the barn, mowing in summer, the line at the top, feeding in winter, and the roof for the herd.</summary>
    private async Task CheckHay(GameWorld world, Settlement.Simulation.Buildings.Building pen, int ticksPerDay)
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        void Turn(string season, double snow)
        {
            _main.Sim.Enqueue(new Settlement.Simulation.Commands.SetSeasonCommand(world.Defs.Seasons.Select((x, i) => (x, i)).First(x => x.x.Id == season).i));
            _main.Sim.Enqueue(new Settlement.Simulation.Commands.SetSnowCommand(snow));
        }
        var mow = world.Defs.Building("haybarn").Harvest!;
        Turn("summer", 0);
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:infinite"); // the hay must be mown
        await Step(5);
        // The two hundred horses of a creative game would eat it all.
        _main.Sim.Enqueue(new Settlement.Simulation.Commands.AddResourceCommand("horses", -world.StockTotal("horses")));
        await Step(5);
        if (!hud.Buttons["build:haybarn"].IsVisibleInTree()) await ClickButton("cat:agricultural");
        await PlaceNear("haybarn", pen.Position, 0, p => HayRules.Around(world, p, mow.Radius) > 400);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "haybarn") is not { } barn) { Fail("the hay barn", "no place"); return; }
        cam.CenterOn(Units.ToScreen(barn.Position));
        await Frames(3);
        await ClickButton("build:haybarn");
        await MoveTo(barn.Position + new Vec2(16, 0));
        await Frames(5);
        Check("the ghost of a hay barn tells of the grass around", _main.Tools.GhostNote.Contains("Трави на сіно"), _main.Tools.GhostNote);
        await CancelTool();
        world.GetState(barn.Id)!.Storage!.TakeUnreserved("hay", 1000);
        await Frames(10);
        Check("the bar at the top tells of the hay", hud.Hay.IsVisibleInTree() && hud.Hay.Text.StartsWith("Сіно: ") && hud.Hay.TooltipText.Contains("На зиму"), hud.Hay.Text);
        var mowing = await StepUntil(() => world.Settlers.Any(s => s.Activity == SettlerActivity.Mowing && s.StepStarted), ticksPerDay * 3, 5);
        await Step(2); // who has just come is still drawn walking
        Check("mowers are at work", mowing, $"{world.GetState(barn.Id)!.Status}, {Activities(world)}");
        if (world.Settlers.FirstOrDefault(s => s is { Activity: SettlerActivity.Mowing, StepStarted: true }) is { } mower)
        {
            cam.CenterOn(Units.ToScreen(mower.Position));
            cam.Zoom = new Vector2(4, 4);
            await Frames(20);
            var person = view.GetSettlerView(mower.Id);
            Check("the mower swings a scythe", person is not null && PeopleSprites.Look.AnimationNames[person.Action.Anim] == "mow");
            await Shot("62_mowing");
        }
        await StepUntil(() => world.Livestock.Cocks.Count >= 3, ticksPerDay, 10);
        await Frames(5);
        Check("cocks stand on the meadow, the green ones still wet", world.Livestock.Cocks.Count >= 3 && view.Haycocks.Count == world.Livestock.Cocks.Count, $"{world.Livestock.Cocks.Count}, drawn {view.Haycocks.Count}");
        if (world.Livestock.Cocks.Values.FirstOrDefault() is { } first)
        {
            cam.CenterOn(Units.ToScreen(first.Place));
            await Frames(20);
            await Shot("62b_haycocks");
        }
        var brought = await StepUntil(() => world.GetState(barn.Id)!.Storage!.Amount("hay") >= 20, ticksPerDay * 4, 20);
        Check("hay is brought to the barn", brought && world.Livestock.Animals.Count > 0, $"{world.StockTotal("hay")}");
        _main.Tools.ShowBuilding(barn.Id);
        await WaitFor(() => hud.InfoText.Contains("Лише: сіно"), 3);
        Check("the barn tells what it holds and how much is needed", hud.InfoText.Contains("Лише: сіно") && hud.InfoText.Contains("Косить на зиму"), hud.InfoText);
        cam.Zoom = new Vector2(3, 3);
        cam.CenterOn(Units.ToScreen(barn.Position));
        await Frames(15);
        await Shot("63_haybarn");
        await CancelTool();

        // ---- The roof ----
        _main.Tools.ShowBuilding(pen.Id);
        await Frames(10);
        Check("a pen without a barn says that the cold harms", hud.InfoText.Contains("Хліва немає"), hud.InfoText);
        await WaitFor(() => !hud.Buttons["upgrade"].Disabled, 3);
        await ClickButton("upgrade");
        await Step(5);
        if (world.GetState(pen.Id)!.Level < 2) { await ClickButton("cr:finish_all"); await Step(5); }
        Check("the pen gets its barn", world.GetState(pen.Id)!.Level == 2 && world.BarnOf(pen.Id) > 0, $"level {world.GetState(pen.Id)!.Level}");
        await CancelTool();

        // ---- Winter ----
        world.GetState(barn.Id)!.Storage!.Add("hay", 200);
        Turn("winter", 0.8);
        foreach (var a in world.Livestock.Animals.Values) a.Satiety = 0.5;
        var fed = await StepUntil(() => world.GetState(pen.Id)!.Input!.Amount("hay") > 0 && !world.Night && world.Livestock.Animals.Values.Count(a => pen.Footprint.Contains(a.Position)
            && a.Activity == AnimalActivity.Grazing && !HerdRules.IsUnderRoof(world, a)) >= 3, ticksPerDay * 2, 5);
        Check("in winter the herd eats the hay its herder brings", fed, $"{world.GetState(pen.Id)!.Status}, trough {world.GetState(pen.Id)!.Input!.Amount("hay")}, {string.Join(", ", world.Livestock.Animals.Values.Select(a => $"{a.Activity} {a.Satiety:0.0}"))}");
        cam.CenterOn(Units.ToScreen(pen.Position));
        await Frames(30);
        await Shot("64_pen_winter");
        var inside = await StepUntil(() => world.Night && world.Livestock.Animals.Values.All(a => HerdRules.IsUnderRoof(world, a)), ticksPerDay * 2, 5);
        await Frames(5);
        Check("at night the herd is in the barn and out of sight", inside && world.Livestock.Animals.Values.All(a => !view.GetAnimalView(a.Id)!.Visible));
        Turn("summer", 0);
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:infinite");
        await Step(5);
    }

    /// <summary>What the herd gives (Х3): milk, heads to keep, slaughter in autumn, fish, the haymaking day and hay on loan.</summary>
    private async Task CheckGoods(GameWorld world, Settlement.Simulation.Buildings.Building pen, int ticksPerDay)
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        void Send(Settlement.Simulation.Commands.IGameCommand command) => _main.Sim.Enqueue(command);
        void Turn(string season) => Send(new Settlement.Simulation.Commands.SetSeasonCommand(world.Defs.Seasons.Select((x, i) => (x, i)).First(x => x.x.Id == season).i));
        double Now() => _main.Sim.GameSeconds / world.Defs.Calendar.SecondsPerDay;
        void Fair() => Send(new Settlement.Simulation.Commands.SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));

        // ---- Milk ----
        Fair();
        var cows = world.Livestock.Animals.Values.Where(a => a is { Kind: "cow", Sex: Sex.Female } && HerdRules.IsAdult(world, a, Now())).ToList();
        foreach (var a in cows) a.MilkUntil = Now() + 20;
        var milking = await StepUntil(() => world.Settlers.Any(s => s is { Activity: SettlerActivity.Milking, StepStarted: true }), ticksPerDay * 3, 2);
        Check("cows are milked in the pen", milking, $"{world.GetState(pen.Id)!.Status}, {Activities(world)}");
        if (world.Settlers.FirstOrDefault(s => s.Activity == SettlerActivity.Milking) is { } maid)
        {
            cam.Zoom = new Vector2(4, 4);
            cam.CenterOn(Units.ToScreen(maid.Position));
            await Frames(20);
            await Shot("65_milking");
        }
        var milk = await StepUntil(() => world.Stats.TotalProduced("milk") > 0, ticksPerDay, 5);
        Check("there is milk", milk);

        // ---- Heads to keep ----
        _main.Tools.ShowBuilding(pen.Id);
        await WaitFor(() => hud.Buttons["keep:cow:down"].IsVisibleInTree(), 3);
        var heads = HerdRules.HerdOf(world, pen.Id).Count(a => a.Kind == "cow");
        await ClickButton("keep:cow:down");
        await Step(2);
        await Frames(10);
        Check("the player says how many cows to keep", world.GetState(pen.Id)!.Keep.GetValueOrDefault("cow", -1) == heads - 1 && hud.InfoText.Contains("Зайвих голів: 1") && hud.InfoText.Contains("Дійних корів"), hud.InfoText);
        await Shot("66_keep");
        await ClickButton("keep:cow:up");
        await Step(2);
        Check("and may change their mind", world.GetState(pen.Id)!.Keep["cow"] == heads);
        await ClickButton("keep:cow:down");
        await CancelTool();
        Turn("autumn");
        var fewer = await StepUntil(() => HerdRules.HerdOf(world, pen.Id).Count(a => a.Kind == "cow") < heads, ticksPerDay * 3, 10);
        await Frames(10);
        Check("in autumn the cow that is over is slaughtered", fewer && world.EventLog.Any(e => e.Text.StartsWith("Зарізано")) && world.Stats.TotalProduced("hides") > 0);
        world.GetState(pen.Id)!.Keep.Clear();

        // ---- Fish ----
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:infinite"); // with stores that never empty nobody has to work
        await Step(5);
        foreach (var (what, left) in new[] { ("fish", 0), ("meat", 0), ("smoked", 0), ("cheese", 0), ("milk", 20), ("salt", 20) })
            Send(new Settlement.Simulation.Commands.AddResourceCommand(what, left - world.StockTotal(what)));
        Send(new Settlement.Simulation.Commands.AddResourceCommand("horses", -world.StockTotal("horses")));
        Turn("summer");
        Fair();
        await Step(5);
        if (!hud.Buttons["build:fisher"].IsVisibleInTree()) await ClickButton("cat:agricultural");
        var line = world.Defs.Building("fisher").Harvest!.Radius;
        await PlaceNear("fisher", world.Map.StartPosition, 0, p => FishRules.Banks(world, p, line * 0.6).Count() > 6);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "fisher") is { } hut)
        {
            cam.CenterOn(Units.ToScreen(hut.Position));
            await ClickButton("build:fisher");
            await MoveTo(hut.Position + new Vec2(9, 9));
            await Frames(5);
            Check("the ghost of a fisher's hut tells of the fish", _main.Tools.GhostNote.Contains("Риби довкола"), _main.Tools.GhostNote);
            await CancelTool();
            var fishing = await StepUntil(() => world.Settlers.Any(s => s is { Activity: SettlerActivity.Fishing, StepStarted: true }), ticksPerDay * 3, 5);
            Check("fishers fish", fishing, $"{world.GetState(hut.Id)!.Status}, {Activities(world)}");
            // Who has just come is still drawn walking.
            bool Fishes(Settler s) => s is { Activity: SettlerActivity.Fishing, StepStarted: true } && s.Position == s.PreviousPosition;
            await StepUntil(() => world.Settlers.Any(Fishes), 600, 1);
            if (world.Settlers.FirstOrDefault(Fishes) is { } fisher)
            {
                cam.CenterOn(Units.ToScreen(fisher.Position));
                await Frames(20);
                var person = view.GetSettlerView(fisher.Id);
                Check("the fisher holds a rod", person is not null && PeopleSprites.Look.AnimationNames[person.Action.Anim] == "fish", person is null ? "no view" : PeopleSprites.Look.AnimationNames[person.Action.Anim]);
                await Shot("67_fishing");
            }
        }
        await PlaceNear("smokehouse", pen.Position);
        await PlaceNear("dairy", pen.Position);
        var made = await StepUntil(() => world.Stats.TotalProduced("smoked") > 0 && world.Stats.TotalProduced("cheese") > 0, ticksPerDay * 4, 20);
        Check("fish or meat is smoked and cheese is made", made, $"{world.Stats.TotalProduced("smoked")}, {world.Stats.TotalProduced("cheese")}, salt {world.StockTotal("salt")}, milk {world.StockTotal("milk")}");
        if (world.Buildings.FirstOrDefault(b => b.DefId == "dairy") is { } dairy)
        {
            cam.Zoom = new Vector2(3, 3);
            cam.CenterOn(Units.ToScreen(dairy.Position));
            await Frames(20);
            await Shot("68_dairy");
        }
        if (world.Buildings.FirstOrDefault(b => b.DefId == "smokehouse") is { } smoke)
        {
            cam.CenterOn(Units.ToScreen(smoke.Position));
            await Frames(20);
            await Shot("69_smokehouse");
        }

        // ---- The haymaking day ----
        Send(new Settlement.Simulation.Commands.ChangePopulationCommand(6));
        await Step(5);
        var barn = world.Buildings.First(b => b.DefId == "haybarn");
        world.GetState(barn.Id)!.Storage!.TakeUnreserved("hay", 1000);
        world.Livestock.Cocks.Clear();
        world.Livestock.TolokaDay = -1;
        Turn("summer");
        // The calendar must be past the third day of a season, and the grass high.
        for (var i = 0; i < world.Livestock.Grass.Length; i++) world.Livestock.Grass[i] = world.Livestock.Room[i];
        var called = false;
        for (var day = 0; day < 5 && !called; day++)
        {
            Fair();
            called = await StepUntil(() => TolokaRules.IsToday(world), ticksPerDay, 10);
        }
        Check("the whole village is called to make hay", called && world.EventLog.Any(e => e.Text.StartsWith("Толока")), $"missing {HayRules.Of(world).Missing}, wet {world.Climate.Wet:0.00}, {world.SettlerCount} people, day {world.Day}");
        if (!called) return;
        int Haymakers() => world.Settlers.Count(s => s.Plan.Any(p => p.Kind is StepKind.Mow or StepKind.GatherHay));
        var many = await StepUntil(() => Haymakers() >= 5, ticksPerDay / 2, 10);
        Check("many mow at once", many, $"{Haymakers()}: {Activities(world)}");
        await StepUntil(() => world.Settlers.Count(s => s is { Activity: SettlerActivity.Mowing, StepStarted: true }) >= 3, ticksPerDay / 4, 3);
        if (world.Settlers.FirstOrDefault(s => s is { Activity: SettlerActivity.Mowing, StepStarted: true }) is { } one)
        {
            cam.Zoom = new Vector2(2, 2);
            cam.CenterOn(Units.ToScreen(one.Position));
            await Frames(20);
            await Shot("70_toloka");
        }
        Fair();
        int Sitting() => world.Settlers.Count(s => s is { Activity: SettlerActivity.ByTheFire, StepStarted: true });
        // Whoever mourns or is ill stays at home; how many do after so many days of tests is chance, not what is tested.
        var stay = world.Settlers.Count(s => !EveningRules.GoesOut(s));
        // What the evening was like: a day later there is nothing left to see.
        var (most, fires, wet) = (0, 0, 0);
        var sit = await StepUntil(() =>
        {
            foreach (var s in world.Settlers) (s.Grief, s.Disease, s.Wound) = (0, null, null);
            most = Math.Max(most, Sitting());
            if (world.EveningFire is { Lit: true }) fires++;
            if (world.DayPosition(_main.Sim.GameSeconds) > 0.6 && EveningRules.KeepsIndoors(world)) wet++;
            return Sitting() >= 4 && world.EveningFire is { Lit: true }; // the first may sit down before the wood is there
        }, ticksPerDay, 10);
        Check("in the evening they sit by the bonfire", sit, $"at most {most}, fire lit {fires}, too wet {wet} times; {stay} would have stayed at home: {Activities(world)}, hour {world.DayPosition(_main.Sim.GameSeconds):0.00}, {world.Weather.Id}, may burn {EveningRules.MayBurn(world)} at {EveningRules.FirePlace(world)}, toloka {TolokaRules.IsToday(world)}, famine {world.Famine}, enemies {world.EnemyCount}, held {world.Creative.TimeOfDay}");
        if (world.EveningFire is { } fire)
        {
            cam.Zoom = new Vector2(3, 3);
            cam.CenterOn(Units.ToScreen(fire.Place));
            _main.Sim.Clock.Resume(); // a paused village is silent
            await Frames(20);
            _main.Sim.Clock.Pause();
            Check("and sing", _main.WorldView.Sounds is null || _main.WorldView.Sounds.Scene.Loops.Any(l => l.Sound == "song"));
            await Shot("71_toloka_fire");
        }

        // ---- Hay on loan ----
        Turn("winter");
        world.GetState(barn.Id)!.Storage!.TakeUnreserved("hay", 1000);
        world.Livestock.Cocks.Clear();
        var friend = world.Diplomacy.Factions.First(f => DiplomacyRules.Def(world, f).Trades);
        friend.Attitude = 60;
        var lends = await StepUntil(() => HayLoanRules.Offer(world, friend) > 0, ticksPerDay * 40, 200);
        Check("a friend would lend hay when the winter is near", lends, $"day {world.Day}, missing {HayRules.Of(world).Missing}, in {HayRules.Of(world).DaysToWinter} days, {friend.Attitude:0}");
        if (!lends) return;
        if (!hud.Diplomacy.IsVisibleInTree()) await ClickButton("diplomacy");
        await Frames(5);
        await ClickButton($"dip:f:{friend.Id}");
        await ClickButton("dip:about");
        await WaitFor(() => hud.Buttons["dip:hay"].IsVisibleInTree(), 3);
        await ClickButton("dip:hay");
        await Step(3);
        await Frames(18);
        Check("hay is lent by a button", friend.Hay is not null && !hud.Buttons["dip:hay"].IsVisibleInTree() && hud.Diplomacy.Text.Contains("Везе вам сіно"), hud.Diplomacy.Text);
        var came = await StepUntil(() => friend.Hay is { Arrived: true }, ticksPerDay * 6, 50);
        await Frames(18);
        Check("it comes and the debt is shown", came && hud.Diplomacy.Text.Contains("Ви винні сіна") && hud.Buttons["dip:hay_back"].IsVisibleInTree(), hud.Diplomacy.Text);
        await Shot("72_hay_loan");
        world.GetState(barn.Id)!.Storage!.Add("hay", friend.Hay?.Owed ?? 0);
        await WaitFor(() => !hud.Buttons["dip:hay_back"].Disabled, 3);
        await ClickButton("dip:hay_back");
        await Step(3);
        Check("and is given back", friend.Hay is null);
        await ClickButton("diplomacy");
        Turn("summer");
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:infinite");
        await Step(5);
    }

    /// <summary>Oxen, the plough, the cart, dung and cobbles (Х4).</summary>
    private async Task CheckOxen(GameWorld world, Settlement.Simulation.Buildings.Building pen, int ticksPerDay)
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        void Send(Settlement.Simulation.Commands.IGameCommand command) => _main.Sim.Enqueue(command);
        void Turn(string season) => Send(new Settlement.Simulation.Commands.SetSeasonCommand(world.Defs.Seasons.Select((x, i) => (x, i)).First(x => x.x.Id == season).i));
        void Sky(string weather) => Send(new Settlement.Simulation.Commands.SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == weather)));
        double Now() => _main.Sim.GameSeconds / world.Defs.Calendar.SecondsPerDay;
        var l = world.Livestock;

        foreach (var a in l.Animals.Values.Where(a => a.Ox).ToList()) l.Animals.Remove(a.Id); // those bought from the herder

        // ---- Two bulls are broken to the yoke ----
        Turn("summer");
        Sky("clear");
        var next = 90_000; // far from the numbers of the game itself
        foreach (var name in new[] { "Гнідко", "Сірко", "Рудий" })
            l.Animals[next] = new Animal(next, "cow", Sex.Male, Now() - 80, pen.Position + new Vec2(next++ % 3, 1)) { Pen = pen.Id, Name = name };
        _main.Tools.ShowBuilding(pen.Id);
        await WaitFor(() => hud.Buttons["train_ox"].IsVisibleInTree(), 3);
        foreach (var _ in new[] { 1, 2 })
        {
            await ClickButton("train_ox");
            await Step(3);
            await Frames(10);
        }
        var oxen = l.Animals.Values.Where(a => a is { Ox: true, Trained: 0 }).ToList();
        Check("two bulls are taken for oxen by a button", oxen.Count == 2 && hud.InfoText.Contains("Волів: 2") && hud.InfoText.Contains("привчаються: 2") && hud.InfoText.Contains("Гній:"), hud.InfoText);
        await Shot("73_pen_oxen");
        await CancelTool();
        // By now the meadows around are eaten bare: a starved herd and weary herders would be away from dawn to dusk
        // (lessons are given at home, before the herd leaves or after it is back).
        foreach (var beast in l.Animals.Values) beast.Satiety = 1;
        foreach (var id in world.GetState(pen.Id)!.Workers) world.GetSettler(id)!.Rest = 1;
        var lesson = await StepUntil(() => world.Settlers.Any(s => s is { Activity: SettlerActivity.TrainingOx, StepStarted: true }), ticksPerDay * 5, 3);
        Check("the herder teaches them", lesson, Activities(world));
        foreach (var a in oxen) (a.Trained, a.LessonDay, a.Satiety, a.Health) = (0.95, -1, 1, 1);
        var paired = await StepUntil(() => OxRules.Pairs(world).Any(), ticksPerDay * 6, 10);
        Check("they become a pair", paired, string.Join(", ", oxen.Select(a => $"{a.Name} {a.Trained:0.00} {a.Mate}")));
        if (!paired) return;

        // ---- The plough ----
        foreach (var def in new[] { "farm", "field", "cart_shed" })
        {
            if (!hud.Buttons.TryGetValue("build:" + def, out var button) || !button.IsVisibleInTree()) await ClickButton("cat:" + world.Defs.Building(def).Category);
            await PlaceNear(def, pen.Position);
        }
        await Step(5);
        var farm = world.Buildings.Last(b => b.DefId == "farm");
        var field = world.Buildings.Last(b => b.DefId == "field");
        var shed = world.Buildings.Last(b => b.DefId == "cart_shed");
        Send(new Settlement.Simulation.Commands.SetBuildingPausedCommand(shed.Id, true));
        Send(new Settlement.Simulation.Commands.SetBuildingPriorityCommand(farm.Id, 5));
        world.GetState(farm.Id)!.AutoLimit = false;
        Send(new Settlement.Simulation.Commands.AddResourceCommand("grain", 80));
        Turn("spring");
        var ploughs = await StepUntil(() => world.Settlers.Any(s => s is { Activity: SettlerActivity.Ploughing, StepStarted: true }), ticksPerDay * 3, 3);
        await Step(15);
        Check("a field is ploughed with oxen", ploughs && view.Teams.Values.Any(t => !t.Cart), $"{world.GetState(farm.Id)!.Status}, {Activities(world)}");
        cam.Zoom = new Vector2(3.5f, 3.5f);
        if (l.Teams.Values.FirstOrDefault() is { } team) cam.CenterOn(Units.ToScreen(team.Rig));
        await Frames(20);
        await Shot("74_plough");
        await StepUntil(() => world.Settlers.All(s => s.Activity != SettlerActivity.Ploughing), ticksPerDay * 2, 10);

        // ---- The cart: hay from several cocks, then dung ----
        Turn("summer");
        Send(new Settlement.Simulation.Commands.SetBuildingPausedCommand(farm.Id, true));
        Send(new Settlement.Simulation.Commands.SetBuildingPausedCommand(shed.Id, false));
        Send(new Settlement.Simulation.Commands.SetBuildingPriorityCommand(shed.Id, 5));
        foreach (var b in world.Buildings.Where(b => b.DefId == "haybarn")) { world.GetState(b.Id)!.Storage!.TakeUnreserved("hay", 1000); Send(new Settlement.Simulation.Commands.SetBuildingPausedCommand(b.Id, true)); }
        l.Cocks.Clear();
        for (var (n, k) = (0, 0); n < 4 && k < 60; k++)
        {
            var at = shed.Position + new Vec2(Math.Cos(k * 0.7), Math.Sin(k * 0.7)) * (16 + k * 0.4);
            if (!world.Nav.IsWalkable(at) || world.FindBuildingAt(at) is not null || l.Cocks.Values.Any(c => c.Place.DistanceTo(at) < 4)) continue;
            l.Cocks[90_000 + n] = new HayCock(90_000 + n, at, 9) { Dry = 1 };
            n++;
        }
        Sky("clear");
        foreach (var a in oxen) (a.Satiety, a.Health) = (1, 1);
        var hauls = await StepUntil(() => world.Settlers.Any(s => s.CargoAmount > 20 && OxRules.TeamOf(world, s) is { Cart: true }), ticksPerDay * 3, 3);
        Check("a cart takes several cocks at once", hauls, $"{world.GetState(shed.Id)!.Status}, {Activities(world)}");
        cam.Zoom = new Vector2(3.5f, 3.5f);
        async Task Look()
        {
            await Step(15);
            if (l.Teams.Values.FirstOrDefault(t => t.Cart) is { } cart) cam.CenterOn(Units.ToScreen(cart.Rig));
            await Frames(20);
        }
        await Look();
        Check("the load is drawn on the cart", view.Teams.Values.Any(t => t is { Cart: true, Full: > 0.5f }), string.Join(", ", view.Teams.Values.Select(t => $"{t.Cart} {t.Full}")));
        await Shot("75_cart_hay");
        l.Cocks.Clear();
        world.GetState(pen.Id)!.Dung = 70;
        var land = world.GetState(field.Id)!.Field!;
        (land.Stage, land.Growing, land.Soil, land.Claimed) = (Settlement.Simulation.Farming.FieldStage.Fallow, null, 0.4, false);
        foreach (var a in oxen) a.Satiety = 1;
        var dung = await StepUntil(() => l.Teams.Values.Any(t => t.Dung > 0), ticksPerDay * 3, 3);
        Check("the cart takes dung to the fields", dung, $"{world.GetState(shed.Id)!.Status}, {Activities(world)}");
        await StepUntil(() => l.Teams.Values.Any(t => t.Dung > 0 && t.Rig.DistanceTo(field.Position) < 12), ticksPerDay, 2);
        await Look();
        await Shot("76_cart_dung");
        await StepUntil(() => land.Soil > 0.55, ticksPerDay, 5);
        Check("and the land grows stronger", land.Soil > 0.55, $"{land.Soil:0.00}");
        _main.Tools.ShowBuilding(shed.Id);
        await Frames(18);
        Check("the shed tells of its cart", hud.InfoText.Contains("Віз бере") && hud.InfoText.Contains("Пар волів"), hud.InfoText);
        await CancelTool();

        // ---- Cobbles ----
        // No command ends the creative mode of a game; only this check does.
        void Creative(bool on) => world.Creative.GetType().GetProperty(nameof(world.Creative.Enabled))!.SetValue(world.Creative, on);
        // People lay it: not in creative mode, where it lies at once.
        Send(new Settlement.Simulation.Commands.AddResourceCommand("stone", 40));
        await Step(2);
        Creative(false);
        await ClickButton("tool:road:cobbled_road");
        var (from, to) = (default(Vec2), default(Vec2));
        for (var k = 0; k < 200 && from == to; k++)
        {
            var a = world.Map.StartPosition + new Vec2(Math.Cos(k * 0.6), Math.Sin(k * 0.6)) * (8 + k * 0.3);
            var b = a + new Vec2(24, 0);
            if (_main.Tools.SnapRoadPoint(a) == a && _main.Tools.SnapRoadPoint(b) == b && world.CheckRoadPlacement("cobbled_road", a, b) == PlacementError.None) (from, to) = (a, b);
        }
        cam.Zoom = new Vector2(2.5f, 2.5f);
        cam.CenterOn(Units.ToScreen((from + to) * 0.5));
        await Frames(5);
        await ClickWorld(from);
        await ClickWorld(to);
        await Step(3);
        await CancelTool();
        Sky("rain");
        await Frames(20);
        Check("the ordered cobbles lie not at once", world.RoadWorks().Any() && view.Roads.PavedNear((from + to) * 0.5) < 0.9 && !world.RoadUnder((from + to) * 0.5)!.Paved, $"{view.Roads.PavedNear((from + to) * 0.5)}");
        foreach (var b in world.Buildings.Where(b => world.WorkersOf(b.Id) > 0)) Send(new Settlement.Simulation.Commands.SetBuildingPausedCommand(b.Id, true));
        var mason = await StepUntil(() => world.Settlers.Any(s => s.CurrentStep is { Kind: StepKind.Pave } && s.StepStarted) || !world.RoadWorks().Any(), ticksPerDay * 2, 3);
        var part = await StepUntil(() => !world.RoadWorks().Any() || world.RoadWorks().Any(x => x.Work.Laid > 0), ticksPerDay * 2, 1) && world.RoadWorks().Any();
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        await Frames(20);
        Check("people bring the stones and lay them bit by bit", mason && part, Activities(world));
        await Shot("77_paving");
        await StepUntil(() => !world.RoadWorks().Any(), ticksPerDay * 3, 10);
        Creative(true);
        await Frames(20);
        Check("a cobbled road is laid and drawn so", world.Roads.Any(r => r.DefId == "cobbled_road") && view.Roads.PavedNear((from + to) * 0.5) > 0.9, $"{view.Roads.PavedNear((from + to) * 0.5)}");
        Check("a cart does not sink on it", OxRules.Mud(world, (from + to) * 0.5) == 0);
        await Shot("77_cobbles");
        Sky("clear");
        await YardScene();
    }

    /// <summary>Hens, a pig and a dog about a house (Х5): seen by day, gone to roost by night, the panel of the house tells of them.</summary>
    private async Task YardScene()
    {
        var (world, view, hud, cam) = (_main.Sim.World, _main.WorldView, _main.Hud, _main.Camera);
        var l = world.Livestock;
        var ticksPerDay = (int)(world.Defs.Calendar.SecondsPerDay * _main.Sim.Clock.TicksPerSecond);
        if (!world.Buildings.Any(b => b.DefId == "house"))
        {
            if (!hud.Buttons.TryGetValue("build:house", out var button) || !button.IsVisibleInTree()) await ClickButton("cat:" + world.Defs.Building("house").Category);
            await PlaceNear("house", world.Map.StartPosition);
            await Step(100);
        }
        var home = world.Buildings.Where(b => b.DefId == "house" && world.IsComplete(b.Id)).OrderByDescending(b => world.GetState(b.Id)!.Residents.Count).ThenBy(b => b.Id.Value).FirstOrDefault();
        if (home is null) { Check("a house for the yard", false); return; }
        _main.Sim.Enqueue(new Settlement.Simulation.Commands.SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.35 and < 0.5, ticksPerDay, 5);
        var own = new List<Animal>();
        var next = 95_000; // far from the numbers of the game itself
        foreach (var (kind, sex, name) in new[] { ("hen", Sex.Female, null), ("hen", Sex.Female, null), ("hen", Sex.Female, null), ("hen", Sex.Male, null), ("pig", Sex.Female, null), ("pig", Sex.Male, null), ("dog", Sex.Male, "Рябко") })
        {
            var a = new Animal(next++, kind, sex, world.Day - 40, world.AccessPoint(home.Id) ?? home.Position) { Pen = home.Id, Name = name, Satiety = 0.7 };
            l.Animals[a.Id] = a;
            own.Add(a);
        }
        world.GetState(home.Id)!.Scraps = 2;
        cam.Zoom = new Vector2(5f, 5f);
        cam.CenterOn(Units.ToScreen(home.Position + new Vec2(1, 1)));
        await Step(250);
        await Frames(20);
        Check("hens, pigs and a dog are about the house", own.All(a => view.GetAnimalView(a.Id) is { Visible: true } && a.Position.DistanceTo(home.Position) < 14), string.Join(", ", own.Select(a => $"{a.Kind} {a.Activity} {a.Position.DistanceTo(home.Position):0.0}")));
        await Shot("78_yard");
        _main.Tools.ShowBuilding(home.Id);
        await Frames(18);
        Check("the house tells of its yard", hud.InfoText.Contains("Двір") && hud.InfoText.Contains("Рябко") && hud.InfoText.Contains("Решток у дворі"), hud.InfoText);
        await Shot("79_yard_panel");
        await CancelTool();
        var eggs = world.Stats.TotalProduced("eggs");
        await StepUntil(() => world.Stats.TotalProduced("eggs") > eggs, ticksPerDay * 3, 10);
        Check("hens lay eggs", world.Stats.TotalProduced("eggs") > eggs, string.Join(", ", own.Select(a => $"{a.Milk:0.00}")));
        var hens = own.Where(a => a.Kind != "dog").ToList();
        var roost = await StepUntil(() => world.Night && hens.All(a => YardRules.IsIndoors(world, a)), ticksPerDay * 2, 5);
        await Frames(20);
        Check("by night they are in and only the dog lies outside", roost && hens.All(a => !view.GetAnimalView(a.Id)!.Visible) && view.GetAnimalView(own[^1].Id)!.Visible, string.Join(", ", own.Select(a => a.Activity)));
        await Shot("80_yard_night");
        await TroubleScene(home, own[^1], ticksPerDay);
    }

    /// <summary>What befalls the animals (Х6): the fox and the dog, the murrain and its button, wolves among the herd.</summary>
    private async Task TroubleScene(Settlement.Simulation.Buildings.Building home, Animal dog, int ticksPerDay)
    {
        var (world, view, hud, cam) = (_main.Sim.World, _main.WorldView, _main.Hud, _main.Camera);
        var l = world.Livestock;
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.02 and < 0.08, ticksPerDay * 2, 5);

        // ---- The dog smells the fox; without it a hen is gone ----
        await ClickButton("cr:fox");
        await Step(5);
        await Frames(5);
        Check("a fox comes out of the dark", l.Fox is not null && view.FoxView is { Visible: true, Figure.Look.Id: "fox" });
        await StepUntil(() => l.Fox is null or { Leaving: true }, 1200, 2);
        if (l.Fox is { } runs) cam.CenterOn(Units.ToScreen(runs.Position));
        await Frames(10);
        await Shot("81_fox_flees");
        Check("the dog drives it away", l.Fox is { Leaving: true, Carries: false } && world.EventLog.Any(e => e.Text.Contains("прогнано лиса")), string.Join(" | ", world.EventLog.TakeLast(3).Select(e => e.Text)));
        await StepUntil(() => l.Fox is null, 1500, 5);
        var guards = l.Animals.Values.Where(a => a.Kind == "dog").ToList();
        foreach (var d in guards) l.Animals.Remove(d.Id);
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.01 and < 0.03, ticksPerDay * 2, 5);
        var hens = l.Animals.Values.Count(a => a.Kind == "hen");
        await ClickButton("cr:fox");
        var got = await StepUntil(() => l.Fox is { Carries: true }, 1500, 2);
        await Step(60);
        if (l.Fox is { } thief) cam.CenterOn(Units.ToScreen(thief.Position));
        await Frames(10);
        Check("without a dog the fox carries a hen away", got && view.FoxView?.Carried is not null && l.Animals.Values.Count(a => a.Kind == "hen") < hens && world.EventLog.Any(e => e.Text.Contains("Лис украв")), $"{hens} hens, fox {l.Fox is not null}");
        await Shot("82_fox_hen");
        foreach (var d in guards) l.Animals[d.Id] = d;

        // ---- The murrain ----
        if (world.Buildings.FirstOrDefault(b => b.DefId == "pen" && world.IsComplete(b.Id)) is not { } pen) { Check("a pen for the murrain", false); return; }
        var next = 97_000;
        while (HerdRules.HerdOf(world, pen.Id).Count() < 6)
        {
            var a = new Animal(next++, "sheep", Sex.Female, world.Day - 60, pen.Position) { Pen = pen.Id, Satiety = 0.8 };
            l.Animals[a.Id] = a;
        }
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.2 and < 0.3, ticksPerDay * 2, 5);
        await ClickButton("cr:murrain");
        await Step(20);
        var sick = l.Animals.Values.FirstOrDefault(MurrainRules.IsSick);
        Check("an animal falls sick", sick is not null && world.EventLog.Any(e => e.Text.Contains("мор")));
        if (sick is null) return;
        _main.Tools.ShowBuilding(sick.Pen!.Value);
        cam.CenterOn(Units.ToScreen(sick.Position));
        await Frames(18);
        Check("the pen tells of the murrain and offers to kill the sick", hud.InfoText.Contains("Мор! Хворих: 1") && hud.Buttons["cull_sick"].IsVisibleInTree(), hud.InfoText);
        await Shot("83_murrain");
        await ClickButton("cull_sick");
        await Step(3);
        await Frames(18);
        Check("the button is pressed in", world.GetState(sick.Pen!.Value)!.CullSick && hud.Buttons["cull_sick"].ButtonPressed);
        _main.Sim.Enqueue(new Settlement.Simulation.Commands.SetCullSickCommand(sick.Pen!.Value, false));
        await CancelTool();
        foreach (var a in l.Animals.Values) a.Sick = 0;

        // ---- Wolves go for the herd ----
        if (!hud.DebugPanel.Visible) await TapKey(Key.F9);
        await Frames(3);
        await ClickButton("event:wolves");
        await TapKey(Key.F9);
        await Step(5);
        var hunted = await StepUntil(() => world.Enemies.Any(e => e.TargetAnimal is { } t && l.Animals.TryGetValue(t, out var prey) && prey.Position.DistanceTo(e.Position) < 5), ticksPerDay, 2);
        if (world.Enemies.Where(e => e.TargetAnimal is not null).OrderBy(e => l.Animals.TryGetValue(e.TargetAnimal!.Value, out var x) ? x.Position.DistanceTo(e.Position) : 1000).FirstOrDefault() is { } wolf)
        {
            cam.CenterOn(Units.ToScreen(wolf.Position));
            if (hud.CreativePanel.Visible) await ClickButton("creative");
            await Frames(10);
        }
        await Shot("84_wolves_herd");
        Check("wolves go for the animals", hunted || world.EventLog.Any(e => e.Text.Contains("Вовки задерли")), $"{world.EnemyCount} wolves, {l.Animals.Count} animals, targets {string.Join(",", world.Enemies.Select(e => e.TargetAnimal))}");
        await StepUntil(() => world.EnemyCount == 0, ticksPerDay * 2, 10);
    }

    /// <summary>All the words of the labels in a panel.</summary>
    private static string Words(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
}
