using Settlement.Core.Defs;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The leader of a squad (Д1): chosen by the squad or by the player (<see cref="MoraleRules.Commander"/>), in armour of their own, which is made to
/// order and goes on to the next one. Numbers: military.json, "leader" and "leader_armor" of the gear.
/// </summary>
public static class LeaderRules
{
    public static LeaderSettings Settings(GameWorld w) => w.Defs.Military.Leader;

    /// <summary>The leader's armour somebody wears.</summary>
    public static GearPiece? PieceOf(GameWorld w, Settler s) => Settings(w).Enabled ? s.Soldier?.Gear.Find(g => g.Item == Settings(w).Gear) : null;

    /// <summary>Whoever of a squad wears it, on a campaign too.</summary>
    public static Settler? Wearer(GameWorld w, Squad squad) =>
        squad.Members.Select(id => w.GetSettler(id) ?? w.GetAway(id)).OfType<Settler>().FirstOrDefault(s => PieceOf(w, s) is not null);

    private static bool AtPeace(GameWorld w, Squad squad) =>
        !squad.Members.Select(w.GetSettler).OfType<Settler>().Any(s => MoraleRules.Foes(w, s.Position).Any());

    /// <summary>Nobody changes the leader in the middle of a fight; those called to arms have none for long.</summary>
    public static bool MayAppoint(GameWorld w, Squad squad) => !squad.Levy && squad.Members.Count > 1 && AtPeace(w, squad);

    /// <summary>Why its armour cannot be ordered now; None = it can.</summary>
    public static PlacementError Refuses(GameWorld w, Squad squad)
    {
        var rules = Settings(w);
        if (!rules.Enabled || squad.Levy || squad.ArmourOrdered || squad.Members.Count == 0 || Wearer(w, squad) is not null || !HasShop(w)) return PlacementError.NotAvailable;
        return rules.Cost.All(kv => w.StockTotal(kv.Key) >= kv.Value) ? PlacementError.None : PlacementError.NotEnoughResources;
    }

    public static bool HasShop(GameWorld w) => w.Buildings.Any(b => b.DefId == Settings(w).Building && w.IsComplete(b.Id));

    public static bool HasOrder(GameWorld w, string building) => Settings(w) is { Enabled: true } rules && rules.Building == building && w.Squads.Values.Any(q => q.ArmourOrdered);

    /// <summary>The first order nobody works at yet.</summary>
    public static Squad? Next(GameWorld w, string building) => !HasOrder(w, building) ? null
        : w.Squads.Values.FirstOrDefault(q => q.ArmourOrdered && !w.Settlers.Any(s => s.Plan.Any(p => p.Kind == StepKind.ForgeArmour && p.Amount == q.Id)));

    /// <summary>It is ready: it waits in the chest until the leader is home.</summary>
    internal static void Made(GameWorld w, Squad squad)
    {
        squad.ArmourOrdered = false;
        w.WornGear.Add(new GearPiece { Item = Settings(w).Gear });
        HandOver(w, squad);
    }

    /// <summary>The armour goes to who leads now: from the one who led before, or from the chest. Only at home and in peace.</summary>
    internal static void HandOver(GameWorld w, Squad squad)
    {
        if (squad.Leader is { } gone && !squad.Members.Contains(new SettlerId(gone))) squad.Leader = null;
        if (!Settings(w).Enabled || squad.Levy || MoraleRules.Commander(w, squad) is not { } leader || PieceOf(w, leader) is not null || !GearRules.IsAtHome(leader)) return;
        var before = Wearer(w, squad);
        if (before is not null)
        {
            // Away with the army, or still at a post: it keeps the armour, and there is no second one for the same squad.
            if (w.GetSettler(before.Id) is null || !GearRules.IsAtHome(before) || !AtPeace(w, squad)) return;
            var piece = PieceOf(w, before)!;
            before.Soldier!.Gear.Remove(piece);
            leader.Soldier!.Gear.Add(piece);
        }
        else if (w.WornGear.Where(g => g.Item == Settings(w).Gear).MaxBy(g => g.Condition) is { } spare && AtPeace(w, squad))
        {
            w.WornGear.Remove(spare);
            leader.Soldier!.Gear.Add(spare);
        }
    }

    /// <summary>The leader fell far away, but the others hold the field: they carry the armour home.</summary>
    internal static void BringHome(GameWorld w, Settler fallen)
    {
        if (PieceOf(w, fallen) is not { } piece) return;
        fallen.Soldier!.Gear.Remove(piece);
        if (piece.Condition * GearRules.Settings(w).Fallen is var left && left >= GearRules.Settings(w).ScrapBelow) w.WornGear.Add(piece with { Condition = left });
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
