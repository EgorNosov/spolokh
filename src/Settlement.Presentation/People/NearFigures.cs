using System.Collections.Concurrent;
using Settlement.Core.Geometry;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Flora;
using Settlement.Presentation.Iso;

namespace Settlement.Presentation.People;

/// <summary>Every frame of one figure doing one thing, seen from one side: straight RGBA and where each frame is in it.</summary>
public sealed record FigureSheet(int Width, int Height, byte[] Rgba, IReadOnlyList<AtlasRect> Frames);

/// <summary>
/// Paints single figures for the near view, on demand: the atlases of all people and beasts are
/// for the far view, as large as this they would not fit. Pure and safe to call from several
/// threads at once.
/// </summary>
public sealed class NearFigures(PeopleLook people, BeastLooks beasts, IsoProjection iso, int scale, int supersample = 2)
{
    private readonly SunLight _sun = SunLight.Default;
    // Canvases are large and most of one stays empty: they are used again.
    private readonly ConcurrentDictionary<(int, int), ConcurrentBag<FineRaster>> _canvases = [];

    /// <summary>Pixels of a sheet per projected pixel.</summary>
    public int Scale => scale;

    private FigureSheet With((int Width, int Height, Vec2 Anchor) canvas, int frames, Action<FineRaster, int> paint)
    {
        var free = _canvases.GetOrAdd((canvas.Width, canvas.Height), _ => []);
        if (!free.TryTake(out var r)) r = new FineRaster(canvas.Width, canvas.Height, canvas.Anchor, iso, _sun, scale, supersample);
        var sprites = new PaintedSprite[frames];
        for (var i = 0; i < frames; i++)
        {
            paint(r, i);
            sprites[i] = r.Resolve();
        }
        free.Add(r);
        var width = Math.Clamp(sprites.Max(s => s.Width) * (int)Math.Ceiling(Math.Sqrt(frames)) + SpriteShelf.Padding * (frames + 1), 16, 4096);
        var (used, _, rgba, places) = SpriteShelf.Pack(sprites, width);
        return new FigureSheet(width, used, rgba.Length == width * used * 4 ? rgba : rgba[..(width * used * 4)],
            [.. sprites.Select((s, i) => new AtlasRect(places[i].X, places[i].Y, s.Width, s.Height, s.AnchorX, s.AnchorY, scale))]);
    }

    /// <summary>All that a person's picture depends on besides the pose: people with the same one share it.</summary>
    public static string IdentityOf(PersonLook p) => string.Join('|',
        p.Race.Id, p.Appearance, string.Join(',', p.Parts.Select(x => x.Id)), string.Join(',', p.Tints), (int)(p.Phase * 5), p.Weapon?.Id, p.Weapon?.Gilt, p.Shield?.Id, p.Face);

    /// <summary>The sad and the sick go with a bowed head and rounded shoulders, the glad hold it high: a face alone is small.</summary>
    private static double[] Borne(double[] pose, Face face)
    {
        var (lean, tilt) = face switch { Face.Sad => (3, 17), Face.Sick => (5, 15), Face.Glad => (-2, -5), _ => (0, 0) };
        if (tilt == 0) return pose;
        var p = (double[])pose.Clone();
        p[(int)Joint.Lean] += lean;
        p[(int)Joint.HeadTilt] += tilt;
        return p;
    }

    /// <summary>A person's animation from one side, with the tool and the load of the task.</summary>
    public FigureSheet Person(PersonLook person, int anim, PropLook? tool, PropLook? cargo, Facing facing)
    {
        var build = person.Race.Build(person.Appearance);
        var look = people.Animation(person.Race, people.AnimationNames[anim]);
        var poses = look.Frames;
        var saddle = look.Mounted ? person.Race.Saddle : null;
        float[]? behind = null;
        return With(PeopleAtlas.CanvasFor(build, iso, scale), poses.Count, (r, i) =>
        {
            var rig = new FigureRig(build, Borne(poses[i], person.Face), facing, saddle?.Seat ?? 0);
            if (saddle is not null && behind is null)
            {
                r.Clear();
                FigureShapes.Mount(r, rig, saddle);
                r.CopyDepthTo(behind = new float[r.Depth.Length]);
            }
            FineFigure.Paint(r, rig, person, tool, cargo, behind);
        });
    }

    /// <summary>A beast's animation from one side, in the greys its coat colours.</summary>
    public FigureSheet Beast(BeastLook beast, int variant, int anim, int facing)
    {
        var poses = beast.Animations[anim].Frames;
        return With(BeastAtlas.CanvasFor(beast, iso, scale), poses.Count, (r, i) =>
        {
            r.Clear();
            BeastShapes.Paint(r, beast, poses[i], facing, variant);
        });
    }

    /// <summary>The beasts' own looks (sizes and coats).</summary>
    public BeastLooks Beasts => beasts;
}
