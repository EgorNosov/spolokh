using Settlement.Core.Defs;
using Settlement.Presentation.Colour;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Presentation.People;

/// <summary>
/// How a kind of enemy that is a person looks (people.json "enemies"): the sets of gear its members
/// go about in, and the colours of their clothes. <see cref="Race"/> null = the race and the colour
/// are those of the faction that sent the band.
/// </summary>
public sealed record EnemyLook(string? Race, IReadOnlyList<Appearance> Appearances, IReadOnlyList<Rgb> Colours, IReadOnlyList<SoldierGear> Gear)
{
    /// <summary>The beast it rides (beasts.json); null = on foot.</summary>
    public string? Mount { get; init; }
    /// <summary>The leader each band has; null = the band has none.</summary>
    public ChiefLook? Chief { get; init; }
}

/// <summary>The leader of a band (it fights like the rest, but holds up their spirit): own name, gear and colour, a bigger build.</summary>
public sealed record ChiefLook(string Name, SoldierGear Gear, Rgb? Colour, double Size)
{
    /// <summary>It wears the crest of a leader.</summary>
    public bool Leads { get; init; }
}

/// <summary>
/// Enemies drawn as people: the look from the seed and the enemy's id, the pose from what the
/// simulation says it does. Reads the state only; nothing here decides a fight.
/// </summary>
public static class EnemyLooks
{
    /// <summary>Keys of enemies live apart from settler ids and party members.</summary>
    public static long Key(int enemyId) => (1L << 41) + enemyId;

    /// <summary>The person an enemy is drawn as; null for beasts and monsters.</summary>
    public static PersonLook? For(PeopleLook look, GameWorld w, Enemy e)
    {
        if (look.Enemy(e.DefId) is not { } kind) return null;
        return Of(look, w, e, kind) with { Mount = kind.Mount };
    }

    private static PersonLook Of(PeopleLook look, GameWorld w, Enemy e, EnemyLook kind)
    {
        var sent = w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.Faction is { } id ? w.FactionOf(id) : null;
        var race = kind.Race ?? sent?.Race ?? look.Races[0].Id;
        var colour = kind.Race is null && sent is not null ? Rgb.Parse(sent.Color) : kind.Colours[e.Id % kind.Colours.Count];
        if (kind.Chief is { } chief && IsChief(w, e))
        {
            return Leader(look, chief, PersonLooks.For(look, race, kind.Appearances[0], w.Seed, Key(e.Id), chief.Gear, chief.Colour ?? colour), WarlordRules.Leads(w, e) ? colour : null);
        }
        // One after another, so even a small band shows different weapons.
        var gear = kind.Gear[e.Id % kind.Gear.Count];
        return PersonLooks.For(look, race, kind.Appearances[e.Id / kind.Gear.Count % kind.Appearances.Count], w.Seed, Key(e.Id), gear, colour);
    }

    /// <param name="warlord">The colours of the warlord's faction; null = he leads only a band.</param>
    private static PersonLook Leader(PeopleLook look, ChiefLook chief, PersonLook p, Rgb? warlord) =>
        warlord is not null ? PersonLooks.AsWarlord(look, p, armoured: true, warlord) with { HeightScale = chief.Size * look.Warlord.Size, WidthScale = chief.Size * look.Warlord.Size }
        : (chief.Leads ? PersonLooks.AsLeader(look, p, armoured: false) : p) with { HeightScale = chief.Size, WidthScale = chief.Size };

    /// <summary>One of a faction's party on the map (Д2): of its kind, or its leader.</summary>
    public static PersonLook For(PeopleLook look, GameWorld w, Simulation.Diplomacy.Party p, string? member, bool leads, Appearance face, long key, Rgb colour)
    {
        var race = w.FactionOf(p.Faction)!.Race;
        if (look.Enemy(member ?? w.Defs.Diplomacy.WarEnemy) is not { } kind) return PersonLooks.For(look, race, face, w.Seed, key, look.Soldier("default"), colour);
        return (leads && kind.Chief is { } chief ? Leader(look, chief, PersonLooks.For(look, kind.Race ?? race, face, w.Seed, key, chief.Gear, colour), p.Warlord is null ? null : colour)
            : PersonLooks.For(look, kind.Race ?? race, face, w.Seed, key, kind.Gear[(int)(key % kind.Gear.Count)], colour)) with { Mount = kind.Mount };
    }

