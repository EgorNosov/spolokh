using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The spirit of fighters (stage С7, К1): the bar of the squad, who breaks and runs, enemies that run alone (--morale: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckMorale()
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
        var ticksPerDay = (int)(world.Defs.Calendar.SecondsPerDay * _main.Sim.Clock.TicksPerSecond);
        void Send(IGameCommand command) => _main.Sim.Enqueue(command);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        var start = world.Map.StartPosition;
        foreach (var id in new[] { "storehouse", "house", "house", "barracks" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(3, 3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        for (var i = 0; i < 4; i++) Send(new TrainSoldierCommand(barracks.Id, "militia"));
        await Step(3);
        if (world.Squads.Values.FirstOrDefault() is not { Members.Count: 4 } squad) { Fail("a squad for the test of spirit", $"{world.Squads.Count}"); return; }
        var soldiers = squad.Members.Select(world.GetSettler).OfType<Settler>().ToList();
        if (!hud.MilitaryPanel.Visible) await ClickButton("military");
        await Frames(20);
        Check("the army panel shows the spirit of the squad", hud.MilitaryBody.Text.Contains("дух 100%"), hud.MilitaryBody.Text);

        // ---- One loses heart: runs, and the panels say so ----
        world.ForcedEvents.Add("wolves");
        var post = SpotNear(world, barracks.Position, 20);
        Send(new SquadOrderCommand(squad.Id, OrderKind.Hold));
        foreach (var s in soldiers) s.Position = s.PreviousPosition = post;
        await Step(3);
        await StepUntil(() => world.EnemyCount > 0, ticksPerDay, 5);
        if (world.EnemyCount == 0) { Fail("enemies for the test of spirit", ""); return; }
        foreach (var e in world.Enemies) e.Position = e.PreviousPosition = post + new Vec2(12, 0);
        var coward = soldiers[1];
        coward.Soldier!.Spirit = 0.05;
        await Step(12);
        _main.Tools.SelectSettler(coward.Id);
        cam.CenterOn(Units.ToScreen(coward.Position));
        await Frames(20);
        Check("whoever loses heart runs, and the panels tell of it", coward is { Soldier.Broken: true, Activity: SettlerActivity.Fleeing } && hud.InfoText.Contains("Дух зламався") && hud.MilitaryBody.Text.Contains("втекли: 1"),
            $"{coward.Activity} {hud.InfoText.ReplaceLineEndings(" / ")} | {hud.MilitaryBody.Text}");
        await Shot("99_fled");
        foreach (var e in world.Enemies) e.Leaving = true;
        var back = await StepUntil(() => !coward.Soldier.Broken, ticksPerDay * 3, 10);
        await Frames(20);
        Check("whoever ran comes back when calm", back && !hud.MilitaryBody.Text.Contains("втекли"), $"{coward.Soldier.Spirit:0.00} {hud.MilitaryBody.Text}");
        await StepUntil(() => world.EnemyCount == 0, ticksPerDay, 10);

        // ---- An enemy runs by itself ----
        world.ForcedEvents.Add("bandits");
        await StepUntil(() => world.EnemyCount > 1, ticksPerDay, 5);
        if (world.Enemies.FirstOrDefault(e => MoraleRules.Fears(world, e)) is not { } bandit) { Fail("bandits for the test of spirit", $"{world.EnemyCount}"); return; }
        foreach (var e in world.Enemies) e.Position = e.PreviousPosition = post; // they come from the very edge
        _main.Tools.SelectEnemy(bandit.Id);
        await Frames(20);
        Check("the panel of an enemy shows its spirit", hud.InfoText.Contains("Шукає") || hud.InfoText.Contains("Ціль") || hud.InfoText.Contains("Нападає"), hud.InfoText);
        bandit.Spirit = 0.05;
        await Step(12);
        cam.CenterOn(Units.ToScreen(bandit.Position));
        await Frames(20);
        Check("an enemy that lost heart runs alone", bandit.Leaving && world.Enemies.Any(e => !e.Leaving) && hud.InfoText.Contains("Злякався"), $"{bandit.Leaving} {bandit.Spirit:0.00} of {world.EnemyCount}, {world.Enemies.Count(e => !e.Leaving)} stay | {hud.InfoText.ReplaceLineEndings(" / ")}");
        await Shot("99_enemy_fled");
        Send(new SetTimeOfDayCommand(null));
        Send(new SetWeatherCommand(null));
        Send(new SetSeasonCommand(null));
        await Step(3);
    }
}
