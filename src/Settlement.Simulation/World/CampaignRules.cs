using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;

namespace Settlement.Simulation.World;

/// <summary>Why an ally does not go along on a campaign; None = it does.</summary>
public enum AllyRefusal { None, NoAlliance, GoodTerms, OtherWar, NoWarriors, Afraid }

/// <summary>
/// Rules of the player's campaigns against towns (factions stage Ф6), shared by the command, the system and the
/// window: who marches, what both sides are worth, which allies come, what a taken town brings and how a
/// faction ends. Strength is counted in the factions' points (a warrior = strengthPerWarrior). All numbers:
/// diplomacy.json, "campaign".
/// </summary>
public static class CampaignRules
{
    private static CampaignSettings Settings(GameWorld w) => w.Defs.Diplomacy.Campaign;

    /// <summary>Trained soldiers in good health; levied villagers defend their homes only.</summary>
    public static bool MayMarch(GameWorld w, Settler s) =>
        s is { Soldier: { } soldier, Disease: null, Embassy: null } && !soldier.Broken && soldier.Unit != w.Defs.Military.LevyUnit && s.Health > FitFrom;

    /// <summary>With less health nobody marches.</summary>
    public const double FitFrom = 0.5;

    /// <summary>
    /// What a soldier is worth at a storm, in the factions' points: how long they last against those who hold the town and how fast they beat them, as a share of
    /// an even fight with each kind (Д8). Without a faction the plain warrior is the measure. cover: the share of arrows a shield takes.
    /// </summary>
    public static double Worth(GameWorld w, Settler s, string? faction = null, double cover = 0)
    {
        var unit = s.Soldier is { } q ? w.Defs.Unit(q.Unit) : null;
        // In the saddle or not at this moment: who has a wolf storms on it.
        var saddle = unit is { Mount: true } ? (WorgRules.Of(w, s) is null ? 1 : w.Defs.Worgs.Power) / (s.Soldier!.Mounted ? w.Defs.Worgs.Power : 1) : 1;
        return Match(w, unit, w.MaxHpOf(s) * s.Health, w.AttackAlone(s) * saddle, w.DefenseOf(s), faction, cover) * w.Defs.Diplomacy.StrengthPerWarrior * (1 - Settings(w).Heartless * (1 - Heart(w, s)));
    }

    /// <summary>Such a soldier, sound and with new arms, against those who hold a town of this faction; 1 = as good as a plain warrior.</summary>
    public static double Match(GameWorld w, UnitDef unit, string? faction) =>
        Match(w, unit, unit.Hp, unit.Attack * (unit.Mount ? w.Defs.Worgs.Power : 1), unit.Defense, faction, unit.Shield?.Arrows ?? 0);

    private static double Match(GameWorld w, UnitDef? unit, double hp, double attack, double defense, string? faction, double cover)
    {
        var troops = TroopRules.Of(w, faction).Kinds;
        if (troops.Count == 0) return One(PartyRules.Unit(w));
        return troops.Sum(k => k.Share * One(w.Defs.Enemy(k.Unit))) / troops.Sum(k => k.Share);

        double One(EnemyDef foe)
        {
            var rules = w.Defs.Military;
            var harm = Military.Combat.Damage(foe.Attack, defense * Settings(w).ArmourCounts, 1, rules) / foe.Cooldown;
            var archer = unit is not null && unit.Range > rules.MeleeRange;
            if (TroopRules.Shoots(w, foe)) harm *= 1 - cover;
            else if (archer) harm *= Settings(w).ShootersSafe;
            var blow = Military.Combat.Damage(attack * (unit is null ? 1 : FighterRules.Against(unit, foe.Kind)), foe.Defense, 1, rules) / (unit?.Cooldown ?? foe.Cooldown);
            if (TroopRules.Shoots(w, foe) && !archer) blow *= Settings(w).OnTheWalls;
            return Math.Sqrt(hp * blow / (foe.Hp * harm)) * foe.Worth;
        }
    }