    /// <summary>One who yielded (stage С7, К3): the same man without weapon, shield and helmet.</summary>
    public static PersonLook For(PeopleLook look, GameWorld w, Captive x)
    {
        var kind = look.Enemy(x.Kind);
        var sent = x.Faction is { } id ? w.FactionOf(id) : null;
        var colour = kind is null || kind.Race is null && sent is not null ? Rgb.Parse(sent?.Color ?? "#5a4a34") : kind.Colours[x.Id % kind.Colours.Count];
        var gear = kind is null ? null : x.Chief && kind.Chief is { } chief ? chief.Gear : kind.Gear[x.Id % kind.Gear.Count];
        var face = kind is null ? Appearance.Masculine : kind.Appearances[x.Chief ? 0 : x.Id / kind.Gear.Count % kind.Appearances.Count];
        return PersonLooks.For(look, x.Race, face, w.Seed, Key(x.Id), gear is null ? null : gear with { Helmet = null, Weapon = null, Shield = null }, colour);
    }

    /// <summary>He sits where he yielded, walks where he is led, breaks stone in the yard; null = locked up out of sight.</summary>
    public static PersonAction? Action(PeopleLook look, GameWorld w, Captive x)
    {
        if (x.State == CaptiveState.Held) return CaptiveRules.IsAtWork(w, x) ? new(look.AnimationIndex("mine"), look.Prop("pickaxe"), null, false) : null;
        var moving = x.Position.DistanceTo(x.PreviousPosition) > 1e-6;
        return new(look.AnimationIndex(moving ? "walk" : x.State == CaptiveState.Yielded ? "sit" : "idle"), null, null, false);
    }

    /// <summary>Enemies of threats.json that neither people.json nor beasts.json draws (there must be none).</summary>
    public static IReadOnlyList<string> Undrawn(DefDatabase defs, PeopleLook people, Beasts.BeastLooks beasts) =>
        [.. defs.Threats.Enemies.Select(e => e.Id).Where(id => people.Enemy(id) is { } kind ? kind.Mount is { } mount && beasts.Beast(mount) is not { IsMount: true } : beasts.Beast(id) is null)];

    /// <summary>The first of the band leads it (the band keeps the list of all who came, so it is the same after a death or loading).</summary>
    public static bool IsChief(GameWorld w, Enemy e) => w.Raids.FirstOrDefault(r => r.Id == e.Raid) is { } raid && MoraleRules.IsChief(raid, e);

    /// <summary>What the player calls it: the kind's name, or the leader's own.</summary>
    public static string NameOf(PeopleLook look, GameWorld w, Enemy e) =>
        TroopRules.Leads(w, e) && w.Raids.First(r => r.Id == e.Raid) is var raid && TroopRules.Title(w, raid.Faction, raid.Warlord is not null) is { } title ? title
            : look.Enemy(e.DefId)?.Chief is { } chief && IsChief(w, e) ? chief.Name : w.Defs.Enemy(e.DefId).Name;

    /// <summary>What the enemy is seen doing: carrying its loot off, fighting, filling a sack, walking or standing.</summary>
    public static PersonAction Action(PeopleLook look, Enemy e)
    {
        var moving = IsMoving(e);
        if (look.Enemy(e.DefId)?.Mount is not null) return Riding(look, IsFighting(e));
        if (e.LootResource is { } loot && e.LootAmount > 0)
            return new(look.AnimationIndex(moving ? "carry" : "hold"), null, look.Prop(look.CargoProp(loot)), false);
        return new(look.AnimationIndex(moving ? "walk" : e.Stealing > 0 ? "handle" : IsFighting(e) ? "fight" : "idle"), null, null, false);
    }

    /// <summary>In the saddle: the beast walks and runs, the rider sits or strikes. What it robbed hangs unseen at the saddle.</summary>
    public static PersonAction Riding(PeopleLook look, bool fights) => new(look.AnimationIndex(fights ? "ride_fight" : "ride"), null, null, false);

    /// <summary>It still has its torch to throw (Д2).</summary>
    public static bool HasTorch(GameWorld w, Enemy e) => w.Defs.Enemy(e.DefId).Torch > 0 && !e.Torched;

    public static bool IsMoving(Enemy e) => e.Position.DistanceTo(e.PreviousPosition) > 1e-6;
    public static bool IsFighting(Enemy e) => !IsMoving(e) && e.Stealing <= 0 && (e.TargetSettler is not null || e.TargetBuilding is not null || e.TargetAnimal is not null);

    /// <summary>
    /// Frame of a blow (ready, strike, recover): the strike is shown at the very moment the
    /// simulation deals the damage, which is when it sets the pause until the next one.
    /// </summary>
    public static int StrikeFrame(int frames, double cooldownLeft, double cooldown)
    {
        if (frames < 2 || cooldown <= 0 || cooldownLeft <= 0) return 0;
        var since = 1 - Math.Clamp(cooldownLeft / cooldown, 0, 1);
        return since < 0.3 ? 1 : since < 0.55 && frames > 2 ? 2 : 0;
    }
}
