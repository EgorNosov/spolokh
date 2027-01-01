using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The settlement's new fighters (stage "New troops", Д3): their buttons and hints, who is good against whom, arrows in the walls, water made ready (--fighters: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckFighters()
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
        foreach (var id in new[] { "storehouse", "house", "barracks" }) await PlaceNear(id, start);
        await PlaceNear("well", start, good: p => Trees(world, p) < 3);
        Send(new FinishAllConstructionCommand());
        foreach (var id in new[] { "weapons", "spears", "armor" }) Send(new AddResourceCommand(id, 9));
        await Step(3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        if (hud.CreativePanel.Visible) await ClickButton("creative");

        // ---- The barracks ----
        cam.Zoom = new Vector2(2, 2);
        await SelectBuilding(world, barracks);
        var slayer = hud.Buttons["train:slayer"];
        Check("a slayer waits for his technology, and his hint says what he is for", slayer is { Disabled: true } && slayer.IsVisibleInTree() && slayer.TooltipText.Contains("Потрібна технологія") && slayer.TooltipText.Contains("чудовиськ ×"), slayer.TooltipText);
        await ClickButton("creative");
        await ClickButton("cr:research_all");
        await Step(2);
        await ClickButton("creative");
        await SelectBuilding(world, barracks);
        var row = hud.Buttons["train:militia"].GetGlobalRect().Position.X;
        Check("the kinds of fighters wrap beside the messages", row > 10 + UI.Panels.FeedPanel.FeedWidth && world.Defs.Units.All(u => !hud.Buttons.TryGetValue("train:" + u.Id, out var b) || b.GetGlobalRect().End.X <= GetViewport().GetVisibleRect().Size.X), $"{row}");
        await Shot("105_barracks");
        foreach (var unit in new[] { "spearman", "shieldbearer", "slayer" })
        {
            var before = world.Settlers.Count(s => s.Soldier?.Unit == unit);
            await ClickButton("train:" + unit);
            await Step(2);
            await Frames(5);
            Check($"{unit} is trained", world.Settlers.Count(s => s.Soldier?.Unit == unit) == before + 1, hud.Buttons["train:" + unit].TooltipText);
        }
        await CancelTool();
        var soldiers = world.Settlers.Where(s => s.IsSoldier).ToList();
        var squad = world.Squads.Values.First();

        // ---- Their looks and a card ----
        var field = SpotNear(world, barracks.Position, 16);
        for (var i = 0; i < soldiers.Count; i++)
        {
            soldiers[i].Position = soldiers[i].PreviousPosition = field + new Vec2(i * 2.2 - 2.2, 0);
            soldiers[i].Path = null;
        }
        Send(new SquadOrderCommand(squad.Id, OrderKind.Hold, field));
        await Step(2);
        cam.Zoom = new Vector2(6, 6);
        cam.CenterOn(Units.ToScreen(field));
        await Frames(60);
        await Shot("105_fighters");
        await ClickWorld(soldiers[0].Position);
        await Frames(10);
        Check("a soldier's card says whom he is good against", hud.InfoText.Contains("Сильніший проти:"), hud.InfoText);
        await CancelTool();

        // ---- A troll's card ----
        Send(new SendBandCommand("orda", 1, field + new Vec2(9, 0), "troll"));
        await Step(3);
        if (world.Enemies.FirstOrDefault(e => e.DefId == "troll") is { } troll)
        {
            (troll.Position, troll.PreviousPosition, troll.Path) = (field + new Vec2(9, 0), field + new Vec2(9, 0), null);
            foreach (var s in soldiers) (s.Position, s.PreviousPosition, s.Path) = (s.Position - new Vec2(8, 0), s.Position - new Vec2(8, 0), null);
            await Frames(10);
            cam.CenterOn(Units.ToScreen(troll.Position));
            await Frames(10);
            await ClickWorld(troll.Position);
            await Frames(10);
            Check("a troll's card says who is good against it", hud.InfoText.Contains("Добрі проти: ловець чудовиськ, списник"), hud.InfoText);
            await Shot("105_troll");
            await CancelTool();
        }
        else Fail("a troll", "did not come");
        Send(new ClearEnemiesCommand());
        await Step(2);

        // ---- Arrows in the walls ----
        var house = world.Buildings.First(b => b.DefId == "house");
        var by = world.AccessPoint(house.Id)!.Value;
        for (var i = 0; i < soldiers.Count; i++) (soldiers[i].Position, soldiers[i].PreviousPosition, soldiers[i].Path) = (by, by, null);
        Send(new SquadOrderCommand(squad.Id, OrderKind.Hold, by));
        await Step(1);
        Send(new SendBandCommand("lisovyky", 6, by + new Vec2(3, 9), "bowman"));
        cam.CenterOn(Units.ToScreen(by));
        await StepUntil(() => world.GetState(house.Id)!.Arrows >= 4, 200, 2);
        Send(new ClearEnemiesCommand());
        await Step(3);
        await Frames(10);
        Check("arrows are left in the walls", world.GetState(house.Id)!.Arrows > 0 && view.GetBuildingView(house.Id) is { Strewn: { } left } && left.Arrows == world.GetState(house.Id)!.Arrows, $"{world.GetState(house.Id)!.Arrows}");
        cam.Zoom = new Vector2(5, 5);
        cam.CenterOn(Units.ToScreen(house.Position));
        await Frames(10);
        await Shot("105_arrows");
        await SelectBuilding(world, house);
        Check("the house tells of them", hud.InfoText.Contains("У стінах стирчать стріли"), hud.InfoText);
        await CancelTool();

        // ---- Water made ready ----
        var well = world.Buildings.Last(b => b.DefId == "well");
        foreach (var s in world.Settlers.Where(s => !s.IsSoldier).Take(8)) (s.Position, s.PreviousPosition, s.Path) = (SpotNear(world, well.Position, 5), SpotNear(world, well.Position, 5), null);
        var far = SpotNear(world, well.Position, 60);
        Send(new SendBandCommand("kaptur", 1, far, "torcher"));
        await Step(1);
        var ready = await StepUntil(() => world.GetState(well.Id)!.Buckets >= 3, 400, 2);
        await Frames(10);
        Check("water is made ready when a torch is seen", ready && view.GetBuildingView(well.Id) is { Strewn.Buckets: >= 3 }, $"{world.GetState(well.Id)!.Buckets}, {world.EnemyCount} enemies");
        cam.CenterOn(Units.ToScreen(well.Position));
        await Frames(10);
        await Shot("105_water");
        Send(new ClearEnemiesCommand());
        await Step(2);
    }
}
