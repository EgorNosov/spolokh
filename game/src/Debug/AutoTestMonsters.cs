using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Presentation.Interface;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Monsters (stage "New troops", Д5): trophies made into things, the lurker of the marsh, the unburied who rises, the grave of a warlord (--monsters: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckMonsters()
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
        void Stay(Settler s, Vec2 at)
        {
            Put(s, at);
            s.Plan.Clear();
            s.Plan.Add(new TaskStep(StepKind.Wait) { Duration = 5, Activity = SettlerActivity.Idle });
            (s.StepIndex, s.StepStarted, s.Activity) = (0, false, SettlerActivity.Idle);
        }
        void Put(Settler s, Vec2 at) => (s.Position, s.PreviousPosition, s.Path) = (at, at, null);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        var start = world.Map.StartPosition;
        foreach (var id in new[] { "storehouse", "house", "house", "barracks" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        Send(new ChangePopulationCommand(10, "human"));
        foreach (var id in new[] { "weapons", "spears", "armor", "wood", "iron", "clothes" }) Send(new AddResourceCommand(id, 20));
        await Step(3);
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:research_all");
        await Step(2);
        await ClickButton("creative");
        await PlaceNear("weaponsmith", start);
        Send(new FinishAllConstructionCommand());
        await Step(3);

        // ---- Trophies: on the wall or to the smith ----
        foreach (var kind in new[] { "troll", "upyr", "bog" }) world.Heads.Add(new MonsterHead(kind, "Хтось", world.Day));
        await Step(2);
        await Frames(10);
        Check("three trophies hang by the barracks", view.HeadsShown == System.Math.Min(3, world.Defs.Military.Trophies.HeadsMost), $"{view.HeadsShown}");
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        cam.Zoom = new Vector2(6, 6);
        cam.CenterOn(Units.ToScreen(barracks.Position));
        await Frames(60);
        await Shot("107_trophies");
        await ClickButton("military");
        await Frames(20);
        var cup = CraftRules.Offers(world).ToList().FindIndex(x => x.Id == "troll_cup");
        var key = $"craft_{cup}";
        Check("the panel offers what can be made of them", hud.Buttons[key] is { Visible: true, Disabled: false } b0 && b0.Text.Contains("кубок із троля"), hud.Buttons[key].Text);
        ((ScrollContainer)hud.MilitaryPanel.FindChildren("*", "ScrollContainer", true, false)[0]).EnsureControlVisible(hud.Buttons[key]);
        await Frames(5);
        await Shot("107_crafts");
        await ClickButton(key);
        await Step(2);
        await Frames(20);
        Check("the head of a troll leaves the wall for the smith", world.Heads.All(h => h.Kind != "troll") && world.CraftOrders.Count == 1 && hud.Buttons[$"craft_{CraftRules.Offers(world).ToList().FindIndex(x => x.Id == "troll_cup")}"].Text.StartsWith("Не робити"), $"{world.Heads.Count} heads, {world.CraftOrders.Count} orders");
        await ClickButton("military");
        var had = world.StockTotal("curio");
        await StepUntil(() => world.StockTotal("curio") > had, ticksPerDay * 3, 10);
        Check("a rare thing is made of it", world.StockTotal("curio") == had + 2 && world.EventLog.Any(e => e.Text.Contains("Майстер зробив із трофея")), $"{had} -> {world.StockTotal("curio")}, orders {world.CraftOrders.Count}");

        // ---- The marsh ----
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(2);
        // This map has no marsh near by: a patch of one (the ground is drawn as it was).
        int Woods(Vec2 p) => Enumerable.Range(0, 24).Count(i => world.Map.InWorldBounds(p) && world.Defs.Terrain(world.Map.TerrainAtWorld(p + new Vec2(System.Math.Cos(i), System.Math.Sin(i)) * (i % 4 * 3))).Id != "grass");
        var wet = Enumerable.Range(0, 48).Select(i => start + new Vec2(System.Math.Cos(i * 0.393), System.Math.Sin(i * 0.393)) * (35 + i / 16 * 8))
            .OrderBy(Woods).ThenByDescending(p => world.Buildings.Min(b => b.Position.DistanceTo(p))).First(p => world.Map.InWorldBounds(p) && world.EnemyNav.IsGround(p) && world.EnemyNav.RegionOf(p) == world.EnemyNav.RegionOf(world.SettlementHeart()));
        for (var i = 0; i < 9; i++) world.Map.SetTerrain((int)(wet.X / world.Map.CellSize) + i % 3, (int)(wet.Y / world.Map.CellSize) + i / 3, world.Defs.TerrainIndexOf("marsh"));
        Send(new TriggerEventCommand("bog"));
        await Step(12);
        if (world.Raids.FirstOrDefault(r => r.Enemy == "bog") is not { } den) Fail("the lurker comes", "no marsh near the village on this map");
        else
        {
            var bog = world.GetEnemy(den.Members[0])!;
            await Frames(10);
            Check("only lights are seen over its lair", view.Signs.ContainsKey("lair" + den.Id) && view.Signs["lair" + den.Id].Kind == SignKind.Lights && den.Unseen && Advisor.All(world).Any(a => a.Id == "lurker"));
            cam.Zoom = new Vector2(8, 8);
            cam.CenterOn(Units.ToScreen(den.Exit));
            await Frames(60);
            await Shot("107_lights");
            bool Bubbles() => _main.Sound.Started.GetValueOrDefault("bubbles") > 0;
            _main.Sim.Clock.Resume(); // the world is silent while paused
            await RealTime(Bubbles, 5);
            _main.Sim.Clock.Pause();
            Check("the marsh bubbles and laughs", Bubbles());
            var free = world.Settlers.Where(s => !s.IsSoldier && !FamilyRules.IsChild(world, s) && !s.Sheltered).Take(4).ToList();
            var region = world.EnemyNav.RegionOf(den.Exit);
            var bait = Enumerable.Range(0, 24).Select(i => den.Exit + new Vec2(System.Math.Cos(i * 0.262), System.Math.Sin(i * 0.262)) * 13).OrderBy(Woods).First(p => world.Map.InWorldBounds(p) && world.EnemyNav.RegionOf(p) == region);
            await StepUntil(() => { if (bog.Holding is null) Stay(free[0], bait); return bog.Holding is not null; }, 400, 1);
            await Step(8);
            await Frames(10);
            Check("it seizes a lonely one", bog.Holding == free[0].Id && free[0].Activity == SettlerActivity.BeingDragged && world.EventLog.Any(e => e.Text.Contains("тягне в болото")), $"{bog.Position} {free[0].Activity}");
            cam.CenterOn(Units.ToScreen(bog.Position));
            await Frames(60);
            await Shot("107_seized");
            _main.Tools.ShowSettler(free[0].Id);
            await Frames(20);
            Check("the card cries for help", hud.InfoText.Contains("болотяник тягне в болото"), hud.InfoText.ReplaceLineEndings(" / "));
            await CancelTool();
            await StepUntil(() => { for (var i = 1; i < 3 && bog.Holding is not null; i++) Stay(free[i], free[0].Position + new Vec2(1.2, i - 1.5)); return bog.Holding is null; }, 100, 1);
            Check("two neighbours pull them out", free[0].Health > 0 && world.EventLog.Any(e => e.Text.Contains("вирвали з рук")));
            Send(new ClearEnemiesCommand());
            await Step(3);
        }

        // ---- The unburied ----
        Send(new SetTimeOfDayCommand(DayPhase.Dawn));
        await Step(2);
        var dead = world.Settlers.First(s => !FamilyRules.IsChild(world, s) && !s.Sheltered && s.Home is not null);
        Put(dead, wet);
        dead.Health = 0;
        Send(new SetThreatsCommand(true));
        await StepUntil(() => world.GetSettler(dead.Id) is null, 100, 1);
        await StepUntil(() => world.GetBody(dead.Id)?.Warned == true, ticksPerDay, 20);
        await Frames(10);
        Check("ravens circle over the unburied", view.Signs.TryGetValue("body" + dead.Id.Value, out var ravens) && ravens.Kind == SignKind.Ravens && Advisor.All(world).Any(a => a.Id == "restless"));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(2);
        cam.Zoom = new Vector2(8, 8);
        cam.CenterOn(Units.ToScreen(world.GetBody(dead.Id)!.Position));
        await Frames(90);
        await Shot("107_ravens");
        Send(new SetTimeOfDayCommand(DayPhase.Night));
        // When the whole village sleeps.
        await StepUntil(() => world.Settlers.All(s => s.Sheltered || WatchRules.IsOnWatch(world, s)) && world.Settlers.All(s => SleepRules.IsAsleep(s) || WatchRules.IsOnWatch(world, s)), ticksPerDay / 5, 5);
        Send(new TriggerEventCommand("upyr"));
        await StepUntil(() => RisenRules.Walking(world) is not null, 200, 2);
        if (RisenRules.Walking(world) is not { } walk) { Fail("the unburied rises", $"{world.BodyCount} bodies, night {world.Night}"); return; }
        await Step(20);
        await Frames(10);
        if (world.GetEnemy(walk.Members[0]) is not { } upyr) { Fail("the unburied walks", string.Join(" | ", world.EventLog.TakeLast(3).Select(e => e.Text))); return; }
        Check("nobody can take it for a settler: its own bent shape, eyes that shine", EnemyLooks.For(PeopleSprites.Look, world, upyr) is null && view.GetEnemyView(upyr.Id) is { Beast.Look: { Shape: Settlement.Presentation.Beasts.BeastShape.Ghoul, EyesGlow: true }, EyeGlow: > 0 } && world.GetBody(dead.Id) is null && view.Signs.Count == 0, $"{view.Signs.Count} signs");
        cam.CenterOn(Units.ToScreen(upyr.Position));
        await Frames(60);
        await Shot("107_upyr");
        bool Knocked() => _main.Sound.Started.GetValueOrDefault("knock") > 0;
        await StepUntil(() => world.EnemyCount == 0 || upyr.Leaving || upyr.Stealing > 0 || !EnemyLooks.IsMoving(upyr), ticksPerDay / 4, 2);
        var stood = !EnemyLooks.IsMoving(upyr) && !upyr.Leaving;
        cam.CenterOn(Units.ToScreen(upyr.Position));
        await Frames(5);
        await Shot("107_door");
        _main.Sim.Clock.Resume(); // the world is silent while paused
        await RealTime(Knocked, 5);
        _main.Sim.Clock.Pause();
        if (!stood) GD.Print("  (the village was awake: it did not stand at a door, so its knocking is not checked)");
        else Check("it is heard at the door", Knocked(), $" leaving {upyr.Leaving}, {upyr.Stealing:0.0} s, {string.Join(" | ", world.EventLog.TakeLast(3).Select(e => e.Text))}");
        await StepUntil(() => world.EventLog.Any(e => e.EventId == "drunk") || world.EnemyCount == 0 || upyr.Leaving, ticksPerDay / 3, 5);
        Check("it drank somebody's strength, or the village was awake", world.EventLog.Any(e => e.EventId == "drunk" || e.Text.Contains("Село не спить") || e.Text.Contains("злякався смолоскипа")));
        await StepUntil(() => world.EnemyCount == 0, ticksPerDay, 10);
        await Step(3);
        await Frames(10);
        Check("at dawn it lies dead again", world.GetBody(dead.Id) is not null && view.Bodies.ContainsKey(dead.Id));

        // ---- The grave of a warlord, and the word they gave before ----
        for (var i = 0; i < 2; i++) Send(new TrainSoldierCommand(barracks.Id, "infantry"));
        await Step(3);
        if (world.Settlers.FirstOrDefault(s => s.IsSoldier) is not { } lord) { Fail("a soldier to lead", ""); return; }
        lord.Battles = world.Defs.Military.Warlord.Battles;
        world.WarlordBids.Add(new WarlordBid(lord.Id.Value, "careful"));
        Send(new ChooseWarlordCommand(lord.Id.Value));
        await Step(2);
        Check("a careful warlord does not like the odds", WarlordText.Counsel(world, 100, 100) is { } word && word.Contains(world.Warlord!.Name) && word.Contains("Ризик завеликий"));
        const string foe = "chornogor";
        Send(new DeclareWarCommand(foe));
        await Step(2);
        await ClickButton("diplomacy");
        await Frames(10);
        await ClickButton("dip:f:" + foe);
        await Frames(20);
        await ClickButton("dip:campaign");
        await Frames(20);
        Check("the campaign window gives the warlord's word", hud.Diplomacy.CampaignText.Contains($"{world.Warlord?.Name} каже: «"), hud.Diplomacy.CampaignText.ReplaceLineEndings(" / "));
        await Shot("107_counsel");
        await ClickButton("diplomacy");
        await PlaceNear("cemetery", start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        lord.Health = 0;
        var yard = world.Buildings.First(b => b.DefId == "cemetery");
        await StepUntil(() => world.GetState(yard.Id)!.Graves.Any(g => g.Warlord), ticksPerDay * 2, 10);
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(3);
        await Frames(20);
        Check("the warlord has a grave of their own", BurialRules.WarlordsGrave(world, yard) is not null, $"{world.GetState(yard.Id)!.Graves.Count} graves");
        cam.Zoom = new Vector2(7, 7);
        cam.CenterOn(Units.ToScreen(BurialRules.WarlordsGrave(world, yard) ?? yard.Position));
        await Frames(90);
        await Shot("107_grave");
        _main.Tools.ShowBuilding(yard.Id);
        await Frames(20);
        Check("the cemetery names the warlord", hud.InfoText.Contains("Полководець " + world.GetState(yard.Id)!.Graves.Last(g => g.Warlord).Name), hud.InfoText.ReplaceLineEndings(" / "));

        // ---- One who did not come home: a grave without a body ----
        world.Unreturned.Add(new Lost { Id = new SettlerId(990_001), Name = "Далекий Воїн", Age = 33, Cause = "food" });
        await StepUntil(() => world.Unreturned.Count == 0, ticksPerDay * 2, 10);
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(3);
        await Frames(90);
        Check("one who did not come home has a grave without a body", world.GetState(yard.Id)!.Graves.Any(g => g.Empty) && hud.InfoText.Contains("тіла тут немає"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("107_empty_grave");
        await CancelTool();
    }
}
