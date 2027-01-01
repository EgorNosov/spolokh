using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Core.Defs;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Presentation.People;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>The horde of the orcs (stage "New troops", Д6): riders on great wolves, their howl, their fight, how they fall, a rider's party (--horde: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckHorde()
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
        foreach (var id in new[] { "house", "storehouse" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(6, 6);
        var house = world.Buildings.First(b => b.DefId == "house");
        var look = PeopleSprites.Look;

        // ---- They come ----
        var howls = _main.Sound.Started.GetValueOrDefault("howl");
        var spot = SpotNear(world, house.Position, 34);
        Send(new SendBandCommand("orda", 9, spot));
        await Step(1);
        var raid = world.Raids.Last();
        await Frames(10);
        cam.CenterOn(Units.ToScreen(spot));
        await Frames(60);
        var band = raid.Members.Select(id => world.GetEnemy(id)!).ToList();
        var riders = band.Where(e => e.DefId == "wolfrider").ToList();
        Check("the horde sends riders and men on foot, led by a rider", riders.Count > 1 && band.Any(e => e.DefId == "ravager") && band[0].DefId == "wolfrider"
            && EnemyLooks.NameOf(look, world, band[0]) == "Ватажок", TroopRules.Band(world, raid));
        Check("the riders sit on great wolves", riders.All(e => view.GetEnemyView(e.Id) is { Mount.Look.Id: "worg", Person.Race.Id: "orc" } v && look.AnimationNames[v.Action.Anim].StartsWith("ride")),
            string.Join(", ", riders.Select(e => view.GetEnemyView(e.Id) is { } v ? $"{v.Mount?.Look.Id} {look.AnimationNames[v.Action.Anim]}" : "not drawn")));
        await Shot("108_horde");
        cam.Zoom = new Vector2(14, 14);
        cam.CenterOn(Units.ToScreen(band[0].Position) + new Vector2(0, -8));
        await Frames(120); // the near pictures are painted on the way
        await Shot("108_rider_close");
        cam.Zoom = new Vector2(6, 6);
        bool Howled() => _main.Sound.Started.GetValueOrDefault("howl") > howls;
        _main.Sim.Clock.Resume(); // the world is silent while paused
        await RealTime(Howled, 5);
        _main.Sim.Clock.Pause();
        await Frames(3);
        Check("they are heard before they come: the leader's wolf howls", Howled());
        if (riders.FirstOrDefault(e => world.GetEnemy(e.Id) is not null && EnemyLooks.IsMoving(e)) is { } running)
        {
            cam.CenterOn(Units.ToScreen(running.Position));
            await Frames(10);
            var v = view.GetEnemyView(running.Id)!;
            var at = v.MountPose.Frame;
            var seen = false;
            for (var i = 0; i < 20 && !seen; i++)
            {
                await Step(1);
                await Frames(2);
                seen = v.MountPose.Frame != at;
            }
            Check("the wolf runs under its rider", seen && v.Mount!.Look.Animations[v.MountPose.Anim].Name is "walk" or "run" && v.MountPose.Facing == (int)v.Facing * 2, $"{v.MountPose} {v.Facing}");
            await Shot("108_running");
        }
        else Fail("the wolf runs under its rider", "nobody moves");

        // ---- One of them in words ----
        _main.Tools.SelectEnemy(riders[0].Id);
        await Frames(5);
        Check("the card tells who is good against riders", hud.InfoText.Contains("Списник", StringComparison.OrdinalIgnoreCase), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();
        Send(new ClearEnemiesCommand());
        await Step(2);

        // ---- They fight and fall ----
        var men = world.Settlers.Where(s => !s.IsSoldier && !FamilyRules.IsChild(world, s)).Take(3).ToList();
        var field = SpotNear(world, house.Position, 24);
        await PlaceNear("barracks", start);
        Send(new FinishAllConstructionCommand());
        await Step(2);
        foreach (var _ in men) Send(new TrainSoldierCommand(world.Buildings.First(b => b.DefId == "barracks").Id, "militia"));
        await Step(2);
        men = world.Settlers.Where(s => s.IsSoldier).ToList();
        foreach (var squad in world.Squads.Values.ToList()) Send(new SquadOrderCommand(squad.Id, OrderKind.Guard, field));
        for (var i = 0; i < men.Count; i++)
        {
            men[i].Health = 100;
            (men[i].Position, men[i].PreviousPosition, men[i].Path) = (field + new Vec2(0, i * 1.5), field + new Vec2(0, i * 1.5), null);
        }
        Send(new SendBandCommand("orda", 1, field + new Vec2(5, 1), "wolfrider"));
        await Step(1);
        var foe = world.GetEnemy(world.Raids.Last().Members[0])!;
        cam.Zoom = new Vector2(9, 9);
        cam.CenterOn(Units.ToScreen(field + new Vec2(1.5, 1)));
        await StepUntil(() => { foreach (var m in men) m.Health = 100; return EnemyLooks.IsFighting(foe) && foe.Cooldown > 0 || world.GetEnemy(foe.Id) is null; }, 150, 1);
        await Frames(60);
        var rider = view.GetEnemyView(foe.Id);
        Check("beast and rider strike together", rider is not null && look.AnimationNames[rider.Action.Anim] == "ride_fight" && rider.Mount!.Look.Animations[rider.MountPose.Anim].Name == "strike",
            rider is null ? "gone" : $"{look.AnimationNames[rider.Action.Anim]}, {rider.Mount!.Look.Animations[rider.MountPose.Anim].Name}");
        await Shot("108_fight");
        // Whom he strikes strikes back.
        // Struck down, one of the two may get up again: then he falls a little later.
        await StepUntil(() =>
        {
            foreach (var m in men) m.Health = 100;
            foreach (var e in world.Enemies) (e.Hp, e.Spirit) = (Math.Min(e.Hp, 1), 1);
            return world.EnemyCount == 0;
        }, 600, 1);
        await Step(8);
        await Frames(30);
        Check("both fall: the rider beside his wolf", view.Fallen.Any(b => b.Beast?.Look.Id == "worg") && view.Fallen.Any(b => b.Person?.Race.Id == "orc"),
            $"{view.Fallen.Count} bodies, {foe.Hp:0} hp, men {string.Join(", ", men.Select(m => $"{m.Position} {m.Activity}"))}, {world.EventLog[^1].Text}");
        await Shot("108_fallen");

        // ---- Struck from the saddle ----
        Send(new ClearEnemiesCommand());
        await Step(2);
        Send(new SendBandCommand("orda", 8, field + new Vec2(5, 1), "wolfrider"));
        await Step(1);
        var last = world.Raids.Last();
        foreach (var id in last.Members.Skip(1)) world.GetEnemy(id)!.LootResource = null;
        await StepUntil(() =>
        {
            foreach (var m in men) m.Health = 100;
            foreach (var e in world.Enemies) if (e.DefId == "wolfrider") (e.Hp, e.Spirit) = (Math.Min(e.Hp, 1), 1);
            return world.Enemies.Any(e => e.DefId is "unhorsed" or "worg");
        }, 900, 1);
        var thrown = world.Enemies.FirstOrDefault(e => e.DefId is "unhorsed" or "worg");
        if (thrown is not null) cam.CenterOn(Units.ToScreen(thrown.Position));
        await Frames(40);
        Check("one struck from the saddle fights on, or his wolf does", thrown is not null && view.GetEnemyView(thrown.Id) is { Mount: null } alone && (thrown.DefId == "worg" ? alone.Beast is not null : alone.Person is not null),
            thrown?.DefId ?? "nobody was thrown");
        await Shot("108_thrown");
        Send(new ClearEnemiesCommand());
        await Step(2);

        // ---- What a rider robbed hangs behind his saddle ----
        Send(new SendBandCommand("orda", 1, SpotNear(world, house.Position, 40), "wolfrider"));
        await Step(1);
        var robber = world.GetEnemy(world.Raids.Last().Members[0])!;
        (robber.LootResource, robber.LootAmount) = ("grain", 8);
        await Frames(10);
        cam.Zoom = new Vector2(14, 14);
        cam.CenterOn(Units.ToScreen(robber.Position) + new Vector2(0, -8));
        await Frames(90);
        Check("the booty is seen at the saddle", view.GetEnemyView(robber.Id) is { Loot: true });
        await Shot("108_booty");
        cam.Zoom = new Vector2(9, 9);
        Send(new ClearEnemiesCommand());
        await Step(2);

        // ---- The tracks of the day before ----
        world.Diplomacy.Journeys.Add(new Journey { Faction = "orda", ArrivesDay = world.Day + 1, Tracks = SpotNear(world, house.Position, 40) });
        await Frames(10);
        cam.CenterOn(Units.ToScreen(world.Diplomacy.Journeys[^1].Tracks!.Value));
        await Frames(60);
        Check("the tracks of their wolves lie by the village", view.Signs.TryGetValue("tracksorda", out var prints) && prints.Kind == SignKind.Tracks);
        await Shot("108_tracks");
        world.Diplomacy.Journeys.RemoveAll(j => j.Tracks is not null);

        // ---- A party of theirs ----
        var party = PartyRules.Spawn(world, world.Diplomacy.Get("orda")!, PartyKind.Reinforcement, 4);
        party.Position = party.PreviousPosition = field; // with nobody to fight it rides home
        await Step(3);
        await Frames(10);
        cam.CenterOn(Units.ToScreen(party.Position));
        await Frames(60);
        Check("riders ride in a party as well", view.GetPartyView(party.Id) is { } shown && shown.Mounts.Any(m => m is not null) && shown.People.All(p => p.Race.Id == "orc"),
            $"{view.GetPartyView(party.Id)?.Mounts.Count} drawn, {string.Join(", ", party.Members.Select(m => m.Kind))}, {party.Phase}, {world.Diplomacy.Parties.Count} parties, at {party.Position}");
        await Shot("108_party");
        await CancelTool();
    }
}
