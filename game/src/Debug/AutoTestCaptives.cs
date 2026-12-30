using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Captives (stage С7, К3): yielding, the stockade, the buttons, stolen cattle and banners taken (--captives: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckCaptives()
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        _keepFed = true;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        _main.Menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        // Always the same founders, whether alone or after other scenes: another band comes to others.
        while (_main.Menus.ChosenRace != "dwarf") await ClickButton("menu:race");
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
        foreach (var id in new[] { "storehouse", "house", "house", "barracks", "stockade" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(3, 3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        if (world.Buildings.FirstOrDefault(b => b.DefId == "stockade") is not { } prison) { Fail("a stockade", "not placed"); return; }
        Send(new AddResourceCommand("weapons", 4));
        Send(new AddResourceCommand("bread", 60));
        for (var i = 0; i < 4; i++) Send(new TrainSoldierCommand(barracks.Id, "infantry"));
        await Step(3);
        if (world.Squads.Values.FirstOrDefault() is not { Members.Count: 4 } squad) { Fail("a squad for the test of captives", $"{world.Squads.Count}"); return; }
        var soldiers = squad.Members.Select(world.GetSettler).OfType<Settler>().ToList();
        var post = SpotNear(world, barracks.Position, 20);

        // ---- Beaten warriors of a faction yield ----
        // Not everybody does: bands come until two have.
        const string foe = "chornogor";
        var led = false; // some are fetched while the last one is still running for the edge
        for (var turn = 0; turn < 8 && world.Captives.Count < 2; turn++)
        {
            world.ForcedEvents.Add("bandits");
            await StepUntil(() => world.EnemyCount > 0, ticksPerDay, 5);
            foreach (var raid in world.Raids) (raid.Faction, raid.DuelAsked, raid.InitialCount) = (foe, true, 4);
            foreach (var e in world.Enemies) (e.Position, e.PreviousPosition, e.Path) = (post + new Vec2(3, e.Id % 4), post + new Vec2(3, e.Id % 4), null);
            var i = 0;
            foreach (var s in soldiers) s.Position = s.PreviousPosition = post + new Vec2(-2, i++);
            await Frames(10);
            if (turn == 0)
            {
                cam.CenterOn(Units.ToScreen(post));
                await Step(1);
                await Frames(10);
                Check("the leader of a faction's band carries its banner", world.Enemies.Any(e => view.GetEnemyView(e.Id)?.Banner is not null), $"{world.EnemyCount}");
                await Shot("101_banner_of_foe");
            }
            foreach (var e in world.Enemies) (e.Leaving, e.Hp) = (true, e.Hp * 0.4);
            await Step(2);
            if (world.Captives.Count > 0 && turn == 0 || world.Captives.Count >= 2) { await Frames(10); await Shot("101_yielded"); }
            foreach (var e in world.Enemies) (e.Position, e.PreviousPosition) = (post + new Vec2(30, 0), post + new Vec2(30, 0));
            await StepUntil(() => { led |= world.Captives.Any(x => x.State == CaptiveState.Led); return world.EnemyCount == 0; }, ticksPerDay, 5);
        }
        await Frames(10);
        Check("beaten enemies yield and are drawn", world.Captives.Count >= 2 && world.Captives.All(x => view.CaptiveViews.ContainsKey(x.Id)), $"{world.Captives.Count}, views {view.CaptiveViews.Count}");
        if (world.Captives.Count < 2) return;

        // ---- Led to the stockade ----
        if (!hud.MilitaryPanel.Visible) await ClickButton("military");
        await Frames(20);
        Check("the army panel lists them", hud.MilitaryCaptives.Contains("Полонених:") && hud.Buttons["captive_free"].IsVisibleInTree(), hud.MilitaryCaptives);
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        led |= await StepUntil(() => world.Captives.Any(x => x.State == CaptiveState.Led) || world.Captives.All(x => x.State == CaptiveState.Held), ticksPerDay / 2, 3) && world.Captives.Any(x => x.State == CaptiveState.Led);
        if (world.Captives.Any(x => x.State == CaptiveState.Led))
        {
            await Step(25);
            cam.CenterOn(Units.ToScreen(world.Captives.First(x => x.State is CaptiveState.Led or CaptiveState.Held).Position));
            await Frames(10);
            await Shot("101_led");
        }
        var held = await StepUntil(() => world.Captives.Count(x => x.State == CaptiveState.Held) >= 2 && CaptiveRules.HasWarder(world, prison.Id), ticksPerDay, 10);
        Check("they are led to the stockade and a warder is there", led && held, $"{string.Join(" ", world.Captives.Select(x => x.State))} {CaptiveRules.HasWarder(world, prison.Id)}");
        if (!held) return;
        _main.Tools.ShowBuilding(prison.Id);
        cam.CenterOn(Units.ToScreen(prison.Position));
        await Frames(20);
        Check("the stockade tells who sits there", hud.InfoText.Contains("Полонених:") && hud.InfoText.Contains(world.Captives.First(x => x.State == CaptiveState.Held).Name) && hud.Buttons["show_captives"].IsVisibleInTree(), hud.InfoText.ReplaceLineEndings(" / "));

        Check("they lie on the bunks of the opened stockade", view.GetBuildingView(prison.Id)?.Figures.Count(p => p.Guest.Id < 0) >= 2, $"{view.GetBuildingView(prison.Id)?.Open}");
        await Shot("101_inside");
        await ClickButton("military");
        await ClickButton("show_captives");
        await Frames(20);
        Check("the stockade leads to the buttons for them", hud.MilitaryPanel.Visible && hud.Buttons["captive_free"].IsVisibleInTree() && hud.MilitaryPanel.GetGlobalRect().Encloses(hud.Buttons["captive_free"].GetGlobalRect()), $"{hud.Buttons["captive_free"].GetGlobalRect()}");

        // ---- What to do with them ----
        async Task Choose(Captive x)
        {
            for (var i = 0; i < world.Captives.Count && hud.MilitaryCaptive != x; i++) await ClickButton("captive_next");
        }
        var worker = world.Captives.First(x => x.State == CaptiveState.Held);
        await Choose(worker);
        await ClickButton("captive_labour");
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(10);
        await Frames(20);
        Check("he breaks stone in the yard", worker.Labour && view.CaptiveViews[worker.Id].Visible && hud.MilitaryCaptives.Contains("б'є камінь"), hud.MilitaryCaptives);
        await Shot("101_labour");
        var other = world.Captives.First(x => x != worker && x.State == CaptiveState.Held);
        await Choose(other);
        await ClickButton("captive_ransom");
        await Step(3);
        await Frames(20);
        Check("a messenger goes for the ransom", other.AnswerDay is not null && hud.MilitaryCaptives.Contains("відповідь про викуп") && hud.Buttons["captive_ransom"].Disabled, hud.MilitaryCaptives);
        other.Asks = true;
        await Frames(20);
        var people = world.SettlerCount;
        await ClickButton("captive_accept");
        await Step(3);
        await Frames(20);
        Check("one who asked is taken in", world.SettlerCount == people + 1 && !world.Captives.Contains(other), $"{people} -> {world.SettlerCount}");

        // ---- A banner taken ----
        world.Trophies.Clear();
        foreach (var f in new[] { foe, world.Defs.Factions.First(f => f.Id != foe && !f.Brigands).Id }) world.Trophies.Add(new Trophy(f, world.Day));
        await Frames(20);
        cam.CenterOn(Units.ToScreen(barracks.Position));
        await Frames(20);
        Check("banners taken hang at the barracks", view.TrophyViews.GetValueOrDefault(barracks.Id)?.Count == 2 && hud.MilitaryCaptives.Contains("Ворожих прапорів: 2"), hud.MilitaryCaptives);
        await Shot("101_trophies");

        // ---- Cattle back for a man ----
        var faction = world.Diplomacy.Get(foe)!;
        faction.Cattle["cow"] = 1;
        await ClickButton("diplomacy");
        await Frames(10);
        await ClickButton("dip:f:" + foe);
        await Frames(20);
        await ClickButton("dip:embassy");
        await Frames(20);
        await Shot("101_cattle");
        Check("the cattle they stole can be had for their man", hud.Buttons["dip:cattle_swap"].IsVisibleInTree() && hud.Buttons["dip:cattle_buy"].IsVisibleInTree());
        await ClickButton("dip:cattle_swap");
        await Step(3);
        Check("the cow is on its way and he goes home", faction.Cattle.Count == 0 && world.Diplomacy.CattleHome.Count == 1 && world.Captives.Any(x => x.State == CaptiveState.Leaving), $"{faction.Cattle.Count} {world.Diplomacy.CattleHome.Count} {worker.State}");
        await ClickButton("diplomacy");
    }
}
