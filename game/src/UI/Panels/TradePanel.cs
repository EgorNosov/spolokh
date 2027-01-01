using System.Text;
using Godot;
using Settlement.Core.Defs;
using Settlement.Presentation.Interface;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Trade;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>Trade: caravans, prices and the standing order for each resource.</summary>
public sealed partial class TradePanel : SidePanel
{
    private const int AmountStep = 10;

    private Label _body = null!, _drover = null!;
    private Control _droverRow = null!;
    private int _index, _offer;

    public Label Body => _body;
    /// <summary>Resource the order buttons act on.</summary>
    public string? Resource => Goods().ElementAtOrDefault(_index)?.Id;

    protected override string Title => "Торгівля";

    protected override void Fill(VBoxContainer column)
    {
        // The wandering herder (С5): one of his animals at a time.
        _drover = AddBody(column, wrap: true);
        var droverRow = AddRow(column);
        _droverRow = droverRow;
        AddButton(droverRow, "drover_prev", "<", () => { _offer--; Refresh(); });
        AddButton(droverRow, "drover_next", ">", () => { _offer++; Refresh(); });
        AddButton(droverRow, "drover_coins", "", () => Buy(w => w.Defs.Trade.Currency));
        AddButton(droverRow, "drover_barter", "", () => Buy(w => w.Defs.Livestock.Drover.Barter));
        _body = AddBody(column, wrap: true);
        var tradeRow = AddRow(column);
        AddButton(tradeRow, "trade_prev", "<", () => { _index = (_index + Goods().Count - 1) % Goods().Count; Refresh(); });
        AddButton(tradeRow, "trade_next", ">", () => { _index = (_index + 1) % Goods().Count; Refresh(); });
        AddButton(tradeRow, "trade_sell", "Продавати", () => Order(TradeMode.Sell, 0));
        AddButton(tradeRow, "trade_buy", "Купувати", () => Order(TradeMode.Buy, 0));
        AddButton(tradeRow, "trade_none", "Не торгувати", () => Order(TradeMode.None, 0));
        var tradeRow2 = AddRow(column);
        AddButton(tradeRow2, "trade_amount_down", "Межа −", () => Order(null, -AmountStep));
        AddButton(tradeRow2, "trade_amount_up", "Межа +", () => Order(null, AmountStep));
    }

    public override void Bind() => _index = _offer = 0;

    /// <summary>The animal of the wandering herder the buttons act on.</summary>
    public AnimalOffer? Offer => World.Livestock.Drover is { Phase: DroverPhase.Staying, Offers: { Count: > 0 } offers } ? offers[(_offer % offers.Count + offers.Count) % offers.Count] : null;

    private void Buy(Func<GameWorld, string> with)
    {
        if (Offer is { } offer) { Sim.Enqueue(new BuyAnimalCommand(offer.Animal.Id, with(World))); RequestRefresh(); }
    }

    private void RefreshDrover()
    {
        var w = World;
        var now = Sim.GameSeconds / w.Defs.Calendar.SecondsPerDay;
        _droverRow.Visible = Offer is not null;
        _drover.Visible = w.Livestock.Drover is { Phase: not DroverPhase.Leaving };
        if (Offer is not { } offer) { _drover.Text = "Мандрівний пастух жене худобу на продаж, скоро буде тут."; return; }
        var a = offer.Animal;
        var (def, pen) = (HerdRules.Def(w, a), HerdRules.PlaceFor(w, HerdRules.Def(w, a), a.Position) is not null);
        _drover.Text = $"Мандрівний пастух продає худобу, ще ≈{Math.Max(0, w.Livestock.Drover!.LeavesAt - now):0.#} дн.\n"
            + $"{LivestockText.Title(w, a, now)}, {LivestockText.Age(w, a, now)}: {LivestockText.Price(w, offer)}"
            + (a.Ox ? $"\nПривчений до ярма на {a.Trained * 100:0}%" : "")
            + (def.Yard > 0 ? $"\nЖивиме біля хати на рештках (на хату до {def.Yard})" : "")
            + (pen ? "" : def.Yard > 0 ? "\nНемає місця: потрібна хата з вільним двором." : "\nНемає місця: потрібен загін для худоби (з вільним місцем).");
        foreach (var (key, resource) in new[] { ("drover_coins", w.Defs.Trade.Currency), ("drover_barter", w.Defs.Livestock.Drover.Barter) })
        {
            Buttons[key].Text = $"Купити: {w.Defs.Resource(resource).Name} {HerdRules.PriceIn(w, offer, resource)}";
            Buttons[key].Disabled = HerdRules.CanBuy(w, offer, resource) != PlacementError.None;
        }
    }

