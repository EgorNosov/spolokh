using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the player is told of wells, their water and the bathhouse (stage С6).</summary>
public static class WaterText
{
    /// <summary>"Криниця Остапа" for a well whose digger is known; null for everything else.</summary>
    public static string? Title(GameWorld w, BuildingId id) =>
        w.GetState(id)?.DugBy is not null && WaterRules.NameOf(w, id) is var name ? char.ToUpperInvariant(name[0]) + name[1..] : null;

    /// <summary>The panel of a well.</summary>
    public static string Of(GameWorld w, BuildingId well)
    {
        var taints = WaterRules.Taints(w, well);
        var silt = WaterRules.Silt(w, well);
        var muddy = silt >= w.Defs.Threats.Sickness.Silt.Clean;
        if (taints.Count == 0 && !muddy) return "Вода: чиста";
        var near = string.Join(", ", taints.Select(t => $"{Lower(w, t.By)} ({t.Gap:0} м)"));
        if (!muddy && WaterRules.DaysOfGrace(w) is > 0 and var left) return $"Вода: поки чиста, але зіпсується (ще {left} дн.). Поруч {near}. Від брудної води хворіють на кривавку.";
        return $"Вода: брудна на {WaterRules.Dirt(w, well) * 100:0}%." + (taints.Count > 0 ? $" Поруч {near}." : "")
            + (muddy ? $" Мулу {silt * 100:0}%: люди самі його вичистять." : "") + " Від брудної води хворіють на кривавку.";
    }

    /// <summary>Under a building about to be placed: whether water would be spoiled, or whether a bathhouse has any. Empty for the rest.</summary>
    public static string Placement(GameWorld w, BuildingDef def, OrientedRect plot, BuildingId? moved = null)
    {
        if (def.Bath is { } bath)
            return WaterRules.WellFor(w, bath, plot) is not { } well ? $"Немає колодязя в межах {bath.WellReach:0} м: лазня не працюватиме"
                : WaterRules.IsFoul(w, well) ? "Вода поруч брудна: у такій не миються" : "Вода для лазні є";
        var reach = w.Defs.Threats.Sickness.WaterReach;
        if (reach <= 0 || !def.WaterSource && !WaterRules.Spoils(def)) return "";
        var clashes = WaterRules.Clashes(w, def, plot, moved);
        if (clashes.Count == 0) return def.WaterSource ? "Вода буде чиста" : "Колодязям не зашкодить";
        var near = string.Join(", ", clashes.Take(2).Select(x => $"{Lower(w, x.Other)} ({x.Gap:0} м)"));
        return (def.WaterSource ? $"Воду зіпсує {near}" : $"Зіпсує воду: {near}") + $"\nТреба далі ніж {reach:0} м";
    }

    /// <summary>Radius of the ring shown around the place, metres from its middle; 0 = none.</summary>
    public static double Ring(GameWorld w, BuildingDef def) =>
        def.Bath is { } bath ? bath.WellReach + Half(def) : def.WaterSource || WaterRules.Spoils(def) ? w.Defs.Threats.Sickness.WaterReach + Half(def) : 0;

    /// <summary>The panel of a bathhouse.</summary>
    public static string Bath(GameWorld w, Building b, long tick)
    {
        var bath = w.Defs.Building(b.DefId).Bath!;
        var clean = w.Settlers.Count(s => s.CleanUntil > w.Day);
        var now = WaterRules.WellFor(w, bath, b.Footprint) is not { } well ? $"Не працює: немає колодязя в межах {bath.WellReach:0} м."
            : WaterRules.IsFoul(w, well) ? "Не працює: вода в колодязі брудна."
            : WaterRules.IsHot(w, b.Id, tick) ? "Натоплено, люди миються."
            : w.StockTotal(bath.Fuel) < bath.Wood + EveningRules.Settings(w).FuelKept * w.SettlerCount ? "Не топлять: дров ледве стане на хати."
            : "Топлять увечері, коли є кому митися.";
        return $"{now}\nЧистих людей: {clean} з {w.SettlerCount}. Вони хворіють рідше на {(1 - w.Defs.Threats.Sickness.Washed) * 100:0}% ще {bath.LastsDays:0} дн. після лазні.";
    }

    /// <summary>What a person says of the water and whether it has washed; empty when there is nothing to tell.</summary>
    public static string Of(GameWorld w, Settler s, double now)
    {
        var lines = new List<string>();
        if (s.DrankAt is { } well && now - s.DrankWhen < w.Defs.Threats.Sickness.WaterDays && WaterRules.IsFoul(w, well))
            lines.Add($"Каже: «Вода тхне, не хочу я її пити» ({WaterRules.NameOf(w, well)})");
        if (s.CleanUntil > w.Day) lines.Add($"Чистота: після лазні, хворіє рідше (ще ≈{Math.Max(1, Math.Round(s.CleanUntil - now)):0} дн.)");
        return string.Join("\n", lines);
    }

    private static double Half(BuildingDef def) => Math.Max(def.Width, def.Depth) / 2;
    private static string Lower(GameWorld w, Building b) => WaterRules.IsWell(w, b.Id) ? WaterRules.NameOf(w, b.Id) : w.Defs.Building(b.DefId).Name.ToLowerInvariant();
}