    /// <summary>Those of the soldiers one may train who are worth most against those who hold this faction's towns, the best first.</summary>
    public static IReadOnlyList<UnitDef> BestAt(GameWorld w, string faction) =>
        [.. w.Defs.Units.Where(u => u.Id != w.Defs.Military.LevyUnit && w.Research.IsDone(u.RequiresTech) && (!u.Mount || WorgRules.Keeps(w))).OrderByDescending(u => Match(w, u, faction))];

    /// <summary>The share of arrows stopped before this one: a bearer by the own shield, or the closed wall of them; the others as far as there are shields for them.</summary>
    private static double Cover(GameWorld w, IReadOnlyCollection<Settler> army, Settler s)
    {
        static ShieldDef? Of(GameWorld w, Settler x) => x.Soldier is { } q ? w.Defs.Unit(q.Unit).Shield : null;
        var bearers = army.Count(x => Of(w, x) is not null);
        if (bearers == 0) return 0;
        if (Of(w, s) is { } own) return own.Wall is { } wall && bearers >= wall.From ? Math.Max(own.Arrows, wall.Arrows) : own.Arrows;
        return army.Max(x => Of(w, x)?.Arrows ?? 0) * Math.Min(1, bearers * Settings(w).ShieldCovers / (army.Count - bearers));
    }

    /// <summary>The spirit one goes to a storm with: fright passes on the way, but debts, weariness of war, hunger and wounds go along.</summary>
    public static double Heart(GameWorld w, Settler s) => s.IsSoldier && MoraleRules.Enabled(w) ? 1 - (1 - MoraleRules.Ceiling(w, s)) * (s.Charm is null ? 1 : 1 - CharmRules.Settings(w).Heart) * (WasSpokenTo(w, s) ? 1 - w.Defs.Military.Leader.Speech.Heart : 1) * Missing(w, s) : 1;

    /// <summary>The leader said a word to the ranks before the march (Д2).</summary>
    public static bool WasSpokenTo(GameWorld w, Settler s) => s.Embassy is { } id && w.Diplomacy.Embassies.FirstOrDefault(e => e.Id == id) is { Heartened: true };

    public static double Heart(GameWorld w, IReadOnlyCollection<Settler> people) => people.Count == 0 ? 1 : people.Average(s => Heart(w, s));

    /// <summary>What stays of the spirit missing at a storm with a warlord among them.</summary>
    private static double Missing(GameWorld w, Settler s) =>
        w.Warlord is { } x && s.Embassy is { } id && w.Diplomacy.Embassies.FirstOrDefault(e => e.Id == id)?.People.Contains(x.Settler) == true ? WarlordRules.Temper(w, x.Temper).Holds : 1;

    /// <summary>An army together: with the warlord among them it is worth more.</summary>
    public static double Worth(GameWorld w, IEnumerable<Settler> people, string? faction = null)
    {
        var army = people as IReadOnlyCollection<Settler> ?? [.. people];
        return army.Sum(s => Worth(w, s, faction, Cover(w, army, s))) * Led(w, army);
    }

    /// <summary>How many times stronger an army is with our warlord: by the temper, as a soldier who strikes harder or is hurt less.</summary>
    public static double Led(GameWorld w, IEnumerable<Settler> people) =>
        WarlordRules.Among(w, people) is { } t ? Math.Sqrt(t.Strike / t.Harm) : 1;

    /// <summary>The town's share of the faction's people.</summary>
    public static double Share(Faction f, Town t) => f.Population <= 0 ? 1 : t.Population / f.Population;

    /// <summary>The share of the army that stands in the town: a town's by its people, but the whole army gathers to defend the capital.</summary>
    public static double Garrison(Faction f, Town t) => t.Capital ? 1 : Share(f, t);

    /// <summary>What the walls and so many days before them make of a garrison.</summary>
    public static double Walls(GameWorld w, Town t, int siegeDays) =>
        (t.Capital ? Settings(w).CapitalWalls : Settings(w).TownWalls) * Math.Pow(1 - Settings(w).SiegeWeakens, siegeDays);

    /// <summary>A town plundered not long ago keeps watch.</summary>
    public static bool KeepsWatch(GameWorld w, Town t) => t.WatchUntil >= w.Day;

