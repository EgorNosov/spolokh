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

/// <summary>Weapons and armour (stage С7, К2): wear in the panels, mending, things on the field, the banner and the duel (--gear: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckGear()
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
        foreach (var id in new[] { "storehouse", "house", "house", "barracks", "weaponsmith" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(3, 3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        var smithy = world.Buildings.First(b => b.DefId == "weaponsmith");
        Send(new AddResourceCommand("weapons", 4));
        Send(new AddResourceCommand("clothes", 2));
        for (var i = 0; i < 4; i++) Send(new TrainSoldierCommand(barracks.Id, "infantry"));
        await Step(3);
        if (world.Squads.Values.FirstOrDefault() is not { Members.Count: 4 } squad) { Fail("a squad for the test of gear", $"{world.Squads.Count}"); return; }
        var soldiers = squad.Members.Select(world.GetSettler).OfType<Settler>().ToList();

        // ---- Worn: the panels tell, the smith mends ----
        foreach (var s in soldiers) s.Soldier!.Gear[0].Condition = 0.3;
        if (!hud.MilitaryPanel.Visible) await ClickButton("military");
        _main.Tools.SelectSettler(soldiers[1].Id);
        await Frames(20);
        Check("the panels tell of worn weapons", hud.MilitaryBody.Text.Contains("спорядження зношене у 4") && hud.InfoText.Contains("(зношено)") && hud.InfoText.Contains("Через знос"), $"{hud.MilitaryBody.Text} | {hud.InfoText.ReplaceLineEndings(" / ")}");
        await Shot("100_worn");
        _main.Tools.ShowBuilding(smithy.Id);
        await Frames(20);
        Check("the smithy tells what waits to be mended", hud.InfoText.Contains("Чекає ремонту: 4"), hud.InfoText.ReplaceLineEndings(" / "));
        Send(new AddResourceCommand("iron", 6));
        var smith = false;
        await StepUntil(() => { smith |= world.Settlers.Any(s => s.Activity == SettlerActivity.Mending); return soldiers.All(s => s.Soldier!.Gear[0].Condition > 0.9); }, ticksPerDay * 3, 10);
        await Frames(20);
        Check("the smith mends the weapons of the squad", smith && soldiers.All(s => s.Soldier!.Gear[0].Condition > 0.9) && !hud.MilitaryBody.Text.Contains("зношене у"), $"{smith} {string.Join(" ", soldiers.Select(s => $"{s.Soldier!.Gear[0].Condition:0.00}"))} | {hud.MilitaryBody.Text}");

        // ---- The banner ----
        await ClickButton("banner");
        await Step(8);
        await Frames(20);
        var post = SpotNear(world, barracks.Position, 22);
        foreach (var s in soldiers) s.Position = s.PreviousPosition = post;
        Send(new SquadOrderCommand(squad.Id, OrderKind.Guard, post));
        await Step(30);
        cam.CenterOn(Units.ToScreen(post));
        await Frames(20);
        Check("the squad has a banner and somebody carries it", squad.Banner && hud.MilitaryBody.Text.Contains("з прапором") && !hud.Buttons["banner"].Visible
            && squad.Bearer is { } bearer && view.GetSettlerView(new SettlerId(bearer))?.Banner is not null, $"{squad.Banner} {squad.Bearer} | {hud.MilitaryBody.Text}");
        await Shot("100_banner");

        // ---- Things on the field ----
        foreach (var (item, at) in new[] { ("weapons", 3.0), ("spears", 5.0), ("bows", 7.0), ("armor", 9.0) }) world.FieldGear.Add(new FieldGear { Id = 900 + (int)at, Piece = new GearPiece { Item = item, Condition = 0.5 }, Position = post + new Vec2(at, -at / 2), Since = _main.Sim.GameSeconds / world.Defs.Calendar.SecondsPerDay });
        await Step(1);
        await Frames(10);
        Check("what the fallen left lies on the field", view.Dropped.Count == 4 && view.Dropped.Values.All(v => v.Visible), $"{view.Dropped.Count}");
        await Shot("100_field");
        var fetched = await StepUntil(() => world.FieldGear.Count == 0, ticksPerDay * 2, 10);
        await Frames(20);
        Check("people bring it home", fetched && world.WornGear.Count > 0 && view.Dropped.Count == 0 && hud.MilitaryBody.Text.Contains("Зношене чекає на майстра"), $"left {world.FieldGear.Count}, chest {world.WornGear.Count}, {hud.MilitaryBody.Text}");

        // ---- The duel ----
        for (var turn = 0; turn < 8 && DuelRules.Now(world) is null; turn++)
        {
            world.ForcedEvents.Add("bandits");
            await StepUntil(() => world.EnemyCount > 0, ticksPerDay, 5);
            foreach (var e in world.Enemies) e.Position = e.PreviousPosition = post + new Vec2(14, e.Id % 5);
            foreach (var s in soldiers) s.Position = s.PreviousPosition = post;
            await Step(3);
            if (DuelRules.Now(world) is not null) break;
            foreach (var e in world.Enemies) e.Leaving = true;
            await StepUntil(() => world.EnemyCount == 0, ticksPerDay, 10);
        }
        if (DuelRules.Now(world) is not { } call) { Fail("somebody calls the commander out", $"{world.EnemyCount}"); return; }
        await Frames(20);
        Check("the player is asked about the duel", hud.DuelPanel.Visible && hud.DuelPanel.Said.Contains("кличе на поєдинок"), hud.DuelPanel.Said);
        cam.CenterOn(Units.ToScreen(post + new Vec2(7, 0)));
        await Frames(5);
        await Shot("100_duel_call");
        await ClickButton("duel:yes");
        await StepUntil(() => call.Duel.Phase != DuelPhase.Offered, 50, 1);
        await Step(40);
        await Frames(10);
        Check("the two fight in a ring and the others stand", call.Duel.Phase == DuelPhase.Fighting && view.Duel is not null && !hud.DuelPanel.Visible
            && world.Enemies.Where(e => e.Id != call.Duel.Chief).All(e => e.TargetSettler is null && e.Hp >= world.EnemyMaxHp(e)), $"{call.Duel.Phase} ring {view.Duel is not null}");
        await Shot("100_duel");
        await StepUntil(() => !call.Duel.Going, ticksPerDay, 5);
        await Frames(20);
        Check("the duel ends and the chronicle tells of it", !call.Duel.Going && view.Duel is null && world.EventLog.Any(l => l.Text.Contains("Поєдинок")), $"{call.Duel.Phase}");
        foreach (var e in world.Enemies) e.Leaving = true;
        await StepUntil(() => world.EnemyCount == 0, ticksPerDay, 10);
        Send(new SetTimeOfDayCommand(null));
        Send(new SetWeatherCommand(null));
        Send(new SetSeasonCommand(null));
        await Step(3);
    }
}
