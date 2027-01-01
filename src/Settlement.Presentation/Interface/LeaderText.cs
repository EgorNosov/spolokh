using Settlement.Core.Defs;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>The leader of a squad and their armour in words (Д1).</summary>
public static class LeaderText
{
    /// <summary>Who leads, why, and in what.</summary>
    public static string Of(GameWorld w, Squad squad)
    {
        if (squad.Levy) return "";
        if (MoraleRules.Commander(w, squad) is not { } leader) return "";
        var rules = LeaderRules.Settings(w);
        var fights = MoraleRules.Experience(w, leader);
        return $"Командир: {ClanRules.KnownAs(w, leader)} ({(squad.Leader == leader.Id.Value ? "ваш вибір" : "найдосвідченіший")}{(fights > 0 ? $", досвід боїв {fights}" : "")})"
            + (LeaderRules.PieceOf(w, leader) is not null ? ", у своєму обладунку" : squad.Orders.Contains(rules.Armour.Gear) ? ", обладунок замовлено" : LeaderRules.Wearer(w, squad) is { } other ? $", обладунок поки носить {other.Name}" : "")
            + (LeaderRules.PieceOf(leader, rules.Weapon) is not null ? ", зі своєю зброєю" : squad.Orders.Contains(rules.Weapon.Gear) ? ", зброю замовлено" : "");
    }

    /// <summary>The next (or the one before) of a squad to lead after the present leader.</summary>
    public static int? Next(GameWorld w, Squad squad, int step)
    {
        var all = squad.Members.Where(id => w.GetSettler(id) is not null && w.Warlord?.Settler != id.Value).Select(id => id.Value).ToList();
        if (all.Count == 0) return null;
        var at = Math.Max(0, all.IndexOf(MoraleRules.Commander(w, squad)?.Id.Value ?? all[0]));
        return all[((at + step) % all.Count + all.Count) % all.Count];
    }

    /// <summary>The button that orders it or takes the order back.</summary>
    public static string Order(GameWorld w, Squad squad, LeaderPiece piece) =>
        $"{(squad.Orders.Contains(piece.Gear) ? "Скасувати" : "Замовити")}: {GearRules.NameOf(w, piece.Gear).ToLowerInvariant()}";

    /// <summary>What a leader's thing gives and costs, and why it cannot be ordered.</summary>
    public static string Piece(GameWorld w, Squad? squad, LeaderPiece piece)
    {
        if (!piece.Enabled || GearRules.Def(w, piece.Gear) is not { } def) return "";
        var shop = w.Defs.Building(piece.Building).Name;
        var why = !LeaderRules.HasShop(w, piece) ? $"\nСпершу поставте: {shop}"
            : squad is not null && MoraleRules.Commander(w, squad) is { } leader && !LeaderRules.Suits(w, leader, piece) ? "\nКомандир — ополченець: спершу навчіть його битися зброєю"
            : squad is not null && !squad.Orders.Contains(piece.Gear) && LeaderRules.Refuses(w, squad, piece) == PlacementError.NotEnoughResources ? "\nБракує матеріалу" : "";
        return $"{(def.Armour > 0 ? $"Захист +{def.Armour:0.#}, удар" : "Удар")} +{(def.Power - 1) * 100:0}%.{(def.Armour > 0 ? " Командира видно здалеку." : "")}\n" +
               $"Робить {shop.ToLowerInvariant()}: {string.Join(", ", piece.Cost.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"))}.\nЗміните командира — річ перейде до нового." + why;
    }
}
