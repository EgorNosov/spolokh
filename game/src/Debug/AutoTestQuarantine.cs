using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Presentation.Interface;
using Settlement.Presentation.Interiors;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Population;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Quarantine (stage С6, Б4): the sick in bed, those who feed them, the house for the sick, an outbreak, "let nobody in" (--quarantine: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckQuarantine()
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
        void Look(Vec2 at) => cam.CenterOn(Units.ToScreen(at));
        void Ail(Settler s, string id, double days = 6) => (s.Disease, s.DiseaseLeft) = (id, days);
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetThreatsCommand(false));
        await Step(5);
        var start = world.Map.StartPosition;
        world.Research.Done.Add("commerce");
        foreach (var id in new[] { "storehouse", "house", "house", "house", "well", "trading_post" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(4, 4);
        var (food, water) = (world.Defs.NeedIndex("food"), world.Defs.NeedIndex("water"));
        await StepUntil(() => world.Settlers.All(s => s.Home is not null), ticksPerDay / 2, 10);
        foreach (var s in world.Settlers) (s.Disease, s.DiseaseLeft, s.Rest) = (null, 0, 1);
        await Frames(20);
        Check("nothing to shut the settlement off for", !hud.Buttons["closed"].Visible);

        // ---- In bed at home, and a neighbour with a bucket ----
        var patient = world.Settlers.First(s => !FamilyRules.IsChild(world, s) && !s.Nursed);
        Ail(patient, "flux");
        var lies = await StepUntil(() => QuarantineRules.LiesAt(world, patient) is not null, ticksPerDay, 10);
        _main.Tools.SelectSettler(patient.Id);
        await Frames(20);
        Check("the sick lie at home", lies && hud.InfoText.Contains("Лежить удома"), $"{patient.Activity} {hud.InfoText}");
        (patient.Needs[food], patient.Needs[water]) = (0.34, 0.34);
        var carried = await StepUntil(() => world.Settlers.Any(s => s.Activity == SettlerActivity.CaringForSick && view.GetSettlerView(s.Id) is { Visible: true, Presence: 1 }), ticksPerDay, 2);
        if (world.Settlers.FirstOrDefault(s => s.Activity == SettlerActivity.CaringForSick) is { } carer)
        {
            Look(carer.Position);
            await Frames(20);
            var told = hud.InfoText;
            _main.Tools.SelectSettler(carer.Id);
            await Frames(20);
            Check("a neighbour carries food and water to the sick", carried && told.Contains("Їжу, воду чи дрова несе") && hud.InfoText.Contains("доглядає хворого"), $"{told} | {hud.InfoText}");
            await Shot("96_carer");
        }
        else Fail("a neighbour carries food and water to the sick", string.Join(", ", world.Settlers.Select(s => s.Activity)));
        Check("the sick one eats and drinks without getting up", await StepUntil(() => patient.Needs[food] > 0.5 && patient.Needs[water] > 0.5, ticksPerDay, 5) && world.Settlers.Sum(s => s.SickServed) >= 2,
            $"{patient.Needs[food]:0.00} {patient.Needs[water]:0.00} {patient.Activity}");

        // ---- Too weak to come through it alone ----
        var weak = world.Settlers.First(s => s.Id != patient.Id && !s.Nursed && s.Disease is null && !FamilyRules.IsChild(world, s));
        Ail(weak, "fever", world.Defs.Disease("fever").DurationDays);
        (weak.Rest, weak.Health) = (0.05, 1);
        _main.Tools.SelectSettler(weak.Id);
        await Frames(20);
        var advice = Advisor.All(world).ToList();
        Check("the panel and the advice say who may not come through it", hud.InfoText.Contains("Без травниці може не встояти") && hud.InfoText.Contains("недосипання") && advice.Any(a => a.Id == "dying" && a.Text.Contains(weak.Name)),
            $"{hud.InfoText.ReplaceLineEndings(" / ")} | {string.Join("; ", advice.Select(a => a.Text))}");
        await Shot("96_weak");
        (weak.Disease, weak.DiseaseLeft, weak.Rest) = (null, 0, 1);

        // ---- An outbreak ----
        foreach (var s in world.Settlers.Where(s => !s.Nursed).Take(4)) Ail(s, "fever");
        await Step(20);
        await Frames(20);
        Check("an outbreak is told of", world.Outbreak is not null && hud.AlertLabel.Text.Contains("Пошесть!") && world.EventLog.Any(e => e.EventId == "plague:fever"), hud.AlertLabel.Text);

        // ---- The house for the sick ----
        await PlaceNear("sickhouse", start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        if (world.Buildings.FirstOrDefault(b => b.DefId == "sickhouse") is not { } ward) { Fail("the house for the sick", "no place"); return; }
        var moved = await StepUntil(() => world.Settlers.Count(s => QuarantineRules.LiesAt(world, s) == ward.Id) >= 4, ticksPerDay, 10);
        _main.Tools.ShowBuilding(ward.Id);
        Look(ward.Position);
        var inside = view.GetBuildingView(ward.Id)!;
        // Those who came in walk to their beds first.
        _main.Sim.Clock.Resume();
        var bedded = await WaitFor(() => inside.Open >= 1 && !inside.Arrivals.Any() && inside.Figures.Count(f => f.Place.Use == RoomUseKind.Sleep) >= 4, 30);
        _main.Sim.Clock.Pause();
        await Frames(20);
        Check("the sick lie in the house for them, each in a bed", moved && bedded && hud.InfoText.Contains("із 6") && inside.Figures.Select(f => f.Place).Distinct().Count() == inside.Figures.Count,
            $"{moved} {string.Join(", ", inside.Figures.Select(f => f.Place.Use))} {hud.InfoText.ReplaceLineEndings(" / ")}");
        await Shot("97_ward");
        _main.Tools.ClearSelected();
        view.SetSelected(null);
        await Frames(10);
        await Shot("97_ward_outside");

        // ---- Nobody is let in ----
        // Merchants need some days to come; until then the patients stay ill and everybody is fed.
        _keepFed = true;
        var came = await StepUntil(() =>
        {
            foreach (var s in world.Settlers) if (s.Disease is not null) (s.DiseaseLeft, s.Health) = (3, 1);
            return world.Caravans.Count > 0;
        }, 20000, 20);
        _keepFed = false;
        Check("the button is there while someone is sick", came && hud.Buttons["closed"].Visible, $"{world.Caravans.Count}");
        await ClickButton("closed");
        await Step(5);
        await Frames(20);
        Check("nobody is let in, the merchants turn round", QuarantineRules.IsClosed(world) && hud.Buttons["closed"].ButtonPressed && world.Caravans.All(c => c.Phase == CaravanPhase.Leaving) && world.EventLog.Any(e => e.EventId == "turned_back"),
            string.Join(", ", world.Caravans.Select(c => c.Phase)));
        await Shot("98_closed");
        foreach (var s in world.Settlers) if (s.Disease is not null) s.DiseaseLeft = 0.0001;
        await StepUntil(() => world.Outbreak is null, ticksPerDay / 2, 10);
        await Frames(20);
        Check("the outbreak is over", world.Outbreak is null && !hud.AlertLabel.Text.Contains("Пошесть!") && world.EventLog.Any(e => e.EventId.StartsWith("plague_")), hud.AlertLabel.Text);
        await ClickButton("closed");
        await Step(3);
        await Frames(20);
        Check("the settlement is open again, and the button is gone", !QuarantineRules.IsClosed(world) && !hud.Buttons["closed"].Visible);
        Send(new SetTimeOfDayCommand(null));
        Send(new SetWeatherCommand(null));
        Send(new SetSeasonCommand(null));
        await Step(3);
    }
}