    /// <summary>The garrison and the townsfolk under arms, behind the walls.</summary>
    private static double Defence(GameWorld w, string faction, Town t, double garrison, double people, int siegeDays) =>
        (garrison + people * Settings(w).TownMilitia) * Walls(w, t, siegeDays) * (KeepsWatch(w, t) ? 1 + Settings(w).TownWatch : 1) * TroopRules.FromTheWalls(w, faction) * (t.Capital ? Warlord(w, faction, garrison)?.Factor ?? 1 : 1);

    /// <summary>The warlord who holds the capital with a garrison this strong, and how much stronger it is with him; null = these people have none, or too few warriors.</summary>
    public static (TemperDef Temper, double Factor)? Warlord(GameWorld w, string faction, double garrison)
    {
        var warriors = (int)(garrison / w.Defs.Diplomacy.StrengthPerWarrior);
        if (WarlordRules.AtHome(w, faction, warriors) is not { } temper) return null;
        var he = WarlordRules.Settings(w).Enemy;
        return (temper, Math.Sqrt(temper.Strike / temper.Harm) * (1 + (Math.Sqrt(he.Hp * he.Attack) - 1) / warriors));
    }

    public static double Defence(GameWorld w, Faction f, Town t, int siegeDays) => Defence(w, f.Id, t, f.Strength * Garrison(f, t), t.Population, siegeDays);

    /// <summary>The defence as far as the player knows it.</summary>
    public static Estimate KnownDefence(GameWorld w, Faction f, Town t, int siegeDays)
    {
        var known = FactionLore.Report(w, f);
        var people = known.Towns[f.Towns.IndexOf(t)];
        var garrison = Garrison(f, t);
        return new(Math.Round(Defence(w, f.Id, t, known.Strength.Low * garrison, people.Low, siegeDays)), Math.Round(Defence(w, f.Id, t, known.Strength.High * garrison, people.High, siegeDays)));
    }

    // ----- Allies -----

    public static int MenOf(GameWorld w, Faction ally) => (int)Math.Min(ally.Strength / w.Defs.Diplomacy.StrengthPerWarrior, Math.Round(ally.Strength * Settings(w).AllyShare / w.Defs.Diplomacy.StrengthPerWarrior));

    /// <summary>An ally goes against those it is on bad terms with, if it has warriors to spare and the odds are not hopeless.</summary>
    public static AllyRefusal Refuses(GameWorld w, Faction ally, Faction target, double others, double defence)
    {
        if (!ally.Alliance || ally.Stance != Stance.Peace) return AllyRefusal.NoAlliance;
        if (ally.AtWarWith is { } war && war != target.Id) return AllyRefusal.OtherWar;
        if (ally.AtWarWith != target.Id && ally.Relations.GetValueOrDefault(target.Id) > Settings(w).AllyBelow) return AllyRefusal.GoodTerms;
        if (MenOf(w, ally) is var men && men < 1) return AllyRefusal.NoWarriors;
        return others + men * w.Defs.Diplomacy.StrengthPerWarrior < defence * Settings(w).AllyDares ? AllyRefusal.Afraid : AllyRefusal.None;
    }

    // ----- Setting out -----

    public static double DaysAway(GameWorld w, Town t, int siegeDays) =>
        2 * WorldMapRules.DaysToPlayer(w, t) + siegeDays + Settings(w).StormDays + w.Defs.Diplomacy.Embassy.SpareDays;

    /// <summary>Why a campaign cannot set out now; None = it can.</summary>
    public static PlacementError Check(GameWorld w, Faction f, Town? town, IReadOnlyList<Settler> people, int siegeDays, CampaignAim aim)
    {
        if (f.Stance != Stance.War || town is null || people.Count < 1 || people.Distinct().Count() != people.Count || !people.All(s => MayMarch(w, s))
            || siegeDays < 0 || siegeDays > Settings(w).MaxSiegeDays || w.SettlerCount - people.Count < w.Defs.Diplomacy.Embassy.StayHome
            || aim == CampaignAim.Tribute && town.TributeUntil >= 0 || w.Diplomacy.Embassies.Any(e => e.Campaign && e.Faction == f.Id)) return PlacementError.NotAvailable;
        return EmbassyRules.Provisions(w, people, DaysAway(w, town, siegeDays)) is null ? PlacementError.NotEnoughResources : PlacementError.None;
    }

