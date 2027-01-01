using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Core.Defs;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>A settlement of orcs (stage "New troops", Д7): the pair of great wolves, the kennel, riders, the watch, hunger, the neighbours (--orcs: this alone).</summary>
public partial class AutoTest
{
    private async Task ChooseRace(string id)
    {
        for (var i = 0; i < _main.Defs.Races.Count && _main.Menus.ChosenRace != id; i++) await ClickButton("menu:race");
    }

    private async Task CheckOrcs()
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        _keepFed = true;
        await Frames(5);
        if (_main.HasGame) await CancelTool();
        _main.Menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        await ChooseRace("orc");
        Check("one can begin as orcs, and the menu tells of the wolves", _main.Menus.ChosenRace == "orc" && _main.Menus.RaceInfo.Text.Contains("лютововк"), _main.Menus.RaceInfo.Text);
        await Shot("109_menu");
        await ClickButton("menu:creative");
        await Frames(5);
        var world = _main.Sim.World;
        _main.Sim.Clock.Pause();
        void Send(IGameCommand command) => _main.Sim.Enqueue(command);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        var kennel = WorgRules.Kennels(world).FirstOrDefault();
        var pack = WorgRules.All(world).ToList();
        Check("the orcs come with a kennel and a pair of great wolves", kennel is not null && pack.Count == 2 && pack.All(x => view.GetWorgView(x.Id) is not null), $"{pack.Count} wolves");
        if (kennel is null || pack.Count == 0) return;
        cam.Zoom = new Vector2(7, 7);
        cam.CenterOn(Units.ToScreen(kennel.Position));
        await Frames(90);
        await Shot("109_kennel");

