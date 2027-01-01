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

/// <summary>After the battle (stage С7, К4): wages, spoils, weariness, veterans, the memorial stone, named weapons, a banner given back (--after: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckAfterBattle()
    {
        var (hud, cam) = (_main.Hud, _main.Camera);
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
        foreach (var id in new[] { "storehouse", "house", "house", "barracks", "memorial_stone" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(3, 3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        if (world.Buildings.FirstOrDefault(b => b.DefId == "memorial_stone") is not { } stone) { Fail("a memorial stone", "not placed"); return; }
        Send(new AddResourceCommand("weapons", 3));
        for (var i = 0; i < 3; i++) Send(new TrainSoldierCommand(barracks.Id, "infantry"));
        await Step(3);
        if (world.Squads.Values.FirstOrDefault() is not { Members.Count: 3 } squad) { Fail("a squad for the test after the battle", $"{world.Squads.Count}"); return; }
        var soldiers = squad.Members.Select(world.GetSettler).OfType<Settler>().ToList();

        // ---- Wages and spoils ----
        if (!hud.MilitaryPanel.Visible) await ClickButton("military");
        await Frames(20);
        Check("the army panel tells the wages", hud.MilitaryBody.Text.Contains("Плата щосезону: 6 монет"), hud.MilitaryBody.Text);
        foreach (var s in soldiers) s.Soldier!.Unpaid = 1;
        var have = world.StockTotal("coins");
        await Frames(20);
        Check("…and what is owed", hud.MilitaryBody.Text.Contains("Солдатам винні: 6 монет"), hud.MilitaryBody.Text);
        Send(new AddResourceCommand("coins", 10));
        await StepUntil(() => WarRules.Debt(world) == 0, 300, 10);
        await Frames(20);
        Check("coins settle the debt", world.StockTotal("coins") == have + 4 && !hud.MilitaryBody.Text.Contains("винні"), $"{world.StockTotal("coins")}");
        var shares = world.SharesSpoils;
        await ClickButton("spoils");
        await Step(2);
        await Frames(20);
        Check("the button decides about the spoils", world.SharesSpoils != shares && hud.Buttons["spoils"].Text.Contains("комори"), hud.Buttons["spoils"].Text);

        // ---- A veteran with a named weapon ----
        var hero = soldiers[0];
        (hero.Battles, hero.SpoilsUntil) = (world.Defs.Military.Veterans.Battles, world.Day + 5);
        var sword = hero.Soldier!.Gear.First(g => g.Item == "weapons");
        (sword.Name, sword.Deed, sword.From) = ("Гроза", world.Defs.Deed("duel")!.For, "Остап");
        world.Weariness = 0.5;
        await Frames(20);
        Check("the army panel tells of weariness", hud.MilitaryBody.Text.Contains("Втома від війни: 50%"), hud.MilitaryBody.Text);
        await Shot("102_army");
        await ClickButton("military");
        _main.Tools.ShowSettler(hero.Id);
        await Frames(20);
        Check("a veteran and his weapon are known", hud.InfoText.Contains("Ветеран, боїв: 4") && hud.InfoText.Contains("«Гроза»") && hud.InfoText.Contains("Спадок: Остап") && hud.InfoText.Contains("частку здобичі"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("102_veteran");
        await CancelTool();
        // Where no roof hides him.
        for (var i = 0; i < 400; i++)
        {
            var at = start + new Vec2(System.Math.Cos(i * 2.4), System.Math.Sin(i * 2.4)) * (6 + i * 0.1);
            if (!world.Nav.IsWalkable(at) || world.Buildings.Any(b => b.Position.DistanceTo(at) < 13)) continue;
            hero.Position = hero.PreviousPosition = at;
            break;
        }
        cam.Zoom = new Vector2(12, 12);
        cam.CenterOn(Units.ToScreen(hero.Position));
        await Frames(20);
        Check("his weapon is gilded", _main.WorldView.GetSettlerView(hero.Id) is { Named: true });
        var gleamed = false;
        for (var i = 0; i < 80 && !gleamed; i++)
        {
            await Step(1);
            await Frames(1);
            cam.CenterOn(Units.ToScreen(hero.Position));
            gleamed = _main.WorldView.GetSettlerView(hero.Id) is { Gleam: > 0.8f };
        }
        Check("…and gleams now and then", gleamed);
        await Frames(3);
        await Shot("102_gleam");
        cam.Zoom = new Vector2(3, 3);

        // ---- The stone ----
        world.Fallen.Clear();
        _main.Tools.ShowBuilding(stone.Id);
        cam.CenterOn(Units.ToScreen(stone.Position));
        await Frames(20);
        Check("the stone is bare in good times", hud.InfoText.Contains("Імен ще немає"), hud.InfoText.ReplaceLineEndings(" / "));
        world.Fallen.Add(new Fallen(9001, "Мирон Рубака", world.Day, "bandit", null));
        world.Fallen.Add(new Fallen(9002, "Орина", world.Day, world.Defs.Diplomacy.WarEnemy, "Крем'янець"));
        await Frames(20);
        Check("the names of the fallen are on it", hud.InfoText.Contains("Полягло: 2") && hud.InfoText.Contains("Мирон Рубака") && hud.InfoText.Contains("похід на Крем'янець"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("102_stone");
        // The day of memory: people come and stand around.
        var i0 = 0;
        foreach (var s in world.Settlers.Where(s => !s.IsSoldier).Take(8))
        {
            var turn = i0++ * 0.8;
            s.Position = s.PreviousPosition = stone.Position + new Vec2(System.Math.Cos(turn), System.Math.Sin(turn)) * 4;
        }
        await Step(1);
        await Frames(10);
        await Shot("102_people");

        // ---- A banner given back ----
        const string foe = "chornogor";
        world.Trophies.Add(new Trophy(foe, world.Day));
        await ClickButton("diplomacy");
        await Frames(10);
        await ClickButton("dip:f:" + foe);
        await Frames(20);
        await ClickButton("dip:embassy");
        await Frames(20);
        var faction = world.Diplomacy.Get(foe)!;
        var before = faction.Attitude;
        Check("their banner may be given back in peace", hud.Buttons["dip:banner"].IsVisibleInTree() && !hud.Buttons["dip:banner"].Disabled);
        await Shot("102_banner");
        await ClickButton("dip:banner");
        await Step(3);
        await Frames(20);
        Check("they are grateful for it", world.Trophies.Count == 0 && faction.Attitude > before + 5 && !hud.Buttons["dip:banner"].IsVisibleInTree(), $"{before} -> {faction.Attitude}");

        // ---- The army sets out (К5) ----
        Send(new DeclareWarCommand(foe));
        await Step(2);
        foreach (var s in soldiers) s.Soldier!.Unpaid = 2;
        await ClickButton("dip:campaign");
        await Frames(20);
        Check("the campaign window tells of spirit and gear", hud.Diplomacy.CampaignText.Contains("спорядження") && hud.Diplomacy.CampaignText.Contains("Без духу сили менше") && hud.Diplomacy.CampaignText.Contains("немає плати"), hud.Diplomacy.CampaignText);
        await Shot("102_readiness");
        await ClickButton("diplomacy");
        // Everybody at home has somebody among the soldiers.
        var family = world.Settlers.Where(s => !s.IsSoldier).ToList();
        for (var i = 0; i < family.Count; i++) family[i].Guardian = soldiers[i % soldiers.Count].Id.Value;
        Send(new SendCampaignCommand(foe, faction.Towns.First(t => !t.Capital).Name, [.. soldiers.Select(s => s.Id.Value)], 0, CampaignAim.Spare, []));
        var seen = await StepUntil(() => world.Settlers.Where(s => s.CurrentStep?.Kind == StepKind.SeeOff).ToList() is var there && there.Count(s => !s.IsSoldier) >= 2 && there.Count(s => s.IsSoldier) >= 2, ticksPerDay / 2, 5);
        var waiting = world.Settlers.Where(s => s.CurrentStep?.Kind == StepKind.SeeOff && !s.IsSoldier).ToList();
        // The army passes by while they stand there.
        var place = waiting.Count > 0 ? waiting[0].Position : start;
        var nearest = soldiers.Where(s => world.GetSettler(s.Id) is not null).Select(s => s.Position.DistanceTo(place)).DefaultIfEmpty(999).Min();
        GD.Print($"AUTOTEST farewell: the nearest soldier is {nearest:0} m away");
        Check("the soldiers stop to say goodbye", nearest < 8, $"{nearest:0} m");
        if (waiting.Count > 0) cam.CenterOn(Units.ToScreen(waiting[0].Position));
        await Frames(20);
        await CancelTool();
        await Frames(5);
        Check("families see the army off by the road", seen, $"{waiting.Count} by the road");
        await Shot("102_farewell");
    }
}