    /// <summary>Coins a taken town pays every season.</summary>
    public static int TownTribute(GameWorld w, Town t) => Math.Max(1, (int)Math.Round(t.Population * Settings(w).TributePerPerson));

    // ----- The end of a faction -----

    /// <summary>
    /// The capital is taken: the faction is no more. Its people on the roads go home or scatter, prisoners are
    /// free, its debts and wars end, its friends and foes remember who did it, and some of its folk ask for a new home.
    /// </summary>
    internal static void Fall(GameWorld w, Faction f, int homeless)
    {
        var d = w.Diplomacy;
        d.Factions.Remove(f);
        d.Fallen.Add(f);
        (f.FallenDay, f.Stance, f.StanceSince) = (w.Day, Stance.Peace, w.Day);
        // Those who live for mercy take no revenge.
        if (Avengers(w, f) > 0) f.RevengeDay = w.Day + Settings(w).RevengeDays;
        (f.Alliance, f.TradeAgreement, f.Protects, f.Loan, f.Hay, f.AtWarWith, f.TheftDay) = (false, false, false, null, null, null, 0);
        d.Requests.RemoveAll(r => r.Faction == f.Id || r.Against == f.Id);
        d.Offers.RemoveAll(o => o.Faction == f.Id);
        d.Journeys.RemoveAll(j => j.Faction == f.Id || j.Target == f.Id);
        foreach (var p in d.Parties.Where(p => p.Faction == f.Id || p.Target == f.Id))
        {
            (p.Phase, p.Path) = (PartyPhase.Returning, null);
            (p.Request, p.Offer) = (null, null);
        }
        foreach (var raid in w.Raids.Where(r => r.Faction == f.Id))
        {
            raid.Phase = Military.RaidPhase.Leaving;
            foreach (var e in raid.Members.Select(w.GetEnemy).OfType<Military.Enemy>()) e.Leaving = true;
        }
        foreach (var e in d.Embassies.Where(e => e.Faction == f.Id && !e.Campaign)) TurnBack(e);
        foreach (var other in d.Factions)
        {
            if (other.AtWarWith == f.Id) other.AtWarWith = null;
            var change = -Settings(w).FallReaction * other.Relations.GetValueOrDefault(f.Id) / 100;
            other.Relations.Remove(f.Id);
            if (Math.Abs(change) >= 0.5) FactionLore.Remember(w, other, change < 0 ? DeedKind.FriendFell : DeedKind.FoeFell, change, f.Id);
        }
        if (homeless > 0)
            d.Requests.Add(new DiplomaticRequest { Id = d.NextId++, Faction = f.Id, Kind = RequestKind.Refugees, Amount = homeless, Until = w.Day + w.Defs.Diplomacy.RequestDays });
        w.Log(LogEntry.Diplomacy, $"{f.Capital.Name} у ваших руках! Фракції «{DiplomacyRules.Name(w, f.Id)}» більше немає."
            + (homeless > 0 ? $" Її люди шукають нового дому: {homeless}." : ""), DiplomacyRules.RoadPlace(w, f.Id), major: true);
    }

    /// <summary>How many kinsmen of a fallen faction would come to avenge it.</summary>
    public static int Avengers(GameWorld w, Faction f) =>
        DiplomacyRules.Def(w, f).Merciful ? 0 : Math.Min(Settings(w).RevengeMax, (int)Math.Ceiling(f.Population * Settings(w).RevengeShare));

    /// <summary>The settlement feasts a victory; nobody does in a famine.</summary>
    public static bool Feasts(GameWorld w, double days) => !w.Famine && days < w.Diplomacy.FeastUntil;

    // ----- Seeing them off -----