        // ---- The panel and the card ----
        await SelectBuilding(world, kennel);
        await Frames(5);
        Check("the kennel names its wolves and counts their meat", pack.All(x => hud.InfoText.Contains(x.Name)) && hud.InfoText.Contains("Вистачить на"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("109_panel");
        await CancelTool();
        _main.Tools.SelectWorg(pack[0].Id);
        await Frames(5);
        Check("the card of a wolf tells how it is", hud.InfoTitle.Text.Contains(pack[0].Name) && hud.InfoText.Contains("приручений"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();
        hud.Bar.ShowBuilding("kennel");
        await Frames(3);
        Check("orcs can build another kennel", hud.Buttons.ContainsKey("build:kennel"));

        // ---- Riders ----
        await PlaceNear("barracks", world.Map.StartPosition);
        Send(new FinishAllConstructionCommand());
        Send(new AddResourceCommand("weapons", 10));
        await Step(3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        cam.Zoom = new Vector2(3, 3);
        await SelectBuilding(world, barracks);
        await Frames(5);
        await ClickButton("train:worgrider");
        await Step(3);
        await ClickButton("train:worgrider");
        await Step(3);
        await Frames(3);
        var riders = world.Settlers.Where(s => s.Soldier?.Unit == "worgrider").ToList();
        Check("as many riders as there are free wolves, then no more", riders.Count == 2 && hud.Buttons["train:worgrider"].Disabled, $"{riders.Count} riders");
        await CancelTool();
        if (riders.Count == 0) return;
        foreach (var squad in world.Squads.Values.ToList()) Send(new SquadOrderCommand(squad.Id, OrderKind.Guard, SpotNear(world, world.Map.StartPosition, 42)));
        await StepUntil(() => riders.All(r => r.Soldier is { Mounted: true } && r.Position == r.PreviousPosition), 900, 5);
        await Frames(5);
        var first = riders[0];
        cam.Zoom = new Vector2(9, 9);
        cam.CenterOn(Units.ToScreen(first.Position));
        await Frames(90);
        Check("called to duty they sit on their wolves", riders.All(r => r.Soldier is { Mounted: true } && view.GetSettlerView(r.Id)?.Mount?.Look.Id == "worg"),
            string.Join(", ", riders.Select(r => $"{r.Soldier?.Mounted} {view.GetSettlerView(r.Id)?.Mount?.Look.Id}")));
        Check("a ridden wolf is not drawn twice", pack.All(x => view.GetWorgView(x.Id) is { Visible: false }));
        await Shot("109_riders");
        _main.Tools.SelectSettler(first.Id);
        await Frames(5);
        Check("the card of a rider names his wolf", hud.InfoText.Contains("Верхи"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();

        // ---- They fight ----
        var field = first.Position;
        Send(new SendBandCommand("kaptur", 2, field + new Vec2(7, 0), "bandit"));
        await Step(1);
        var foe = world.GetEnemy(world.Raids.Last().Members[0])!;
        foe.Hp = 500;
        await StepUntil(() => { foreach (var r in riders) r.Health = 1; return riders.Any(r => r.Soldier is { Target: not null, Cooldown: > 0.7 } && r.Position == r.PreviousPosition); }, 300, 1);
        await Frames(20);
        cam.CenterOn(Units.ToScreen(foe.Position));
        await Frames(60);
        await Shot("109_fight");
        Check("they fight from the saddle", riders.Any(r => view.GetSettlerView(r.Id) is { Mount: { } m } v && m.Look.Animations[v.MountPose.Anim].Name is "strike" or "run"), string.Join(", ", riders.Select(r => $"{r.Position} {r.Activity} {r.Soldier?.Mounted} {r.Soldier?.Target} {r.Soldier?.Broken} {r.Soldier?.Spirit}")) + $"; foe {foe.Position}");
        Send(new ClearEnemiesCommand());
        foreach (var squad in world.Squads.Values.ToList()) Send(new SquadOrderCommand(squad.Id, OrderKind.None));
        await StepUntil(() => riders.All(r => r.Soldier is { Mounted: false }), 300, 5);
        await Frames(5);
        Check("off duty the wolves run loose again", pack.All(x => view.GetWorgView(x.Id) is { Visible: true }) && riders.All(r => view.GetSettlerView(r.Id)?.Mount is null));

        // ---- By night a loose one goes for a stranger ----
        Send(new SetTimeOfDayCommand(DayPhase.Night));
        await Step(3);
        var guard = pack[0];
        guard.Rider = null;
        Send(new SendBandCommand("kaptur", 1, guard.Position + new Vec2(9, 3), "bandit"));
        await Step(1);
        var thief = world.GetEnemy(world.Raids.Last().Members[0])!;
        var hp = thief.Hp;
        await StepUntil(() => { foreach (var x in pack) x.Health = 1; return guard.Activity == Settlement.Simulation.Worgs.WorgActivity.Fighting && (world.GetEnemy(thief.Id) is not { } e || e.Hp < hp); }, 400, 1);
        cam.CenterOn(Units.ToScreen(guard.Position));
        await Frames(60);
        Check("a loose wolf fights whoever comes by night", world.GetEnemy(thief.Id) is not { } left || left.Hp < hp);
        await Shot("109_watch");
        Send(new ClearEnemiesCommand());
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(3);

        // ---- To the hunt, and mourning ----
        await PlaceNear("hunter", kennel.Position);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        var lodge = world.Buildings.First(b => b.DefId == "hunter");
        await SelectBuilding(world, lodge);
        await Frames(5);
        await ClickButton("wolf_hunt");
        await Step(3);
        Check("the lodge takes a wolf along", world.GetState(lodge.Id)!.WolfHunt && hud.Buttons["wolf_hunt"].TooltipText.Contains("50%"), hud.Buttons["wolf_hunt"].TooltipText);
        await CancelTool();
        Send(new SetStockLimitCommand(lodge.Id, null));
        guard.Rider = null;
        await StepUntil(() => WorgRules.All(world).Any(x => x.Hunter is { } h && world.GetSettler(new(h)) is { Activity: SettlerActivity.Hunting } g && x.Position.DistanceTo(g.Position) < 3), 1500, 5);
        var hound = WorgRules.All(world).FirstOrDefault(x => x.Hunter is not null) ?? guard;
        cam.Zoom = new Vector2(8, 8);
        cam.CenterOn(Units.ToScreen(hound.Position));
        await Frames(60);
        Check("a wolf goes with the hunter", hound.Hunter is not null, $"{string.Join(", ", WorgRules.All(world).Select(x => $"{x.Activity} {x.Rider} {WorgRules.Obeys(world, x)}"))}; {world.GetState(lodge.Id)!.Status}, {world.GetState(lodge.Id)!.Workers.Count} hunters");
        await Shot("110_hunt");
        Send(new SetWolfHuntCommand(lodge.Id, false));
        if (world.Settlers.FirstOrDefault(s => s.Soldier?.Unit == "worgrider" && WorgRules.Of(world, s) is not null) is { } fallen)
        {
            var friend = WorgRules.Of(world, fallen)!;
            friend.Bond = 20;
            (fallen.Health, fallen.HarmCause) = (0, "bandit");
            await StepUntil(() => friend.Mourned is not null && WorgRules.Resting(world, fallen.Id.Value) is { } lies && friend.Position.DistanceTo(lies) < 3, 900, 5);
            _main.Tools.SelectWorg(friend.Id);
            await Frames(5);
            Check("a wolf lies by its fallen rider", friend.Mourned == fallen.Id.Value && hud.InfoText.Contains("сумує"), hud.InfoText.ReplaceLineEndings(" / "));
            cam.CenterOn(Units.ToScreen(friend.Position));
            await Frames(60);
            await Shot("110_mourns");
            await CancelTool();
        }
        else Check("a wolf lies by its fallen rider", false, "no rider with a wolf is left");

        // ---- A cub, asleep and small ----
        Send(new AddWorgCommand());
        await Step(3);
        await Frames(5);
        var cub = WorgRules.All(world).LastOrDefault(x => !WorgRules.IsGrown(world, x));
        Check("a cub is small", cub is not null && view.GetWorgView(cub.Id) is { Figure.Size: < 0.8 });
        cam.Zoom = new Vector2(11, 11);
        cam.CenterOn(Units.ToScreen(kennel.Position));
        await Frames(90);
        await Shot("109_cub");

        // ---- The neighbours ----
        await ClickButton("diplomacy");
        await Frames(5);
        await Shot("109_neighbours");
        await ClickButton("diplomacy");
        var cold = world.Diplomacy.Factions.Where(f => f.Id != "orda" && !DiplomacyRules.Def(world, f).Brigands).All(f => !DiplomacyRules.Trusts(world, f));
        Check("the neighbours are cold, the horde is kin", cold && DiplomacyRules.IsKindred(world, world.Diplomacy.Get("orda")!)
            && Settlement.Presentation.Interface.FactionWords.Deals(world, world.Diplomacy.Get("orda")!).Any(t => t.Contains("цуценят")));
        await CancelTool();
        _main.Menus.Show(GameMenus.Screen.Main);
        await Frames(3);
        await ChooseRace(_main.Defs.Start.Race);
    }
}
