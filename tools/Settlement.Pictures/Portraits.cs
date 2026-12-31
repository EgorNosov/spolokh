using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Flora;
using Settlement.Presentation.Interface;
using Settlement.Presentation.Iso;
using Settlement.Presentation.People;

namespace Settlement.Pictures;

/// <summary>People, soldiers and enemies for the wiki: the figures of the game, painted larger.</summary>
public sealed class Portraits(DefDatabase defs, string visuals)
{
    private const ulong Seed = 777;
    private readonly PeopleLook _people = PeopleLook.LoadFromFile(Path.Combine(visuals, PeopleLook.FileName), defs);
    private readonly BeastLooks _beasts = BeastLooks.LoadFromFile(Path.Combine(visuals, BeastLooks.FileName), defs);

    /// <summary>Names of all the pictures <see cref="All"/> makes.</summary>
    public static IEnumerable<string> Names(DefDatabase defs) =>
        defs.Races.Select(r => $"race_{r.Id}").Concat(defs.Military.Units.Select(u => $"unit_{u.Id}")).Concat(defs.Threats.Enemies.Select(e => $"enemy_{e.Id}"))
            .Concat(defs.Livestock.Kinds.Select(k => $"animal_{k.Id}"));

    // Pixels per metre of the pictures: 4 (the projection's) times these.
    private const int PeopleScale = 18, BeastScale = 10;

    public IEnumerable<(string Name, IconImage Image)> All()
    {
        var people = new NearFigures(_people, _beasts, new IsoProjection(), PeopleScale);
        var beasts = new NearFigures(_people, _beasts, new IsoProjection(), BeastScale);
        foreach (var race in defs.Races)
            yield return ($"race_{race.Id}", Row([
                Person(people, "idle", PersonLooks.For(_people, race.Id, Appearance.Masculine, Seed, 3)),
                Person(people, "idle", PersonLooks.For(_people, race.Id, Appearance.Feminine, Seed, 8), Facing.SouthWest)]));
        foreach (var unit in defs.Military.Units)
            yield return ($"unit_{unit.Id}", Row([Person(people, "idle",
                PersonLooks.For(_people, defs.Start.Race, Appearance.Masculine, Seed, 5, _people.Soldier(unit.Id), _people.SettlementColour))]));
        foreach (var enemy in defs.Threats.Enemies)
            yield return ($"enemy_{enemy.Id}", Row(_beasts.Beast(enemy.Id) is { } beast
                ? [Beast(beasts, beast, 0, 0, BeastLooks.Figure(beast, Seed, EnemyLooks.Key(1)).Coat)]
                : _people.Enemy(enemy.Id) is { Mount: { } mount } rider ? [Rider(beasts, Foe(rider), _beasts.Beast(mount)!)]
                : [Person(people, "fight", Foe(_people.Enemy(enemy.Id)!))]));
        // The female and the male side by side.
        foreach (var kind in defs.Livestock.Kinds)
        {
            var look = _beasts.Beast(kind.Id)!;
            yield return ($"animal_{kind.Id}", Row([Beast(beasts, look, 0, 0, look.Coats[0]), Beast(beasts, look, 1, 2, look.Coats[1])]));
        }
    }

    private PersonLook Foe(EnemyLook e) =>
        PersonLooks.For(_people, e.Race ?? defs.Start.Race, e.Appearances[0], Seed, EnemyLooks.Key(1), e.Gear[0], e.Colours[0]);

    /// <summary>In the saddle: the beast, then the rider over it.</summary>
    private Layered Rider(NearFigures painter, PersonLook look, BeastLook mount)
    {
        var picture = Beast(painter, mount, 0, 0, BeastLooks.Figure(mount, Seed, EnemyLooks.Key(1)).Coat);
        var sheet = painter.Person(look, _people.AnimationIndex("ride"), null, null, Facing.SouthEast);
        picture.Add(sheet.Rgba, sheet.Width, sheet.Frames[0], default, Rgb.White);
        return picture;
    }

    private Layered Person(NearFigures painter, string anim, PersonLook look, Facing facing = Facing.SouthEast) =>
        One(painter.Person(look, _people.AnimationIndex(anim), null, null, facing), Rgb.White);

    private static Layered Beast(NearFigures painter, BeastLook look, int variant, int facing, Rgb coat) =>
        One(painter.Beast(look, variant, look.AnimationIndex("idle"), facing), coat);

    private static Layered One(FigureSheet sheet, Rgb tint)
    {
        var picture = new Layered();
        picture.Add(sheet.Rgba, sheet.Width, sheet.Frames[0], default, tint);
        return picture;
    }

    /// <summary>Side by side on the same ground, trimmed to what is painted.</summary>
    private static IconImage Row(IReadOnlyList<Layered> figures)
    {
        const int gap = 6;
        var (up, down) = (figures.Max(f => -f.Top), figures.Max(f => f.Bottom));
        var canvas = new Canvas(figures.Sum(f => f.Right - f.Left) + gap * (figures.Count - 1), up + down);
        var x = 0;
        foreach (var f in figures)
        {
            f.Draw(canvas, x - f.Left, up);
            x += f.Right - f.Left + gap;
        }
        return canvas.Image();
    }

    /// <summary>Sprites over one another around a point on the ground.</summary>
    private sealed class Layered
    {
        private readonly List<(byte[] Atlas, int Width, AtlasRect Rect, int X, int Y, Rgb Tint)> _layers = [];
        public int Left => _layers.Min(l => l.X);
        public int Top => _layers.Min(l => l.Y);
        public int Right => _layers.Max(l => l.X + (int)l.Rect.Width);
        public int Bottom => _layers.Max(l => l.Y + (int)l.Rect.Height);

        public void Add(byte[] atlas, int width, AtlasRect r, Vec2 offset, Rgb tint)
        {
            if (!r.IsEmpty) _layers.Add((atlas, width, r, (int)Math.Round(offset.X - r.AnchorX), (int)Math.Round(offset.Y - r.AnchorY), tint));
        }

        public void Draw(Canvas canvas, int x, int y)
        {
            foreach (var l in _layers)
                for (var row = 0; row < l.Rect.Height; row++)
                    for (var col = 0; col < l.Rect.Width; col++)
                    {
                        var i = (((int)l.Rect.Y + row) * l.Width + (int)l.Rect.X + col) * 4;
                        if (l.Atlas[i + 3] == 0) continue;
                        canvas.Blend(x + l.X + col, y + l.Y + row, new Rgb(l.Atlas[i] / 255.0 * l.Tint.R, l.Atlas[i + 1] / 255.0 * l.Tint.G, l.Atlas[i + 2] / 255.0 * l.Tint.B), l.Atlas[i + 3] / 255.0);
                    }
        }
    }
}