    /// <summary>
    /// The army somebody of whose family sets out now, or is about to be back, and where they stand by its road.
    /// The key tells one farewell and one meeting of a campaign from all the others.
    /// </summary>
    public static (int Key, Vec2 Place)? Farewell(GameWorld w, Settler s, double days)
    {
        if (s.IsSoldier || s.Embassy is not null || w.Threatened) return null;
        foreach (var e in w.Diplomacy.Embassies)
        {
            if (!e.Campaign || e.Recalled) continue;
            var back = e.Phase == EmbassyPhase.Returning && e.End - days <= Settings(w).MeetDays;
            var key = e.Id * 2 + (back ? 1 : 0);
            if (!back && (e.Phase != EmbassyPhase.Gathering || e.Marched) || s.SeenOff == key) continue;
            if (!e.People.Any(id => (w.GetSettler(new SettlerId(id)) ?? w.GetAway(new SettlerId(id))) is { } x && FamilyRules.AreClose(s, x))) continue;
            if (ByTheRoad(w, e) is { } road) return (key, !back && e.Muster is { } muster ? muster + Front(w, e) * 5 : road);
        }
        return null;
    }

    // ----- Gathering (Д1) -----

    /// <summary>The army gathers by the barracks and has not marched yet.</summary>
    public static bool IsMustering(Embassy e) => e is { Campaign: true, Phase: EmbassyPhase.Gathering, Recalled: false, Marched: false, Muster: not null };

    /// <summary>Called to an army that has not marched yet.</summary>
    public static bool Gathers(GameWorld w, Settler s) => s.Embassy is { } id && w.Diplomacy.Embassies.FirstOrDefault(e => e.Id == id) is { } e && IsMustering(e);

    /// <summary>Has set out and walks to the end of the map: it lives on what it carries, as everyone beyond the map does.</summary>
    public static bool OnTheRoad(GameWorld w, Settler s) =>
        s.Embassy is { } id && w.Diplomacy.Embassies.FirstOrDefault(e => e.Id == id) is { Phase: EmbassyPhase.Gathering, Recalled: false } e && !IsMustering(e);

    /// <summary>The way the ranks look: down the road they will take.</summary>
    public static Vec2 Front(GameWorld w, Embassy e) => Towards(e.Muster ?? default, w.Diplomacy.Find(e.Faction)?.Home ?? default);

    private static Vec2 Towards(Vec2 from, Vec2 to) => (to - from) is var way && way.Length > 1e-6 ? way * (1 / way.Length) : new Vec2(1, 0);

    /// <summary>The place of the n-th in the ranks: the leader before the others, who stand in rows of four.</summary>
    private static Vec2 Rank(Vec2 at, Vec2 front, int n)
    {
        if (n == 0) return at + front * 2;
        var (row, col) = ((n - 1) / 4, (n - 1) % 4);
        return at - front * (row * 1.7) + new Vec2(-front.Y, front.X) * ((col - 1.5) * 1.6);
    }

    /// <summary>Who leads the army out: the warlord, or the leader of a squad among them, the most seasoned of several.</summary>
    public static Settler? Leader(GameWorld w, Embassy e)
    {
        var people = e.People.Select(id => w.GetSettler(new SettlerId(id)) ?? w.GetAway(new SettlerId(id))).OfType<Settler>().ToList();
        return people.OrderBy(s => WarlordRules.Is(w, s) ? 0 : 1).ThenBy(s => s.Soldier is { } q && w.Squads.GetValueOrDefault(q.Squad) is { } squad && (LeaderRules.PieceOf(w, s) is not null || MoraleRules.Commander(w, squad)?.Id == s.Id) ? 0 : 1)
            .ThenByDescending(s => MoraleRules.Experience(w, s)).ThenBy(s => s.Id.Value).FirstOrDefault();
    }

    public static Vec2 PlaceInRanks(GameWorld w, Embassy e, Settler s)
    {
        var at = e.Muster!.Value;
        var leader = Leader(w, e)?.Id.Value;
        var n = s.Id.Value == leader ? 0 : 1 + e.People.Where(id => id != leader).TakeWhile(id => id != s.Id.Value).Count();
        var place = Rank(at, Front(w, e), n);
        return w.Map.InWorldBounds(place) && w.Nav.IsWalkable(place) && w.Nav.RegionOf(place) == w.Nav.RegionOf(at) ? place : at;
    }

