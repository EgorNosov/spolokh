using Settlement.Core.Defs;
using System.Text;
using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>The army: squads, their orders and the levy.</summary>
public sealed partial class MilitaryPanel : SidePanel
{
    private Label _body = null!;
    private BarList _bars = null!;
    private int _squadIndex;

    public Label Body => _body;
    /// <summary>Squad the order buttons act on.</summary>
    public Squad? Selected => World.Squads.Values.ElementAtOrDefault(_squadIndex);

    protected override string Title => "Військо";

    protected override void Fill(VBoxContainer column)
    {
        _body = AddBody(column, wrap: true);
        _bars = new BarList(Shell.Art);
        column.AddChild(_bars);
        var squadRow = AddRow(column);
        AddButton(squadRow, "squad_prev", "<", () => { StepSquad(-1); Refresh(); });
        AddButton(squadRow, "squad_next", ">", () => { StepSquad(1); Refresh(); });
        AddButton(squadRow, "order_move", "Рух", () => Give(OrderKind.Move));
        AddButton(squadRow, "order_guard", "Охорона", () => Give(OrderKind.Guard));
        AddButton(squadRow, "order_attack", "Атака", () => Give(OrderKind.Attack));
        var squadRow2 = AddRow(column);
        AddButton(squadRow2, "order_hold", "Утримувати", () => Give(OrderKind.Hold));
        AddButton(squadRow2, "order_retreat", "Відступ", () => Give(OrderKind.Retreat));
        AddButton(squadRow2, "order_garrison", "У вежу", () => Give(OrderKind.Garrison));
        AddButton(squadRow2, "order_none", "Скасувати наказ", () => Give(OrderKind.None));
        var leaderRow = AddRow(column);
        AddButton(leaderRow, "leader_prev", "<", () => Appoint(-1), "Командиром стане попередній у загоні");
        AddButton(leaderRow, "leader_next", "Інший командир >", () => Appoint(1), "Командиром стане наступний у загоні.\nПоруч із командиром інші бояться менше, а його смерть лякає весь загін");
        AddButton(leaderRow, "leader_auto", "Хай вирішують самі", () => { if (Selected is { } squad) Sim.Enqueue(new AppointLeaderCommand(squad.Id, null)); RequestRefresh(); }, "Загін вестиме найдосвідченіший");
        AddButton(AddRow(column), "leader_armour", "", () => Order(LeaderRules.Settings(World).Armour));
        AddButton(AddRow(column), "leader_weapon", "", () => Order(LeaderRules.Settings(World).Weapon));
        AddButton(AddRow(column), "banner", "Зробити прапор", () => { if (Selected is { } squad) Sim.Enqueue(new RaiseBannerCommand(squad.Id)); RequestRefresh(); });
        AddButton(AddRow(column), "spoils", "", () => { Sim.Enqueue(new ShareSpoilsCommand(!World.SharesSpoils)); RequestRefresh(); });
        FillWarlord(column);
        FillCaptives(column);
        var levyRow = AddRow(column);
        AddButton(levyRow, "levy_arm", "До зброї! (списи всім)", () => { Sim.Enqueue(new CallToArmsCommand(true)); RequestRefresh(); });
        AddButton(levyRow, "levy_disarm", "Відбій", () => { Sim.Enqueue(new CallToArmsCommand(false)); RequestRefresh(); });
    }

