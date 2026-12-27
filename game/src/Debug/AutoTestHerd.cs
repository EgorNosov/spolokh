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
        await CheckHay(world, pen, ticksPerDay);
        await CheckGoods(world, pen, ticksPerDay);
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
            if (world.Settlers.FirstOrDefault(s => s is { Activity: SettlerActivity.Fishing, StepStarted: true }) is { } fisher)
            {
                cam.CenterOn(Units.ToScreen(fisher.Position));
                await Frames(20);
                var person = view.GetSettlerView(fisher.Id);
                Check("the fisher holds a rod", person is not null && PeopleSprites.Look.AnimationNames[person.Action.Anim] == "fish");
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
        var sit = await StepUntil(() => Sitting() >= 4, ticksPerDay, 10);
        Check("in the evening they sit by the bonfire", sit, $"{Sitting()}: {Activities(world)}, hour {world.DayPosition(_main.Sim.GameSeconds):0.00}, {world.Weather.Id}, may burn {EveningRules.MayBurn(world)} at {EveningRules.FirePlace(world)}, toloka {TolokaRules.IsToday(world)}, famine {world.Famine}, enemies {world.EnemyCount}, held {world.Creative.TimeOfDay}");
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

    /// <summary>All the words of the labels in a panel.</summary>
    private static string Words(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
}
