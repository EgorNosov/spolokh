using System.Linq;
using System.Threading.Tasks;
using Godot;
using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Game.UI;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.Debug;

/// <summary>Leaders of squads (stage "New troops", Д1): who leads, armour made to order, the gathering before a march, charms (--leaders: this alone).</summary>
public partial class AutoTest
{
    private async Task CheckLeaders()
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
        foreach (var id in new[] { "storehouse", "house", "house", "barracks" }) await PlaceNear(id, start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        var barracks = world.Buildings.First(b => b.DefId == "barracks");
        Send(new AddResourceCommand("weapons", 5));
        for (var i = 0; i < 5; i++) Send(new TrainSoldierCommand(barracks.Id, "infantry"));
        await Step(3);
        if (world.Squads.Values.FirstOrDefault() is not { Members.Count: 5 } squad) { Fail("a squad with a leader", $"{world.Squads.Count}"); return; }
        var soldiers = squad.Members.Select(world.GetSettler).OfType<Settler>().ToList();
        if (!hud.CreativePanel.Visible) await ClickButton("creative");
        await ClickButton("cr:research_all");
        await Step(2);
        await ClickButton("creative");

        // ---- Who leads ----
        await ClickButton("military");
        await Frames(20);
        var first = MoraleRules.Commander(world, squad)!;
        Check("the army panel names the leader", hud.MilitaryBody.Text.Contains("Командир: " + first.Name) && hud.MilitaryBody.Text.Contains("найдосвідченіший"), hud.MilitaryBody.Text);
        Check("his armour waits for a workshop", hud.Buttons["leader_armour"].Disabled && hud.Buttons["leader_armour"].TooltipText.Contains("Спершу поставте"), hud.Buttons["leader_armour"].TooltipText);
        await ClickButton("leader_next");
        await Step(2);
        await Frames(20);
        var chosen = MoraleRules.Commander(world, squad)!;
        Check("the player puts another in command", chosen.Id != first.Id && squad.Leader == chosen.Id.Value && hud.MilitaryBody.Text.Contains("ваш вибір"), hud.MilitaryBody.Text);
        Check("he wears a crest", _main.WorldView.GetSettlerView(chosen.Id) is { Leads: 1 } && _main.WorldView.GetSettlerView(first.Id) is { Leads: 0 });

        // ---- His armour ----
        await PlaceNear("armorer", start);
        Send(new FinishAllConstructionCommand());
        await Step(3);
        foreach (var (res, n) in LeaderRules.Settings(world).Armour.Cost) Send(new AddResourceCommand(res, n + 2));
        await Step(3);
        await Frames(20);
        await ClickButton("leader_armour");
        await Step(3);
        await Frames(20);
        Check("the armour is ordered", squad.Orders.Count == 1 && hud.MilitaryBody.Text.Contains("обладунок замовлено") && hud.Buttons["leader_armour"].Text.Contains("Скасувати"), hud.MilitaryBody.Text);
        await Shot("103_order");
        var forged = false;
        await StepUntil(() => { forged |= world.Settlers.Any(s => s.Activity == SettlerActivity.ForgingArmour); return LeaderRules.PieceOf(world, chosen) is not null; }, ticksPerDay * 3, 10);
        await Frames(20);
        Check("the smith makes it and the leader puts it on", forged && LeaderRules.PieceOf(world, chosen) is not null && hud.MilitaryBody.Text.Contains("у своєму обладунку"), hud.MilitaryBody.Text);
        Check("the leader is seen from afar", _main.WorldView.GetSettlerView(chosen.Id) is { Leads: 2 });
        await PlaceNear("weaponsmith", start);
        Send(new FinishAllConstructionCommand());
        foreach (var (res, n) in LeaderRules.Settings(world).Weapon.Cost) Send(new AddResourceCommand(res, n + 2));
        await Step(3);
        await Frames(20);
        await ClickButton("leader_weapon");
        await StepUntil(() => LeaderRules.PieceOf(chosen, LeaderRules.Settings(world).Weapon) is not null, ticksPerDay * 3, 10);
        await Frames(20);
        Check("a weapon is made for him too", hud.MilitaryBody.Text.Contains("зі своєю зброєю") && !hud.Buttons["leader_weapon"].Visible, hud.MilitaryBody.Text);
        await ClickButton("military");
        _main.Tools.ShowSettler(chosen.Id);
        await Frames(20);
        Check("his panel tells of the armour", hud.InfoText.Contains("обладунок командира 100%") && hud.InfoText.Contains("Обладунок командира: захист +3"), hud.InfoText.ReplaceLineEndings(" / "));
        await CancelTool();

        // ---- The army gathers and marches together ----
        const string foe = "chornogor";
        Send(new DeclareWarCommand(foe));
        Send(new SetTimeOfDayCommand(DayPhase.Day));
        await Step(2);
        var family = world.Settlers.Where(s => !s.IsSoldier).ToList();
        for (var i = 0; i < family.Count; i++) if (i < soldiers.Count) (family[i].Spouse, soldiers[i].Spouse) = (soldiers[i].Id.Value, family[i].Id.Value);
        Send(new SendCampaignCommand(foe, world.Diplomacy.Get(foe)!.Towns.First(t => !t.Capital).Name, [.. soldiers.Select(s => s.Id.Value)], 0, CampaignAim.Spare, []));
        await Step(2);
        if (world.Diplomacy.Embassies.FirstOrDefault(e => e.Campaign) is not { Muster: { } muster } army) { Fail("the army gathers", "no place for it"); return; }
        if (hud.MilitaryPanel.Visible) await ClickButton("military");
        cam.Zoom = new Vector2(5, 5);
        cam.CenterOn(Units.ToScreen(muster));
        int InRanks() => soldiers.Count(s => s.CurrentStep is { Kind: StepKind.SeeOff, Activity: SettlerActivity.Mustering });
        int Families() => world.Settlers.Count(s => s.CurrentStep is { Kind: StepKind.SeeOff, Activity: SettlerActivity.SeeingOff });
        var gathered = await StepUntil(() => InRanks() == soldiers.Count && Families() >= 2 || army.Marched, ticksPerDay, 5);
        await Frames(20);
        Check("the soldiers stand in ranks by the barracks, their families before them", gathered && !army.Marched, $"{InRanks()} in ranks, {Families()} of the families");
        await Shot("103_ranks");
        cam.Zoom = new Vector2(12, 12);
        cam.CenterOn(Units.ToScreen(chosen.Position));
        await Frames(120); // the near figure is painted over some frames
        await Shot("103_leader");
        cam.Zoom = new Vector2(3, 3);
        var blown = _main.Sound.Started.GetValueOrDefault("horn");
        var speaks = await StepUntil(() => chosen.Activity == SettlerActivity.SpeakingToRanks && chosen.StepStarted || army.Marched, ticksPerDay, 1);
        await Frames(20);
        Check("the leader speaks to the ranks", speaks && !army.Marched && View.PeopleSprites.Look.AnimationNames[_main.WorldView.GetSettlerView(chosen.Id)!.Action.Anim] == "speak", $"{chosen.Activity}");
        cam.Zoom = new Vector2(8, 8);
        cam.CenterOn(Units.ToScreen(muster));
        await Frames(120);
        await Shot("103_speech");
        cam.Zoom = new Vector2(3, 3);
        var day = world.Defs.Calendar.SecondsPerDay;
        await StepUntil(() => army.Marched || army.SpeechEnds > 0 && _main.Sim.GameSeconds / day > army.SpeechEnds - 0.5 / day, ticksPerDay, 1);
        var early = army.Marched;
        _main.Sim.Clock.Resume(); // the world is silent while paused
        await RealTime(() => army.Marched && _main.Sound.Started.GetValueOrDefault("horn") > blown, 30);
        _main.Sim.Clock.Pause();
        Check("the horn sounds as they set out", army.Heartened && _main.Sound.Started.GetValueOrDefault("horn") > blown, $"{_main.Sound.Started.GetValueOrDefault("horn") - blown}, marched {army.Marched} (early {early}), heartened {army.Heartened}");
        Check("the families give charms for the road", soldiers.Any(s => s.Charm is not null), $"{soldiers.Count(s => s.Charm is not null)}");
        await Step(60);
        var here = soldiers.Where(s => world.GetSettler(s.Id) is not null).ToList();
        var spread = here.Count == 0 ? 0 : here.Max(a => here.Max(b => a.Position.DistanceTo(b.Position)));
        Check("they march together", army.Marched && here.Count > 0 && spread < 16, $"{here.Count} soldiers over {spread:0.#} m");
        cam.CenterOn(Units.ToScreen(here.Count > 0 ? here[0].Position : muster));
        await Frames(20);
        await Shot("103_march");
    }
}