    private void Order(LeaderPiece piece)
    {
        if (Selected is { } squad) Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, piece.Gear, !squad.Orders.Contains(piece.Gear)));
        RequestRefresh();
    }

    private void Appoint(int step)
    {
        if (Selected is { } squad && LeaderText.Next(World, squad, step) is { } id) Sim.Enqueue(new AppointLeaderCommand(squad.Id, id));
        RequestRefresh();
    }

    private void RefreshLeader()
    {
        var w = World;
        var squad = Selected;
        var shown = squad is { Levy: false, Members.Count: > 1 };
        foreach (var key in new[] { "leader_prev", "leader_next", "leader_auto" }) Buttons[key].Visible = shown;
        if (shown)
        {
            var may = LeaderRules.MayAppoint(w, squad!);
            Buttons["leader_prev"].Disabled = Buttons["leader_next"].Disabled = !may;
            Buttons["leader_auto"].Disabled = !may || squad!.Leader is null;
        }
        foreach (var (key, piece) in new[] { ("leader_armour", LeaderRules.Settings(w).Armour), ("leader_weapon", LeaderRules.Settings(w).Weapon) })
        {
            var order = Buttons[key];
            order.Visible = piece.Enabled && squad is { Levy: false, Members.Count: > 0 } && LeaderRules.Wearer(w, squad, piece) is null;
            if (!order.Visible) continue;
            order.Text = LeaderText.Order(w, squad!, piece);
            order.Disabled = !squad!.Orders.Contains(piece.Gear) && LeaderRules.Refuses(w, squad, piece) != PlacementError.None;
            order.TooltipText = LeaderText.Piece(w, squad, piece);
        }
    }

    private Label _lordText = null!;

    public Label WarlordBody => _lordText;

    /// <summary>The one over the whole army: chosen here, and what is made for them (Д4).</summary>
    private void FillWarlord(VBoxContainer column)
    {
        _lordText = AddBody(column, wrap: true);
        for (var i = 0; i < WarlordSettings.MostBids; i++)
        {
            var n = i;
            AddButton(AddRow(column), $"warlord_{i}", "", () => { if (World.WarlordBids.ElementAtOrDefault(n) is { } bid) Sim.Enqueue(new ChooseWarlordCommand(bid.Settler)); RequestRefresh(); });
        }
        AddButton(AddRow(column), "warlord_armour", "", () => OrderFor(WarlordRules.Settings(World).Armour));
        AddButton(AddRow(column), "warlord_weapon", "", () => OrderFor(WarlordRules.Settings(World).Weapon));
    }

    /// <summary>The squad the warlord serves in: it takes the order.</summary>
    private Squad? LordsSquad => WarlordRules.Of(World)?.Soldier is { } q ? World.Squads.GetValueOrDefault(q.Squad) : null;

    private void OrderFor(LeaderPiece piece)
    {
        if (LordsSquad is { } squad) Sim.Enqueue(new OrderLeaderGearCommand(squad.Id, piece.Gear, !squad.Orders.Contains(piece.Gear)));
        RequestRefresh();
    }

    private void RefreshWarlord()
    {
        var w = World;
        var text = WarlordText.Of(w);
        _lordText.Visible = text.Length > 0;
        _lordText.Text = text;
        for (var i = 0; i < WarlordSettings.MostBids; i++)
        {
            var button = Buttons[$"warlord_{i}"];
            button.Visible = w.WarlordBids.ElementAtOrDefault(i) is not null;
            if (w.WarlordBids.ElementAtOrDefault(i) is not { } bid) continue;
            (button.Text, button.TooltipText) = (WarlordText.Bid(w, bid), WarlordText.About(w, bid));
            button.Disabled = !WarlordRules.MayChoose(w, bid.Settler);
        }
        var squad = LordsSquad;
        foreach (var (key, piece) in new[] { ("warlord_armour", WarlordRules.Settings(w).Armour), ("warlord_weapon", WarlordRules.Settings(w).Weapon) })
        {
            var order = Buttons[key];
            order.Visible = piece.Enabled && squad is not null && LeaderRules.Wearer(w, squad, piece) is null;
            if (!order.Visible) continue;
            order.Text = LeaderText.Order(w, squad!, piece);
            order.Disabled = !squad!.Orders.Contains(piece.Gear) && LeaderRules.Refuses(w, squad, piece) != PlacementError.None;
            order.TooltipText = WarlordText.Piece(w, squad, piece);
        }
    }

    private Label _captiveText = null!;
    private Container _captiveRow = null!, _captiveDo = null!;
    private int _captiveIndex;

    public Label CaptiveBody => _captiveText;
    /// <summary>Captive the buttons act on.</summary>
    public Captive? Captive => World.Captives.ElementAtOrDefault(_captiveIndex);

    /// <summary>Those who yielded and what may be done with each (stage С7, К3).</summary>
    private void FillCaptives(VBoxContainer column)
    {
        _captiveText = AddBody(column, wrap: true);
        _captiveRow = AddRow(column);
        AddButton(_captiveRow, "captive_prev", "<", () => { StepCaptive(-1); Refresh(); });
        AddButton(_captiveRow, "captive_next", ">", () => { StepCaptive(1); Refresh(); });
        AddButton(_captiveRow, "captive_free", "Відпустити", () => Decide(CaptiveChoice.Free), "Сусіди добре про це говоритимуть, а його фракція стане прихильнішою");
        AddButton(_captiveRow, "captive_ransom", "Викуп", () => Decide(CaptiveChoice.Ransom));
        _captiveDo = AddRow(column);
        AddButton(_captiveDo, "captive_labour", "Важка робота", () => Decide(Captive?.Labour == true ? CaptiveChoice.Rest : CaptiveChoice.Labour));
        for (var i = 0; i < MostCrafts; i++)
        {
            var n = i;
            AddButton(AddRow(column), $"craft_{i}", "", () => Work(n));
        }
        AddButton(_captiveDo, "captive_accept", "Прийняти до села", () => Decide(CaptiveChoice.Accept), "Він просить лишитися: стане звичайним мешканцем");
    }

    /// <summary>How many things made of trophies are offered at once.</summary>
    private const int MostCrafts = 6;

    /// <summary>A trophy goes to a workshop, or back on the wall (Д5).</summary>
    private void Work(int n)
    {
        if (CraftRules.Offers(World).ElementAtOrDefault(n) is { } craft) Sim.Enqueue(new OrderCraftCommand(craft.Id, !CraftRules.IsOrdered(World, craft)));
        RequestRefresh();
    }

    /// <summary>Scrolls down to them.</summary>
    public void ShowCaptives()
    {
        Refresh();
        Callable.From(() => Scroll!.EnsureControlVisible(_captiveDo)).CallDeferred();
    }

    private void StepCaptive(int delta)
    {
        var n = World.Captives.Count;
        _captiveIndex = n == 0 ? 0 : ((_captiveIndex + delta) % n + n) % n;
    }

    private void Decide(CaptiveChoice choice)
    {
        if (Captive is { } x) Sim.Enqueue(new CaptiveCommand(x.Id, choice));
        RequestRefresh();
    }

    private void RefreshCaptives()
    {
        var w = World;
        _captiveIndex = Math.Clamp(_captiveIndex, 0, Math.Max(0, w.Captives.Count - 1));
        var lines = new List<string>();
        if (w.Captives.Count > 0) lines.Add($"Полонених: {w.Captives.Count}");
        lines.AddRange(w.Captives.Select((x, i) => $"{(i == _captiveIndex ? ">" : "  ")} {CaptiveText.Who(w, x)}: {CaptiveText.State(w, x)}"));
        if (CaptiveText.Trophies(w) is { Length: > 0 } trophies) lines.Add(trophies);
        if (WarlordText.Heads(w) is { Length: > 0 } heads) lines.Add(heads);
        if (CraftText.Relics(w) is { Length: > 0 } relics) lines.Add(relics);
        var offers = CraftRules.Offers(w).ToList();
        for (var i = 0; i < MostCrafts; i++)
        {
            var button = Buttons[$"craft_{i}"];
            button.Visible = button.GetParent<Control>().Visible = i < offers.Count; // an empty row would leave a gap
            if (i >= offers.Count) continue;
            (button.Text, button.TooltipText) = (CraftText.Order(w, offers[i]), CraftText.About(w, offers[i]));
            button.Disabled = !CraftRules.IsOrdered(w, offers[i]) && CraftRules.Refuses(w, offers[i]) != PlacementError.None;
        }
        _captiveText.Visible = lines.Count > 0;
        _captiveText.Text = string.Join("\n", lines);
        _captiveRow.Visible = _captiveDo.Visible = Captive is not null;
        if (Captive is not { } one) return;
        var held = one.State == CaptiveState.Held;
        Buttons["captive_free"].Disabled = one.State is CaptiveState.Leaving or CaptiveState.Fleeing;
        Buttons["captive_ransom"].Disabled = !CaptiveRules.MayRansom(w, one);
        Buttons["captive_ransom"].Text = $"Викуп ({CaptiveRules.Ransom(w, one)} монет)";
        Buttons["captive_ransom"].TooltipText = CaptiveRules.Of(w, one) is null ? "Платити за нього нікому" : one.Refused ? "Його фракція вже відмовила" : "Гінець спитає його фракцію. Якщо в неї є монети, вона заплатить";
        Buttons["captive_labour"].Disabled = !held;
        Buttons["captive_labour"].Text = one.Labour ? "Зняти з роботи" : "Важка робота";
        Buttons["captive_labour"].TooltipText = "Удень б'є камінь біля острогу.\nСусіди цього не люблять, утекти йому легше, а просити лишитися він уже не стане";
        Buttons["captive_accept"].Visible = one.Asks;
    }

    public override void Bind() => _squadIndex = _captiveIndex = 0;

    /// <summary>Makes a squad the one the order buttons act on.</summary>
    public void Select(int squad) => _squadIndex = Math.Max(0, World.Squads.Keys.ToList().IndexOf(squad));

    private void StepSquad(int delta)
    {
        var n = World.Squads.Count;
        _squadIndex = n == 0 ? 0 : ((_squadIndex + delta) % n + n) % n;
    }

    private void Give(OrderKind kind)
    {
        if (Selected is not { } squad) { Shell.ShowMessage("Немає загонів — навчіть солдатів у казармі"); return; }
        if (kind is OrderKind.Move or OrderKind.Guard or OrderKind.Attack or OrderKind.Garrison) Tools.BeginSquadOrder(squad.Id, kind);
        else Sim.Enqueue(new SquadOrderCommand(squad.Id, kind));
        RequestRefresh();
    }

    public override void Refresh()
    {
        var w = World;
        var text = new StringBuilder();
        var barracks = w.Buildings.Count(b => w.Defs.Building(b.DefId).Barracks is not null && w.IsComplete(b.Id));
        var soldiers = w.Settlers.Count(s => s.IsSoldier);
        text.AppendLine($"Казарм: {barracks}, солдатів: {soldiers} з {w.SettlerCount} мешканців");
        if (w.Squads.Count == 0) text.AppendLine("Загонів немає. Виберіть збудовану казарму, щоб навчити солдатів.");
        _squadIndex = Math.Clamp(_squadIndex, 0, Math.Max(0, w.Squads.Count - 1));
        var i = 0;
        foreach (var squad in w.Squads.Values)
        {
            var members = squad.Members.Select(w.GetSettler).OfType<Settler>().ToList();
            var units = string.Join(", ", members.GroupBy(m => m.Soldier!.Unit).Select(g => $"{w.Defs.Unit(g.Key).Name} ×{g.Count()}"));
            var hp = members.Count == 0 ? 0 : members.Average(m => m.Health);
            text.AppendLine($"{(i == _squadIndex ? ">" : "  ")} {squad.Name}: {units}; здоров'я {hp * 100:0}%{MoraleText.Of(w, squad)}{GearText.Of(w, squad)}; наказ: {Units.Describe(squad.Order.Kind)}{WatchText.Of(w, squad)}");
            i++;
        }
        RefreshLeader();
        RefreshWarlord();
        if (Selected is { } selected)
        {
            if (LeaderText.Of(w, selected) is { Length: > 0 } leads) text.AppendLine(leads);
            var fighting = selected.Members.Select(w.GetSettler).OfType<Settler>().Count(m => m.Activity == SettlerActivity.Fighting);
            if (fighting > 0) text.AppendLine($"У бою: {fighting}");
        }
        _bars.Show(Selected is { Members.Count: > 0 } led
            ? [InfoBar.Level("Здоров'я загону", led.Members.Select(w.GetSettler).OfType<Settler>().Select(m => m.Health).DefaultIfEmpty(0).Average()),
               .. MoraleRules.Enabled(w) ? new[] { InfoBar.Level("Дух загону", MoraleRules.SpiritOf(w, led)) } : [],
               .. GearRules.Condition(w, led) is { } good ? new[] { InfoBar.Level("Спорядження загону", good) } : []]
            : []);
        if (WarText.Army(w) is { Length: > 0 } war) text.AppendLine(war);
        Buttons["spoils"].Visible = soldiers > 0;
        Buttons["spoils"].TooltipText = $"З походу військо приносить монети. Якщо ділити, {w.Defs.Military.Spoils.Share * 100:0}% дістається тим, хто ходив:\nборг їм забуто, кілька днів вони веселіші й менше бояться";
        Buttons["spoils"].Text = w.SharesSpoils ? "Здобич: ділити з військом" : "Здобич: усе до комори";
        if (GearText.Chest(w) is { Length: > 0 } chest) text.AppendLine(chest);
        if (w.FieldGear.Count > 0) text.AppendLine($"На полі бою лежить речей: {w.FieldGear.Count}. Їх зберуть вільні люди, коли поруч не буде ворогів");
        var banner = Buttons["banner"];
        banner.Visible = Selected is { Banner: false, Levy: false } && BannerRules.Settings(w).Enabled;
        banner.Disabled = Selected is not { } bare || !BannerRules.CanMake(w, bare);
        banner.TooltipText = $"Потрібно: {string.Join(", ", BannerRules.Settings(w).Cost.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"))}\nХто бачить прапор, той б'ється краще й менше боїться.\nЯкщо прапор втратять у бою, весь загін занепаде духом.";
        text.AppendLine("Накази: Рух/Охорона — клацніть місце; Атака — ворога; У вежу — вежу.");
        var levyUnit = w.Defs.Military.LevyUnit;
        if (levyUnit.Length > 0)
        {
            var levies = w.Settlers.Count(s => s.Soldier?.Unit == levyUnit);
            var gear = string.Join(", ", w.Defs.Unit(levyUnit).Equipment.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()}: {w.StockTotal(kv.Key)}"));
            text.AppendLine($"Ополчення: {levies} (на складах {gear}). «До зброї!» — у біді озброїти всіх, «Відбій» — повернути до роботи.");
            Buttons["levy_disarm"].Disabled = levies == 0;
        }
        _body.Text = text.Tidy();
        RefreshCaptives();
        foreach (var key in new[] { "order_move", "order_guard", "order_attack", "order_hold", "order_retreat", "order_garrison", "order_none" })
            Buttons[key].Disabled = w.Squads.Count == 0;
    }
}
