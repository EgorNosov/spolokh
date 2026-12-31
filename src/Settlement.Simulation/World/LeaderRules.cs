using Settlement.Core.Defs;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The leader of a squad (Д1): chosen by the squad or by the player (<see cref="MoraleRules.Commander"/>), with armour and a weapon of their own, which
/// are made to order and go on to the next one. Numbers: military.json, "leader" and the gear it names.
/// </summary>
public static class LeaderRules
{
    public static LeaderSettings Settings(GameWorld w) => w.Defs.Military.Leader;

    public static LeaderPiece? Def(GameWorld w, string gear) => Settings(w).Pieces.FirstOrDefault(p => p.Gear == gear);

    /// <summary>The leader's armour somebody wears.</summary>
    public static GearPiece? PieceOf(GameWorld w, Settler s) => PieceOf(s, Settings(w).Armour);
    public static GearPiece? PieceOf(Settler s, LeaderPiece piece) => piece.Enabled ? s.Soldier?.Gear.Find(g => g.Item == piece.Gear) : null;

    /// <summary>Whoever of a squad has it, on a campaign too.</summary>
    public static Settler? Wearer(GameWorld w, Squad squad, LeaderPiece? piece = null) =>
        squad.Members.Select(id => w.GetSettler(id) ?? w.GetAway(id)).OfType<Settler>().FirstOrDefault(s => PieceOf(s, piece ?? Settings(w).Armour) is not null);

    /// <summary>A leader's weapon is of no use to who has none of their own to put aside for it.</summary>
    public static bool Suits(GameWorld w, Settler s, LeaderPiece piece) =>
        s.Soldier is { } q && (piece != Settings(w).Weapon || w.Defs.Unit(q.Unit).Equipment.Keys.Any(item => GearRules.Def(w, item) is { Strike: > 0 }));

    private static bool AtPeace(GameWorld w, Squad squad) =>
        !squad.Members.Select(w.GetSettler).OfType<Settler>().Any(s => MoraleRules.Foes(w, s.Position).Any());

    /// <summary>Nobody changes the leader in the middle of a fight; those called to arms have none for long.</summary>
    public static bool MayAppoint(GameWorld w, Squad squad) => !squad.Levy && squad.Members.Count > 1 && AtPeace(w, squad);

    /// <summary>Why it cannot be ordered now; None = it can.</summary>
    public static PlacementError Refuses(GameWorld w, Squad squad, LeaderPiece piece)
    {
        if (!piece.Enabled || squad.Levy || squad.Orders.Contains(piece.Gear) || squad.Members.Count == 0 || Wearer(w, squad, piece) is not null || !HasShop(w, piece)
            || MoraleRules.Commander(w, squad) is { } leader && !Suits(w, leader, piece)) return PlacementError.NotAvailable;
        return piece.Cost.All(kv => w.StockTotal(kv.Key) >= kv.Value) ? PlacementError.None : PlacementError.NotEnoughResources;
    }

    public static bool HasShop(GameWorld w, LeaderPiece piece) => w.Buildings.Any(b => b.DefId == piece.Building && w.IsComplete(b.Id));

    public static bool HasOrder(GameWorld w, string building) => Settings(w).Pieces.Any(p => p.Building == building && w.Squads.Values.Any(q => q.Orders.Contains(p.Gear)));

    /// <summary>The first order nobody works at yet.</summary>
    public static (Squad Squad, LeaderPiece Piece)? Next(GameWorld w, string building)
    {
        foreach (var piece in Settings(w).Pieces.Where(p => p.Building == building))
            foreach (var squad in w.Squads.Values)
                if (squad.Orders.Contains(piece.Gear) && !w.Settlers.Any(s => s.Plan.Any(p => p.Kind == StepKind.ForgeArmour && p.Amount == squad.Id && p.Resource == piece.Gear))) return (squad, piece);
        return null;
    }

    /// <summary>It is ready: it waits in the chest until the leader is home.</summary>
    internal static void Made(GameWorld w, Squad squad, LeaderPiece piece)
    {
        squad.Orders.Remove(piece.Gear);
        w.WornGear.Add(new GearPiece { Item = piece.Gear });
        HandOver(w, squad);
    }

