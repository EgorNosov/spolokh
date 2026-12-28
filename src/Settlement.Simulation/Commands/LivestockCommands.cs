using Settlement.Simulation.Livestock;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Commands;

/// <summary>Buys an animal of the wandering herder for coins or grain; it walks to a pen with room.</summary>
public sealed record BuyAnimalCommand(int Animal, string Resource) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Livestock.Drover?.Offers.FirstOrDefault(o => o.Animal.Id == Animal) is not { } offer) { c.Reject(this, PlacementError.NotFound); return; }
        if (HerdRules.CanBuy(w, offer, Resource) is not PlacementError.None and var error) { c.Reject(this, error); return; }
        if (!DiplomacyGuard.Pay(c, this, Resource, HerdRules.PriceIn(w, offer, Resource)!.Value)) return;
        w.Livestock.Drover.Offers.Remove(offer);
        offer.Animal.Pen = HerdRules.PlaceFor(w, HerdRules.Def(w, offer.Animal), offer.Animal.Position);
        offer.Animal.Path = null;
        // He sells cows in milk.
        if (offer.Animal.Sex == Core.Defs.Sex.Female && HerdRules.IsAdult(w, offer.Animal, w.Day)) offer.Animal.MilkUntil = w.Day + w.Defs.Livestock.Milk.BoughtDays;
        w.Livestock.Animals[offer.Animal.Id] = offer.Animal;
        c.Events.Publish(new AnimalBought(offer.Animal.Id));
    }
}

/// <summary>How many heads of a kind a pen keeps: what is over that is slaughtered in autumn. Null = all of them.</summary>
public sealed record SetHerdKeepCommand(Buildings.BuildingId Pen, string Kind, int? Keep) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetState(Pen) is not { } state || w.Defs.Building(w.GetBuilding(Pen)!.DefId).Herding is null || w.Defs.Livestock.Herded.All(k => k.Id != Kind)) { c.Reject(this, PlacementError.NotFound); return; }
        if (Keep is { } n) state.Keep[Kind] = Math.Max(0, n);
        else state.Keep.Remove(Kind);
        c.Events.Publish(new BuildingSettingsChanged(Pen));
    }
}

/// <summary>A bull is broken to the yoke from now on; there is no way back.</summary>
public sealed record TrainOxCommand(int Animal) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Livestock.Animals.GetValueOrDefault(Animal) is not { } a) { c.Reject(this, PlacementError.NotFound); return; }
        if (!OxRules.CanTrain(w, a, w.Day)) { c.Reject(this, PlacementError.NotAvailable); return; }
        (a.Ox, a.Trained) = (true, 0);
        c.Events.Publish(new BuildingSettingsChanged(a.Pen!.Value));
    }
}

/// <summary>Creative mode: the wandering herder sets out now, whatever the season.</summary>
public sealed record CallDroverCommand : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (!CreativeGuard.Allowed(c, this)) return;
        if (c.World.Livestock.Drover is not null || c.World.Defs.Livestock.Drover.Offers.Count == 0) { c.Reject(this, PlacementError.NotAvailable); return; }
        c.World.Livestock.DroverCalled = true;
        CreativeGuard.Changed(c);
    }
}
