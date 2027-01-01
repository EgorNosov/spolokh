using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Order in the community (stage С8): a theft by night, who saw it, the advice, the larder for the poor (--law: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckLaw()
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
        void Look(Settler s) => cam.CenterOn(Units.ToScreen(s.Position));
        Send(new SetSeasonCommand(world.Defs.Seasons.ToList().FindIndex(s => s.Id == "summer")));
        Send(new SetWeatherCommand(world.Defs.Weather.ToList().FindIndex(x => x.Id == "clear")));
        Send(new SetThreatsCommand(false));
        await Step(5);
        foreach (var id in new[] { "storehouse", "house", "house", "house", "well" }) await PlaceNear(id, world.Map.StartPosition);
        Send(new FinishAllConstructionCommand());
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(3);
        if (hud.CreativePanel.Visible) await ClickButton("creative");
        cam.Zoom = new Vector2(5, 5);
        await StepUntil(() => world.Settlers.All(s => s.Home is not null), ticksPerDay / 2, 10);
        void Feed() { foreach (var s in world.Settlers) { Array.Fill(s.Needs, 1); (s.Disease, s.DiseaseLeft, s.Rest) = (null, 0, 1); } }
        bool Grown(Settler s) => FamilyRules.CanWork(world, s) && !s.IsSoldier && s.Home is not null;

        // ---- Hunger is remembered, and the thief goes out by night ----
        Send(new SetTimeOfDayCommand(DayPhase.Night));
        await Step(5);
        Feed();
        var thief = world.Settlers.First(Grown);
        world.Law.Want[thief.Id.Value] = 2;
        _main.Tools.SelectSettler(thief.Id);
        await Frames(20);
        Check("the card tells of long hunger", hud.InfoText.Contains("голоду: 2 дн."), hud.InfoText.ReplaceLineEndings(" / "));
        (world.Law.Thief, world.Law.Begun, world.Law.Open) = (thief.Id.Value, false, null);
        var left = await StepTill(() => thief.HasCargo, ticksPerDay / 4);
        Look(thief);
        await Frames(40);
        Check("somebody carries food home in the middle of the night", left && thief.Activity == SettlerActivity.Sneaking && view.GetSettlerView(thief.Id) is { Visible: true } && hud.InfoText.Contains("кудись іде"), $"{thief.Activity} {hud.InfoText}");
        await Shot("110_thief");

        // ---- A neighbour who cannot sleep ----
        var witness = world.Settlers.Last(s => Grown(s) && s.Home != thief.Home);
        world.Law.Cases.Last().Witness ??= witness.Id.Value;
        world.Law.Cases.Last().WitnessName ??= witness.Name;
        var hidden = await StepTill(() => world.Law.Hoards.Count > 0 || world.Law.Thief is null, ticksPerDay / 4);
        Check("the food is hidden at home", hidden && world.Law.Hoards.ContainsKey(thief.Home!.Value.Value), $"{world.Law.Hoards.Count} hoards");
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        var told = await StepTill(() => world.Law.Cases.All(x => x.Told), ticksPerDay);
        await Frames(20);
        Check("in the morning the settlement hears of it", told && world.EventLog.Any(e => e.Text.Contains("Злодія впізнали")), world.EventLog.LastOrDefault()?.Text ?? "");
        Check("the card of the thief tells of the theft and the witness", hud.InfoText.Contains("Крадіжка") && hud.InfoText.Contains("Свідок"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("110_known");
        await CancelTool();
        await SelectBuilding(world, world.GetBuilding(thief.Home!.Value)!);
        await Frames(10);
        Check("the house tells what is hidden in it", hud.InfoText.Contains("Схована крадена їжа"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();
        Check("the adviser points to the larder", Advisor.All(world).Any(a => a.Id == "theft"), string.Join("; ", Advisor.All(world).Select(a => a.Id)));

        // ---- The larder for the poor ----
        await SelectBuilding(world, world.Buildings.First(b => b.DefId == "storehouse"));
        await Frames(10);
        await ClickButton("larder:up");
        await ClickButton("larder:up");
        await Step(3);
        await Frames(10);
        var step = world.Defs.Law.Larder.Step;
        Check("the larder is set aside with the buttons of a store", world.Law.Larder == 2 * step && hud.Buttons["larder:up"].TooltipText.Contains("Комора для бідних"), $"{world.Law.Larder}");
        await Shot("110_larder");
        await ClickButton("larder:down");
        await Step(3);
        Check("and made smaller", world.Law.Larder == step, $"{world.Law.Larder}");
        Check("then the adviser is silent", Advisor.All(world).All(a => a.Id is not ("theft" or "want")));
        await CancelTool();

        // ---- The court (Л2) ----
        world.Law.Court = null;
        var theft = world.Law.Cases.Last();
        theft.Verdict = null;
        Feed();
        foreach (var id in new[] { "stockade" }) await PlaceNear(id, world.Map.StartPosition);
        Send(new FinishAllConstructionCommand());
        Send(new SetTimeOfDayCommand(null));
        await Step(3);
        var called = await StepTill(() => world.Law.Court is not null, ticksPerDay);
        await Frames(20);
        Check("the community calls a court", called && hud.Buttons["court"].IsVisibleInTree() && hud.Buttons["court"].Text.Contains("ваше слово") && !hud.CourtPanel.Visible, hud.Buttons["court"].Text);
        var gathered = await StepTill(() => world.Law.Court is { Sits: true } && CourtRules.Stands(thief) && world.Settlers.Count(CourtRules.Stands) >= 3, ticksPerDay * 2);
        cam.CenterOn(Units.ToScreen(world.Law.Court?.Place ?? thief.Position));
        await Frames(60);
        Check("people stand around the accused", gathered && view.GetSettlerView(thief.Id) is { Visible: true }, $"{world.Settlers.Count(CourtRules.Stands)} stand, {thief.Activity}");
        Check("the window of the court opens by itself and tells of the matter", hud.CourtPanel.Visible && hud.CourtPanel.Said.Contains("Звинувачення в крадіжці") && hud.CourtPanel.Said.Contains("Свідок"), hud.CourtPanel.Said.ReplaceLineEndings(" / "));
        Check("without doubt nobody is let go, and a stockade is there", !hud.Buttons["court:LetGo"].Visible && !hud.Buttons["court:Jail"].Disabled, hud.Buttons["court:Jail"].TooltipText);
        await Shot("111_court");
        await ClickButton("court:Jail");
        await Step(20);
        await Frames(20);
        Check("the word is carried out", world.Law.Court is null && !hud.CourtPanel.Visible && CourtRules.JailOf(world, thief) is not null && world.EventLog.Any(e => e.Text.Contains("Вирок: острог")), world.EventLog.LastOrDefault()?.Text ?? "");
        var sits = await StepTill(() => CourtRules.SitsIn(world, thief) is not null, ticksPerDay);
        await Frames(40);
        await SelectBuilding(world, world.Buildings.First(b => b.DefId == "stockade"));
        await Frames(10);
        Check("the stockade tells of its own people", sits && hud.InfoText.Contains(thief.Name), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("111_jail");
        await CancelTool();

        // ---- Driven out ----
        world.Law.Jailed.Clear();
        theft.Verdict = null;
        await StepTill(() => world.Law.Court is not null, ticksPerDay);
        await Frames(20);
        await ClickButton("court");
        await Frames(5);
        await ClickButton("court:Exile");
        await Step(2);
        await Frames(20);
        Check("the word may be given beforehand", world.Law.Court is { Said: Settlement.Simulation.Law.Verdict.Exile } && hud.CourtPanel.Said.Contains("можна передумати"), hud.CourtPanel.Said.ReplaceLineEndings(" / "));
        await ClickButton("court:close");
        _main.Tools.SelectSettler(thief.Id);
        var leaves = await StepTill(() => thief.Activity == SettlerActivity.Banished, ticksPerDay * 2);
        await StepTill(() => false, 40);
        Look(thief);
        await Frames(40);
        Check("the exile leaves the village", leaves && hud.InfoText.Contains("назавжди"), hud.InfoText.ReplaceLineEndings(" / "));
        await Shot("111_exile");
        var gone = await StepTill(() => world.GetSettler(thief.Id) is null, ticksPerDay * 2);
        await Frames(5);
        Check("and is gone for ever", gone && world.Law.Exiles.Any(x => x.Id == thief.Id.Value) && view.GetSettlerView(thief.Id) is null, $"{world.Law.Exiles.Count}");
        await CancelTool();
    }
}
