using Settlement.Core.Defs;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>The duel of leaders before a fight (stage С7, К2). Numbers: military.json, "duel".</summary>
public static class DuelRules
{
    public static DuelSettings Settings(GameWorld w) => w.Defs.Military.Duel;

    /// <summary>The duel that is offered or fought now, if any, with its raid.</summary>
    public static (Raid Raid, Duel Duel)? Now(GameWorld w)
    {
        foreach (var r in w.Raids)
            if (r.Duel is { Going: true } duel) return (r, duel);
        return null;
    }

    /// <summary>Its band stands and watches: nobody strikes it and it strikes nobody.</summary>
    public static bool IsTruce(GameWorld w, Enemy e) => w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.Duel is { Going: true };

    /// <summary>The leader this commander fights now.</summary>
    public static Enemy? FoeOf(GameWorld w, Settler s) =>
        w.Raids.Select(r => r.Duel).FirstOrDefault(d => d is { Phase: DuelPhase.Fighting } && d.Champion == s.Id.Value) is { } duel ? w.GetEnemy(duel.Chief) : null;

    /// <summary>The commander this leader fights now.</summary>
    public static Settler? FoeOf(GameWorld w, Enemy e) =>
        w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.Duel is { Phase: DuelPhase.Fighting } duel && duel.Chief == e.Id ? w.GetSettler(new SettlerId(duel.Champion)) : null;

    /// <summary>They fight until one yields, not to the death: no blow of a duel kills.</summary>
    internal static double Spare(double damage, double hp) => Math.Min(damage, Math.Max(0, hp - 1));

    /// <summary>Whether somebody may be called out: sound, on the map and not in a tower.</summary>
    public static bool MayFight(GameWorld w, Settler s) =>
        s is { Soldier: { Broken: false, GarrisonedIn: null }, Embassy: null, Disease: null, Hiding: false } && s.Health >= Settings(w).HealthFrom;

    /// <summary>How much harder this enemy strikes for being in a duel.</summary>
    internal static double Attack(GameWorld w, Enemy e) =>
        FoeOf(w, e) is null ? 1 : Settings(w).ChiefAttack * w.Raids.First(r => r.Id == e.Raid).Duel!.Luck;

    /// <summary>How the fight is likely to go: how many times longer ours would stand than the leader does (above 1 = ours is likely to win).</summary>
    public static double Odds(GameWorld w, Settler s, Enemy chief)
    {
        var (def, unit, least, min) = (w.Defs.Enemy(chief.DefId), w.Defs.Unit(s.Soldier!.Unit), Settings(w).YieldsBelow, w.Defs.Military.MinDamage);
        double Blows(double hp, double blow) => Math.Ceiling(Math.Max(0, hp) / blow);
        var (wounds, max) = (w.Defs.Threats.Wounds, w.MaxHpOf(s));
        var hit = Combat.Damage(w.EnemyAttack(chief) * Settings(w).ChiefAttack, w.DefenseOf(s), 1, min);
        var ours = Blows((s.Health - least) * max, hit) * def.Cooldown;
        // Once wounded, ours strikes weaker.
        var blow = FighterRules.Attack(w, s, def);
        var (sound, hurt) = (blow, blow * (s.Wound is null ? wounds.Attack : 1));
        var left = chief.Hp - least * w.EnemyMaxHp(chief);
        if (left <= 0) return 10;
        var whole = Math.Floor(Blows((s.Health - wounds.From) * max, hit) * def.Cooldown / unit.Cooldown); // blows struck before that
        var (strong, weak) = (Combat.Damage(sound, w.EnemyDefense(chief), 1, min), Combat.Damage(hurt, w.EnemyDefense(chief), 1, min));
        var theirs = (Blows(left, strong) is var few && few <= whole ? few : whole + Blows(left - whole * strong, weak)) * unit.Cooldown;
        return ours / Math.Max(theirs, unit.Cooldown);
    }
}