    /// <summary>Open ground by the barracks of the squad most of them belong to; the nearest where the ranks find room.</summary>
    internal static Vec2? MusterPlace(GameWorld w, Faction f, IReadOnlyList<Settler> people)
    {
        if (Settings(w).MusterDays <= 0) return null;
        var home = people.Select(s => w.Squads.GetValueOrDefault(s.Soldier!.Squad)).OfType<Military.Squad>().GroupBy(q => q.Home).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Value).FirstOrDefault()?.Key;
        var door = (home is { } id ? w.AccessPoint(id) : null) ?? w.SettlementHeart();
        var region = w.Nav.RegionOf(door);
        if (region < 0) return null;
        bool Open(Vec2 p) => w.Map.InWorldBounds(p) && w.Nav.IsWalkable(p) && w.Nav.RegionOf(p) == region;
        bool Free(Vec2 p) => Open(p) && w.Map.CellOf(p) is var (x, y) && !w.Map.Deposits.HasDeposit(x, y);
        Vec2? best = null;
        var most = 0.0;
        for (var i = 0; i < 260; i++)
        {
            // A spiral around the door.
            var at = door + new Vec2(Math.Cos(i * 2.39996), Math.Sin(i * 2.39996)) * (2 + 1.6 * Math.Sqrt(i));
            if (!Open(at)) continue;
            var front = Towards(at, f.Home);
            // Room for the ranks, and for the families before them.
            var room = Enumerable.Range(0, people.Count).Count(n => Open(Rank(at, front, n))) + Enumerable.Range(-2, 5).Count(n => Open(at + front * 5 + new Vec2(-front.Y, front.X) * n));
            // Rather on open ground, where all can see them, than in a yard or under the trees; but not far from the door.
            var clear = Enumerable.Range(0, 24).Count(n => Free(at + new Vec2(Math.Cos(n * Math.PI / 6), Math.Sin(n * Math.PI / 6)) * (n < 12 ? 4 : 9)));
            var worth = room * 2 + clear * 1.5 - at.DistanceTo(door) * 0.1;
            if (worth > most) (best, most) = (at, worth);
        }
        return best;
    }

    /// <summary>Somebody at home who would come to say goodbye and has not yet.</summary>
    internal static bool AwaitsFamily(GameWorld w, Embassy e, double days) =>
        !w.Threatened && w.Settlers.Any(s => s is { Disease: null, Nursed: false } && !SleepRules.IsAsleep(s) && Farewell(w, s, days) is not null);

    /// <summary>An army on its way over the map goes as fast as the slowest in it.</summary>
    public static double Pace(GameWorld w, Settler s) =>
        w.Diplomacy.Embassies.FirstOrDefault(e => e.Id == s.Embassy) is not { Campaign: true, Marched: true } e ? double.MaxValue
            : e.People.Select(id => w.GetSettler(new SettlerId(id))).OfType<Settler>().Select(x => w.Defs.Population.WalkSpeed * w.Defs.Race(x.RaceId).SpeedMultiplier).DefaultIfEmpty(double.MaxValue).Min();

    private static Vec2? ByTheRoad(GameWorld w, Embassy e)
    {
        if (Settings(w).FarewellFar <= 0 || w.Diplomacy.Find(e.Faction) is not { } f) return null;
        var heart = w.SettlementHeart();
        var road = f.Home - heart;
        return road.Length < 1 ? null : heart + road * (Math.Min(Settings(w).FarewellFar, road.Length / 2) / road.Length);
    }

    /// <summary>Whoever is on the way to a place, or in it, goes home.</summary>
    internal static void TurnBack(Embassy e)
    {
        if (e.Phase == EmbassyPhase.Gathering) e.Recalled = true;
        else if (e.Phase is EmbassyPhase.Going or EmbassyPhase.Staying or EmbassyPhase.Held)
        {
            if (e.Phase != EmbassyPhase.Going) e.End = e.Start; // the whole way home lies before them
            e.Phase = EmbassyPhase.TurningBack;
        }
    }
}
