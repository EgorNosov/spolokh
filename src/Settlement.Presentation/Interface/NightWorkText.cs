using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the panels say about the night shifts (realism stage С4).</summary>
public static class NightWorkText
{
    /// <summary>For the panel of a workshop; empty without a night shift.</summary>
    public static string Of(GameWorld w, BuildingId shop)
    {
        if (!NightWorkRules.IsOn(w, shop) || w.GetState(shop) is not { IsComplete: true } state) return "";
        var names = state.Workers.Select(w.GetSettler).OfType<Settler>().Where(s => s.NightShift).Select(s => s.Name).ToList();
        var (light, amount) = NightWorkRules.Light(w);
        var fuel = w.Defs.Resource(light).Name.ToLowerInvariant();
        return "Нічна зміна: " + (names.Count == 0 ? "людей ще не вистачає" : string.Join(", ", names)) + $". Світло: {fuel} {amount * NightWorkRules.LightsPerNight(w, w.Day * w.Defs.Calendar.SecondsPerDay):0} за ніч"
            + (NightWorkRules.MayBurn(w) ? "" : ". Зараз зайвих дров немає: бережуть на обігрів, уночі не працюють");
    }

    /// <summary>For the panel of a person.</summary>
    public static string Of(GameWorld w, Settler s) => NightWorkRules.Keeps(w, s) ? "Нічна зміна: увечері й уночі працює, удень спить" : "";

    /// <summary>How many work here of how many wanted, both shifts together.</summary>
    public static string Workers(GameWorld w, BuildingId id)
    {
        var state = w.GetState(id)!;
        var places = $"{state.Workers.Count}/{NightWorkRules.Places(w, id, state.WorkerLimit)} (місць {w.WorkersOf(id)}";
        return places + (NightWorkRules.IsOn(w, id) ? $" удень і {w.WorkersOf(id)} вночі)" : ")");
    }

    /// <summary>For the button that sets the shift up: what it gives and what it costs.</summary>
    public static string Hint(DefDatabase defs)
    {
        var rules = defs.Population.NightWork;
        return $"Ще стільки ж людей працюватиме вночі, а вдень спатиме. Палить {defs.Resource(rules.Fuel).Name.ToLowerInvariant()} на світло, працює на {(1 - rules.WorkSpeed) * 100:0} % повільніше, і від вогню може статися пожежа"
            + (rules.Candles.Resource.Length > 0 ? $". Зі свічками — на {(1 - rules.Candles.WorkSpeed) * 100:0} % повільніше, і пожежа рідша" : "");
    }
}