    /// <summary>The leader's things go to who leads now: from the one who led before, or from the chest. Only at home and in peace.</summary>
    internal static void HandOver(GameWorld w, Squad squad)
    {
        if (squad.Leader is { } gone && !squad.Members.Contains(new SettlerId(gone))) squad.Leader = null;
        if (squad.Levy || MoraleRules.Commander(w, squad) is not { } leader || !GearRules.IsAtHome(leader)) return;
        foreach (var piece in Settings(w).Pieces)
            if (PieceOf(leader, piece) is null && Suits(w, leader, piece)) HandOver(w, squad, leader, piece);
    }

    private static void HandOver(GameWorld w, Squad squad, Settler leader, LeaderPiece piece)
    {
        if (Wearer(w, squad, piece) is { } before)
        {
            // Away with the army, or still at a post: it keeps the thing, and there is no second one for the same squad.
            if (w.GetSettler(before.Id) is null || !GearRules.IsAtHome(before) || !AtPeace(w, squad)) return;
            var worn = PieceOf(before, piece)!;
            before.Soldier!.Gear.Remove(worn);
            leader.Soldier!.Gear.Add(worn);
        }
        else if (w.WornGear.Where(g => g.Item == piece.Gear).MaxBy(g => g.Condition) is { } spare && AtPeace(w, squad))
        {
            w.WornGear.Remove(spare);
            leader.Soldier!.Gear.Add(spare);
        }
    }

    /// <summary>The leader fell far away, but the others hold the field: they carry the armour and the weapon home.</summary>
    internal static void BringHome(GameWorld w, Settler fallen)
    {
        foreach (var piece in Settings(w).Pieces)
        {
            if (PieceOf(fallen, piece) is not { } worn) continue;
            fallen.Soldier!.Gear.Remove(worn);
            if (worn.Condition * GearRules.Settings(w).Fallen is var left && left >= GearRules.Settings(w).ScrapBelow) w.WornGear.Add(worn with { Condition = left });
        }
    }
}

/// <summary>A charm for the road (Д1): the family gives it to a soldier who marches; whoever carries it is a little braver. Numbers: military.json, "charm".</summary>
public static class CharmRules
{
    public static CharmSettings Settings(GameWorld w) => w.Defs.Military.Charm;

    /// <summary>One of the family gives it to a soldier in the ranks beside them who has none; husband or wife first.</summary>
    internal static Settler? Give(GameWorld w, Settler from, Embassy army)
    {
        if (Settings(w).Reach <= 0) return null;
        var man = army.People.Select(id => w.GetSettler(new SettlerId(id))).OfType<Settler>()
            .Where(s => s.Charm is null && FamilyRules.AreClose(from, s) && s.Position.DistanceTo(from.Position) <= Settings(w).Reach)
            .OrderBy(s => s.Spouse == from.Id.Value ? 0 : 1).ThenBy(s => s.Id.Value).FirstOrDefault();
        if (man is not null) man.Charm = new Charm(from.Id.Value, from.Name);
        return man;
    }

    /// <summary>Its owner is dead: it goes back to who gave it, or to the nearest of the family.</summary>
    internal static void Return(GameWorld w, Settler dead)
    {
        if (dead.Charm is not { } charm) return;
        dead.Charm = null;
        var kin = w.Settlers.Concat(w.Away).Where(s => s.Id != dead.Id && s.Health > 0 && (s.Id.Value == charm.From || FamilyRules.AreClose(s, dead)))
            .OrderBy(s => s.Id.Value == charm.From ? 0 : s.Spouse == dead.Id.Value ? 1 : 2).ThenBy(s => s.Id.Value).FirstOrDefault();
        if (kin is null) return;
        kin.Keepsake = dead.Name;
        if (kin.GriefFor == dead.Id.Value) kin.Grief *= Settings(w).Grief;
        w.Log("charm", $"Оберіг повернувся додому: {dead.Name} більше не прийде, його береже {kin.Name}", new Threats.EventPlace(kin.Position), bad: true);
    }
}
