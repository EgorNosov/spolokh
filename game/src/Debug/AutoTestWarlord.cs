using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Core.Defs;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The warlord (stage "New troops", Д4): the choice, their own armour, the enemy's one; the head of a troll on the barracks and a wall of shields (--warlord: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckWarlord()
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
        void Put(Settler s, Vec2 at) => (s.Position, s.PreviousPosition, s.Path) = (at, at, null);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        var start = world.Map.StartPosition;
        foreach (var id in new[] { "storehouse", "house", "house", "barracks", "barracks", "barracks" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        Send(new ChangePopulationCommand(10, "human"));
        foreach (var id in new[] { "weapons", "spears", "armor", "wood" }) Send(new AddResourceCommand(id, 20));
        await Step(3);
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:research_all");
        await Step(2);
        await ClickButton("creative");
        await PlaceNear("armorer", start);
        Send(new FinishAllConstructionCommand());
        await Step(3);

        // ---- The choice ----
        foreach (var b in world.Buildings.Where(b => b.DefId == "barracks").ToList())
            foreach (var unit in new[] { "slayer", "shieldbearer", "infantry" }) Send(new TrainSoldierCommand(b.Id, unit));
        await Step(5);
        var men = world.Settlers.Where(s => s.IsSoldier).ToList();
        if (world.Squads.Count != 3 || men.Count != 9) { Fail("three squads", $"{world.Squads.Count}, {men.Count}"); return; }
        await ClickButton("military");
        await Frames(20);
        Check("the army panel says what it takes to have a warlord", hud.MilitaryWarlord.Contains("немає з кого вибрати") && !hud.Buttons["warlord_0"].Visible, hud.MilitaryWarlord);
        foreach (var s in men.Where(s => s.Soldier!.Unit == "infantry")) s.Battles = world.Defs.Military.Warlord.Battles;
        await Step(60);
        await Frames(20);
        Check("three are put forward, each with a temper", world.WarlordBids.Count == 3 && Enumerable.Range(0, 3).All(i => hud.Buttons[$"warlord_{i}"] is { Visible: true, Disabled: false } b && b.Text.Contains("боїв 5"))
            && world.EventLog.Any(e => e.Text.Contains("Військо просить полководця")), hud.MilitaryWarlord);
        ((ScrollContainer)hud.MilitaryPanel.FindChildren("*", "ScrollContainer", true, false)[0]).EnsureControlVisible(hud.Buttons["warlord_2"]);
        await Frames(5);
        await Shot("106_choice");
        await ClickButton("warlord_1");
        await Step(5);
        await Frames(20);
        if (WarlordRules.Of(world) is not { } lord) { Fail("a warlord is chosen", hud.MilitaryWarlord); return; }
        Check("a warlord is chosen", hud.MilitaryWarlord.Contains("Полководець: ") && !hud.Buttons["warlord_0"].Visible && view.GetSettlerView(lord.Id) is { Leads: 3 }, hud.MilitaryWarlord);

        // ---- Their own armour ----
        foreach (var (res, n) in WarlordRules.Settings(world).Armour.Cost) Send(new AddResourceCommand(res, n + 2));
        await Step(3);
        await Frames(20);
        await ClickButton("warlord_armour");
        await StepUntil(() => LeaderRules.PieceOf(lord, WarlordRules.Settings(world).Armour) is not null, ticksPerDay * 3, 10);
        await Frames(20);
        Check("the armour of a warlord is made and worn", hud.MilitaryWarlord.Contains("обладунок полководця") && view.GetSettlerView(lord.Id) is { Leads: 4 }, hud.MilitaryWarlord);
        await ClickButton("military");
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(2);
        // Open ground, with no roof before the camera.
        var field = Enumerable.Range(0, 12).Select(i => SpotNear(world, start + new Vec2(System.Math.Cos(i * 0.52), System.Math.Sin(i * 0.52)) * 40, 2)).OrderByDescending(p => world.Buildings.Min(b => b.Position.DistanceTo(p)) > 14 ? -Trees(world, p) : -1000).First();
        foreach (var q in world.Squads.Values) Send(new SquadOrderCommand(q.Id, OrderKind.Hold, field));
        await StepUntil(() => men.All(s => s.Position.DistanceTo(field) < 15), 600, 5);
        var others = men.Where(s => s != lord).ToList();
        Put(lord, field);
        for (var i = 0; i < others.Count; i++) Put(others[i], field + new Vec2(-3.5 + i % 4 * 2.2, 2 + i / 4 * 2));
        await Step(1);
        cam.Zoom = new Vector2(8, 8);
        cam.CenterOn(Units.ToScreen(field));
        await Frames(90);
        await Shot("106_warlord");
        _main.Tools.ShowSettler(lord.Id);
        await Frames(20);
        Check("the card tells who that is", hud.InfoText.Contains("Полководець, ") && hud.InfoText.Contains("Обладунок полководця: захист"), hud.InfoText.ReplaceLineEndings(" / "));
        _main.Tools.ShowSettler(others[0].Id);
        await Frames(20);
        Check("those beside him know it", hud.InfoText.Contains("Полководець поруч: "), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();

        // ---- The enemy's ----
        var there = SpotNear(world, field, 45);
        Send(new SendBandCommand("chornogor", 12, there));
        await Step(1);
        var raid = world.Raids.Last();
        var chief = world.GetEnemy(raid.Members[0])!;
        cam.CenterOn(Units.ToScreen(chief.Position));
        await Frames(90);
        Check("a big army comes with its warlord", raid.Warlord is not null && EnemyLooks.NameOf(PeopleSprites.Look, world, chief) == "Воєвода" && TroopRules.Band(world, raid).Contains("веде воєвода"), TroopRules.Band(world, raid));
        await Shot("106_enemy");
        await ClickWorld(chief.Position);
        await Frames(10);
        Check("his card warns of him", hud.InfoText.Contains("Веде все військо"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();
        Send(new ClearEnemiesCommand());
        await Step(3);

        // ---- A wall of shields ----
        var shields = men.Where(s => s.Soldier!.Unit == "shieldbearer").ToList();
        for (var i = 0; i < shields.Count; i++) Put(shields[i], field + new Vec2(i * 1.4, 0));
        Send(new SendBandCommand("lisovyky", 1, field + new Vec2(14, 0), "bowman"));
        await Step(1);
        _main.Tools.ShowSettler(shields[1].Id);
        await Frames(20);
        Check("three shields make a wall under arrows", hud.InfoText.Contains("Стоїть у стіні щитів"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();
        Send(new ClearEnemiesCommand());
        await Step(3);

        // ---- The head of a troll ----
        Send(new SendBandCommand("orda", 1, field + new Vec2(4, 0), "troll"));
        await Step(1);
        foreach (var s in men) { s.Health = 1; if (s.Soldier is { } q) q.Spirit = 1; }
        var troll = world.Enemies.First(e => e.DefId == "troll");
        var hunt = world.Raids.First(r => r.Id == troll.Raid);
        foreach (var q in world.Squads.Values) Send(new SquadOrderCommand(q.Id, OrderKind.Attack, Enemy: troll.Id));
        await StepUntil(() => world.Heads.Count > 0 || world.EnemyCount == 0, 1200, 5);
        await Step(3);
        await Frames(10);
        Check("the head of a troll hangs by the barracks", world.Heads.Count == 1 && view.HeadsShown == 1, $"{world.Heads.Count} heads, {world.EnemyCount} enemies, slain {hunt.Killed}, fought {string.Join(", ", hunt.Fighters.Select(id => world.GetSettler(new SettlerId(id))?.Soldier?.Unit ?? "gone"))}, troll at {troll.Position.DistanceTo(field):0} m, {troll.Hp:0} left");
        var home = world.Buildings.First(b => b.DefId == "barracks");
        cam.Zoom = new Vector2(6, 6);
        cam.CenterOn(Units.ToScreen(home.Position));
        await Frames(60);
        await Shot("106_head");
        await ClickButton("military");
        await Frames(20);
        Check("the panel tells of it", hud.MilitaryCaptives.Contains("голова троля"), hud.MilitaryCaptives);
        await ClickButton("military");
    }
}
