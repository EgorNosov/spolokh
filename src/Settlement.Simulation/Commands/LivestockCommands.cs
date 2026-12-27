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
        offer.Animal.Pen = HerdRules.PenFor(w, HerdRules.Def(w, offer.Animal));
        offer.Animal.Path = null;
        w.Livestock.Animals[offer.Animal.Id] = offer.Animal;
        c.Events.Publish(new AnimalBought(offer.Animal.Id));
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
