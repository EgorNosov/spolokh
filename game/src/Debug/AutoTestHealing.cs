using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Game.View;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Herbs and healing (stage С6, Б3): gathering, care, coughs, sick beasts, soup, the fox trap and its hat, the leader's bell, a road grown over (--healing: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckHealing()
    {
        var (hud, cam, view) = (_main.Hud, _main.Camera, _main.WorldView);
        _keepFed = false;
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
        void Season(string id) => Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == id)));
        void Look(Vec2 at) => cam.CenterOn(Units.ToScreen(at));
        Season("summer");
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetThreatsCommand(false));
        await Step(5);
        var start = world.Map.StartPosition;
        // The goods of the creative mode are endless: here they are counted.
        Send(new SetInfiniteResourcesCommand(false));
        foreach (var id in new[] { "storehouse", "house", "house", "well", "healer", "pen" }) await PlaceNear(id, start);
        await PlaceNear("fox_trap", world.Buildings.First(b => b.DefId == "house").Position);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "healer") is not { } hut) { Fail("the healer's hut", "no place"); return; }
        // The healer may be carrying some to her shelf already.
        for (var i = 0; i < 12; i++)
        {
            foreach (var (_, storage) in world.Storages().ToList())
                foreach (var id in new[] { "herbs", "meat", "fish", "iron" }) storage.TakeUnreserved(id, 1000);
            world.GetState(hut.Id)!.Input!.TakeUnreserved("herbs", 1000);
            await Step(40);
        }
        Send(new AddResourceCommand("bread", 150));
        Send(new AddResourceCommand("firewood", 60));
        await Step(5);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(4, 4);

        // ---- Herbs ----
        var gathers = await StepUntil(() => world.Settlers.Any(s => s is { Activity: SettlerActivity.GatheringHerbs, StepStarted: true }), ticksPerDay * 2, 10);
        if (world.Settlers.FirstOrDefault(s => s.Activity == SettlerActivity.GatheringHerbs) is { } healer)
        {
            Look(healer.Position);
            _main.Tools.SelectSettler(healer.Id);
            await Frames(20);
            Check("the healer gathers herbs in the meadow", gathers && hud.InfoText.Contains("збирає трави"), hud.InfoText);
            Check("only what concerns a person is in its panel", !hud.Buttons["bell"].IsVisibleInTree() && !hud.Buttons["train_ox"].IsVisibleInTree());
            await Shot("90_herbs");
        }
        else { Fail("the healer gathers herbs in the meadow", $"{world.GetState(hut.Id)!.Status} workers {world.GetState(hut.Id)!.Workers.Count} herbs {HealingRules.Stock(world)}/{HealingRules.Wanted(world)} season {HealingRules.IsSeason(world)} rain {HayRules.IsRaining(world)} enemies {world.EnemyCount} share {HerdRules.ShareAt(world, HerdRules.SquareAt(world, hut.Position + new Vec2(0, 20))):0.00} " + string.Join(", ", world.Settlers.Select(s => s.Activity))); return; }
        var stocked = await StepUntil(() => HealingRules.Stock(world) >= 5, ticksPerDay * 3, 10);
        _main.Tools.ShowBuilding(hut.Id);
        await Frames(20);
        Check("herbs lie ready in the hut", stocked && world.GetState(hut.Id)!.Input!.Amount("herbs") > 0 && hud.InfoText.Contains("Трав:"), hud.InfoText);

        // ---- Care that takes days, coughs ----
        var patient = world.Settlers.First(s => s.Workplace != hut.Id && !FamilyRules.IsChild(world, s) && !s.Nursed);
        (patient.Disease, patient.DiseaseLeft) = ("chill", world.Defs.Disease("chill").DurationDays);
        await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.25 and < 0.35, ticksPerDay * 2, 5);
        var cared = await StepUntil(() => patient.CareLeft > 0, ticksPerDay, 5);
        _main.Tools.SelectSettler(patient.Id);
        await Frames(20);
        Check("the healer gives herbs and the sickness goes on for days", cared && patient is { Disease: not null, CareHerbs: true } && hud.InfoText.Contains("дала трави"), hud.InfoText);
        var figure = view.GetSettlerView(patient.Id)!;
        var coughed = false;
        // The sick keep to their beds (Б4): only thirst brings this one out to the well.
        var thirst = world.Defs.NeedIndex("water");
        for (var i = 0; i < 900 && !coughed; i++) { (patient.Needs[thirst], patient.Health) = (0.1, 1); await Step(1); coughed = figure is { Cough: > 0.6f, Visible: true, Presence: 1 }; if (patient.Disease is null) patient.Disease = "chill"; patient.DiseaseLeft = 2; }
        Look(patient.Position);
        await Frames(6);
        patient.Needs[thirst] = 1;
        Check("the sick cough, and it is seen", coughed, $"{figure.Cough:0.00} {patient.Activity}");
        await Shot("91_cough");

        // ---- Soup ----
        Send(new AddResourceCommand("meat", 10));
        var food = world.Defs.NeedIndex(world.Defs.NeedSettings.FoodNeed);
        world.Defs.TryGetNeedIndex(world.Defs.Threats.Sickness.WarmthNeed, out var warmth);
        var soup = await StepUntil(() =>
        {
            (patient.Disease, patient.DiseaseLeft, patient.CareLeft) = ("chill", 2, 0.5);
            (patient.Needs[food], patient.Needs[warmth]) = (Math.Min(patient.Needs[food], 0.7), Math.Max(patient.Needs[warmth], 0.6));
            return patient.SoupLeft > 0;
        }, ticksPerDay * 2, 5);
        await Frames(20);
        Check("a hot soup helps against the cold", soup && hud.InfoText.Contains("юшка"), $"{patient.Activity} {patient.Home} {hud.InfoText}");
        (patient.Disease, patient.DiseaseLeft, patient.CareLeft) = (null, 0, 0);

        // ---- The healer ill: somebody stands in ----
        healer = world.GetSettler(world.GetState(hut.Id)!.Workers[0])!;
        (healer.Disease, healer.DiseaseLeft) = ("fever", 4);
        _main.Tools.ShowBuilding(hut.Id);
        await Frames(20);
        Check("the hut tells that the healer is ill and nobody can stand in", hud.InfoText.Contains("лікувати нікому"), hud.InfoText);
        patient.Herbalist = true;
        await Frames(20);
        Check("whoever knows the herbs stands in", hud.InfoText.Contains($"заступає {patient.Name}"), hud.InfoText);
        (healer.Disease, healer.DiseaseLeft, healer.CareLeft) = (null, 0, 0);

        // ---- Sick beasts and the leader's bell ----
        if (world.Buildings.FirstOrDefault(b => b.DefId == "pen") is not { } pen) { Fail("a pen", "no place"); return; }
        var l = world.Livestock;
        for (var i = 0; i < 4; i++) l.Animals[96_000 + i] = new Animal(96_000 + i, i < 2 ? "cow" : "sheep", Sex.Female, world.Day - 60 + i, pen.Position) { Pen = pen.Id, Satiety = 0.9 };
        l.Animals[96_000].Sick = l.Animals[96_002].Sick = world.Defs.Livestock.Murrain.Days;
        var beasts = await StepUntil(() => world.Settlers.Any(s => s is { StepStarted: true, CurrentStep.Kind: StepKind.TreatBeasts }), ticksPerDay * 2, 3);
        Look(pen.Position);
        await Frames(10);
        await Shot("92_beasts");
        Check("the healer goes to the sick beasts", beasts && await StepUntil(() => l.Animals.Values.Any(a => a.CareLeft > 0), ticksPerDay, 5) && world.EventLog.Any(e => e.EventId == "beasts_treated"));
        _main.Tools.ShowBuilding(pen.Id);
        await Frames(20);
        // Free in the creative mode; what it costs is told all the same (and paid in HealingTests).
        var told = hud.Buttons["bell"] is { Visible: true, Disabled: false } button && button.TooltipText.Contains("Коштує: залізо 1");
        await ClickButton("bell");
        await Step(3);
        await Frames(20);
        Check("a bell is hung on the leader", told && HerdRules.HasBell(world, pen.Id) && !hud.Buttons["bell"].Visible, hud.Buttons["bell"].TooltipText);

        // ---- The fox in the trap, and the hat ----
        if (world.Buildings.FirstOrDefault(b => b.DefId == "fox_trap") is not { } trap) { Fail("a fox trap", "no place"); return; }
        _main.Tools.ShowBuilding(trap.Id);
        Look(trap.Position);
        await Frames(20);
        Check("the trap waits", hud.InfoText.Contains("Насторожена"), hud.InfoText);
        await Shot("93_trap");
        var home = world.Buildings.First(b => b.DefId == "house");
        var caught = false;
        l.Animals[96_010] = new Animal(96_010, "hen", Sex.Female, world.Day - 40, home.Position) { Pen = home.Id, Satiety = 0.9 };
        for (var night = 0; night < 8 && !caught; night++)
        {
            await StepUntil(() => world.DayPosition(_main.Sim.GameSeconds) is > 0.05 and < 0.1, ticksPerDay * 2, 5);
            if (!l.Animals.ContainsKey(96_010)) l.Animals[96_010] = new Animal(96_010, "hen", Sex.Female, world.Day - 40, home.Position) { Pen = home.Id, Satiety = 0.9 };
            Send(new CallFoxCommand());
            await StepUntil(() => l.Fox is null or { Leaving: true }, 1500, 5);
            caught = world.GetState(trap.Id)!.Caught > 0;
            await Step(ticksPerDay / 5);
        }
        Check("a fox falls into the trap, and somebody gets a hat", caught && world.Settlers.Any(s => s.FurHat) && world.EventLog.Any(e => e.EventId == "fox_trapped"));
        Season("winter");
        Send(new SetSnowCommand(1));
        await Step(10);
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        if (world.Settlers.FirstOrDefault(s => s.FurHat) is { } owner)
        {
            var worn = await StepUntil(() => view.GetSettlerView(owner.Id)! is { Visible: true, Presence: 1, Fur: true }, ticksPerDay, 3);
            _main.Tools.SelectSettler(owner.Id);
            Look(owner.Position);
            await Frames(20);
            Check("it is worn in winter", worn && view.GetSettlerView(owner.Id)!.Person.Parts.Any(p => p.Kind == "fur") && hud.InfoText.Contains("шапка"), hud.InfoText);
            await Shot("94_fur_hat");
        }
        _main.Tools.ClearSelected();

        // ---- A dirt road nobody walks ----
        Season("summer");
        Send(new SetSnowCommand(0));
        await Step(5);
        Vec2? from = null;
        for (var ring = 130.0; ring < 300 && from is null; ring += 10)
        for (var k = 0; k < 16 && from is null; k++)
            if (start + new Vec2(Math.Cos(k * Math.Tau / 16), Math.Sin(k * Math.Tau / 16)) * ring is var p && world.CheckRoadPlacement("dirt_road", p, p + new Vec2(24, 0)) == PlacementError.None) from = p;
        if (from is not { } place) { Fail("a place for the road", "none"); return; }
        Send(new PlaceRoadCommand("dirt_road", place, place + new Vec2(24, 0)));
        await Step(5);
        var road = world.Roads.First(r => r.Start.DistanceTo(place) < 0.1);
        cam.Zoom = new Vector2(2.5f, 2.5f);
        Look(place + new Vec2(12, 0));
        await Frames(20);
        await Shot("95_road_new");
        _keepFed = true;
        await StepUntil(() => world.OvergrownStage(road.Id) >= 2, ticksPerDay * 40, 100);
        _keepFed = false;
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(5);
        Look(place + new Vec2(12, 0));
        await Frames(20);
        Check("a dirt road nobody walks grows over", world.OvergrownStage(road.Id) > 0 && view.Roads.GrassAt(place + new Vec2(12, 0)) > 0.3, $"{world.RoadUse(road.Id):0.00} {view.Roads.GrassAt(place + new Vec2(12, 0)):0.00}");
        await Shot("95_road_overgrown");
        Send(new SetWeatherCommand(null));
        Send(new SetSeasonCommand(null));
        await Step(3);
    }
}