    private List<ResourceDef> Goods() => Defs.Resources.Where(r => r.Price > 0).ToList();

    /// <summary>Sets the order of the selected resource: a new mode and/or a changed amount.</summary>
    private void Order(TradeMode? mode, int amountDelta)
    {
        if (Resource is not { } res) return;
        var w = World;
        var current = w.TradeOrders.GetValueOrDefault(res);
        var newMode = mode ?? current?.Mode ?? TradeMode.None;
        if (newMode == TradeMode.None) { Sim.Enqueue(new SetTradeOrderCommand(res, TradeMode.None, 0)); return; }
        // A new order starts at today's stock: sell what comes on top of it, or buy a bit more.
        var amount = current is not null && mode is null ? current.Amount : current?.Amount ?? w.StockTotal(res);
        if (current is null && newMode == TradeMode.Buy) amount += AmountStep;
        Sim.Enqueue(new SetTradeOrderCommand(res, newMode, Math.Max(0, amount + amountDelta)));
    }

    public override void Refresh()
    {
        RefreshDrover();
        var w = World;
        var trade = w.Defs.Trade;
        var currency = w.Defs.Resource(trade.Currency).Name;
        var text = new StringBuilder();
        var post = w.Buildings.Any(b => w.Defs.Building(b.DefId).TradePost && w.IsComplete(b.Id));
        if (!post) text.AppendLine("Немає торгового пункту (потрібна технологія «Торгівля»).");
        else if (w.Caravans.Count > 0)
            text.AppendLine(w.Caravans[0].Phase switch
            {
                CaravanPhase.Arriving => "Караван іде до торгового пункту.",
                CaravanPhase.Trading => "Караван торгує на пункті.",
                _ => "Караван відходить.",
            });
        else if (w.Diplomacy.Journeys.FirstOrDefault(j => j.Kind == Settlement.Simulation.Diplomacy.PartyKind.Caravan) is { } coming)
            text.AppendLine($"Наступна каравана: {Names.Faction(w, coming.Faction)}, ≈{Math.Max(0, coming.ArrivesDay - w.Day)} дн.");
        else
        {
            var next = Math.Max(0, w.LastCaravanDay + trade.IntervalDays - w.Day);
            text.AppendLine(trade.Seasons.Contains(w.Season.Id)
                ? $"Наступна каравана: ≈{next:0} дн."
                : $"Каравани не ходять у таку пору ({w.Season.Name.ToLowerInvariant()}).");
        }
        text.AppendLine($"{currency}: {w.StockTotal(trade.Currency)}");
        if (w.LastTrade is { } last)
        {
            string List(IReadOnlyDictionary<string, int> goods) =>
                goods.Count == 0 ? "нічого" : string.Join(", ", goods.Select(kv => $"{w.Defs.Resource(kv.Key).Name} {kv.Value}"));
            text.AppendLine($"Остання каравана: продано {List(last.Sold)} (+{last.CoinsEarned}), куплено {List(last.Bought)} (−{last.CoinsSpent})");
        }
        if (FameRules.PriceFactor(w, null) is > 1.005 and var risk) text.AppendLine($"Через лиху славу купці беруть у середньому на {(risk - 1) * 100:0}% дорожче.");
        text.AppendLine("Товар: наказ · ми продаємо / купуємо за");
        var goods = Goods();
        _index = Math.Clamp(_index, 0, goods.Count - 1);
        for (var i = 0; i < goods.Count; i++)
        {
            var r = goods[i];
            var order = w.TradeOrders.GetValueOrDefault(r.Id) switch
            {
                { Mode: TradeMode.Sell } o => $"продавати понад {o.Amount}",
                { Mode: TradeMode.Buy } o => $"купувати до {o.Amount}",
                _ => "—",
            };
            var sell = r.Price * w.Market.Sell(r.Id);
            var buy = r.Price * DiplomacyRules.Markup(w, null) * w.Market.Buy(r.Id);
            text.AppendLine($"{(i == _index ? ">" : "  ")} {r.Name} ({w.StockTotal(r.Id)}): {order} · {sell:0.0} / {buy:0.0}");
        }
        _body.Text = text.Tidy();
    }
}
