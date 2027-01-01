using System.Runtime.CompilerServices;
using Godot;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;

namespace Settlement.Game.View;

/// <summary>
/// Figures seen from close by: each one on the screen is painted by itself, large and in full
/// detail (<see cref="NearFigures"/>), on worker threads. Until its picture is ready the figure is
/// drawn from the common atlas, as it always is from afar. Looks only.
/// </summary>
public static class NearSprites
{
    /// <summary>Screen pixels per projected pixel from which the atlas' figures look blurred.</summary>
    private const float From = 2.4f;
    /// <summary>Pixels of a picture per projected pixel: sharp at the nearest zoom.</summary>
    private const int Scale = 18;
    /// <summary>Pictures kept, in bytes of video memory.</summary>
    private const long Budget = 192L << 20;
    /// <summary>Bytes sent to the GPU in one frame.</summary>
    private const long UploadPerFrame = 2L << 20;
    /// <summary>Frames after which a picture nobody asks for any more is not painted.</summary>
    private const ulong Forget = 90;
    private static readonly int Workers = Math.Clamp(System.Environment.ProcessorCount - 2, 1, 4);

    /// <summary>What a picture shows. Tools and loads by their number, people and beasts by the number of their look.</summary>
    private readonly record struct Key(int Look, int Anim, int Tool, int Cargo, int Facing);

    private sealed class Entry
    {
        public required Func<FigureSheet> Paint;
        public Task<(FigureSheet Sheet, Image Image)>? Work;
        public FigureSheet? Sheet;
        public ImageTexture? Texture;
        public long Bytes;
        public ulong Wanted;
        /// <summary>Nodes drawn with it now, or waiting for it.</summary>
        public readonly HashSet<CanvasItem> Users = [];
    }

    private sealed class Use
    {
        public ulong Frame;
        public readonly List<Entry> Entries = [];
    }

    private sealed class Number(int value)
    {
        public readonly int Value = value;
    }

    private static NearFigures? _painter;
    private static readonly Dictionary<Key, Entry> Entries = [];
    private static readonly List<Entry> Waiting = [], Working = [];
    private static readonly Dictionary<CanvasItem, Use> Uses = [];
    private static readonly HashSet<CanvasItem> Outside = [];
    /// <summary>Every node that draws a figure: all are drawn again when the camera comes near or goes away.</summary>
    private static readonly HashSet<CanvasItem> Figures = [];
    private static readonly Dictionary<string, int> Numbers = [];
    private static readonly ConditionalWeakTable<PersonLook, Number> People = new();
    private static ulong _frame;
    private static bool _near;

    /// <summary>Off for comparison and for the bench.</summary>
    public static bool Enabled { get; set; } = true;
    /// <summary>Pictures ready now, and those still being painted.</summary>
    public static int Ready { get; private set; }
    public static int Pending => Waiting.Count + Working.Count;
    /// <summary>Video memory the pictures take.</summary>
    public static long Bytes { get; private set; }

    /// <summary>Whether this node was last drawn with a finished near picture.</summary>
    public static bool Shows(CanvasItem item) => Uses.TryGetValue(item, out var use) && use.Entries.Exists(e => e.Texture is not null);

    /// <summary>Once a frame: starts the painting asked for, takes what is done, frees what is not used.</summary>
    public static void Tick(float zoom)
    {
        _frame = Engine.GetProcessFrames();
        var near = Enabled && zoom >= (_near ? From * 0.95f : From);
        if (near != _near)
        {
            _near = near;
            foreach (var item in Figures)
                if (GodotObject.IsInstanceValid(item)) item.QueueRedraw();
        }
        if (_frame % 8 == 0 && Outside.Count > 0)
        {
            // Those that stood still outside the screen when they were drawn may be on it now.
            Outside.RemoveWhere(i => !GodotObject.IsInstanceValid(i));
            foreach (var item in Outside.Where(i => i.IsInsideTree() && OnScreen(i, Vector2.Zero)).ToList())
            {
                Outside.Remove(item);
                item.QueueRedraw();
            }
        }
        Take();
        Waiting.RemoveAll(e =>
        {
            if (_near && _frame - Math.Min(_frame, e.Wanted) < Forget) return false;
            Drop(e);
            return true;
        });
        while (Working.Count < Workers && Waiting.Count > 0)
        {
            var next = Waiting.MaxBy(e => e.Wanted)!;
            Waiting.Remove(next);
            Working.Add(next);
            var paint = next.Paint;
            next.Work = Task.Run(() =>
            {
                // The game itself goes first.
                var thread = System.Threading.Thread.CurrentThread;
                var priority = thread.Priority;
                thread.Priority = System.Threading.ThreadPriority.BelowNormal;
                try
                {
                    var sheet = paint();
                    var image = Image.CreateFromData(sheet.Width, sheet.Height, false, Image.Format.Rgba8, sheet.Rgba);
                    image.GenerateMipmaps();
                    return (sheet, image);
                }
                finally { thread.Priority = priority; }
            });
        }
        if (_frame % 30 == 0) Clean();
    }

    private static void Take()
    {
        long sent = 0;
        for (var i = 0; i < Working.Count && sent < UploadPerFrame; i++)
        {
            var e = Working[i];
            if (!e.Work!.IsCompleted) continue;
            Working.RemoveAt(i--);
            if (e.Work.IsFaulted)
            {
                // The figure stays as the atlas draws it.
                GD.PushError($"Near picture failed: {e.Work.Exception?.InnerException}");
                e.Work = null;
                continue;
            }
            var (sheet, image) = e.Work.Result;
            e.Work = null;
            e.Sheet = sheet with { Rgba = [] };
            e.Texture = ImageTexture.CreateFromImage(image);
            e.Bytes = image.GetDataSize();
            image.Dispose();
            sent += e.Bytes;
            Bytes += e.Bytes;
            Ready++;
            foreach (var user in e.Users)
                if (GodotObject.IsInstanceValid(user)) user.QueueRedraw();
        }
    }

    /// <summary>Forgets freed nodes, and the pictures unused for longest when there are too many.</summary>
    private static void Clean()
    {
        foreach (var item in Uses.Keys.Where(i => !GodotObject.IsInstanceValid(i)).ToList()) Release(item);
        Figures.RemoveWhere(i => !GodotObject.IsInstanceValid(i));
        if (Bytes <= Budget) return;
        foreach (var e in Entries.Values.Where(e => e.Texture is not null && e.Users.Count == 0).OrderBy(e => e.Wanted).ToList())
        {
            if (Bytes <= Budget) break;
            Drop(e);
        }
    }

    private static void Drop(Entry e)
    {
        foreach (var key in Entries.Where(p => p.Value == e).Select(p => p.Key).ToList()) Entries.Remove(key);
        if (e.Texture is null) return;
        e.Texture.Dispose();
        e.Texture = null;
        Bytes -= e.Bytes;
        Ready--;
    }

    private static void Release(CanvasItem item)
    {
        if (!Uses.Remove(item, out var use)) return;
        foreach (var e in use.Entries) e.Users.Remove(item);
    }

    private static bool OnScreen(CanvasItem item, Vector2 foot)
    {
        var to = item.GetGlobalTransformWithCanvas();
        var margin = 24 * to.Scale.Y;
        return item.GetViewportRect().Grow(margin).HasPoint(to * foot);
    }

    /// <summary>The picture of a figure if there is one; asks for it otherwise.</summary>
    private static Entry? Get(CanvasItem item, Vector2 foot, Key key, Func<FigureSheet> paint)
    {
        // What the node was drawn with before is not on the screen any more.
        if (Uses.TryGetValue(item, out var use) && use.Frame != _frame) Release(item);
        if (!_near) return null;
        if (!OnScreen(item, foot))
        {
            Outside.Add(item);
            return null;
        }
        if (!Entries.TryGetValue(key, out var e))
        {
            Entries[key] = e = new Entry { Paint = paint };
            Waiting.Add(e);
        }
        e.Wanted = _frame;
        e.Users.Add(item);
        if (!Uses.TryGetValue(item, out use)) Uses[item] = use = new Use { Frame = _frame };
        use.Entries.Add(e);
        return e.Texture is null ? null : e;
    }

    private static NearFigures Painter => _painter ??= new NearFigures(PeopleSprites.Look, BeastSprites.Looks, Units.Iso, Scale);

    private static int NumberOf(string look)
    {
        if (!Numbers.TryGetValue(look, out var n)) Numbers[look] = n = Numbers.Count;
        return n;
    }

    /// <summary>Draws a person's near picture; false = there is none (yet).</summary>
    public static bool Draw(CanvasItem item, Vector2 foot, PersonLook person, PersonAction action, int frame, Facing facing, float alpha, double scale)
    {
        Figures.Add(item);
        if (!_near && Uses.Count == 0 || action.Anim < 0 || frame < 0) return false;
        if (!People.TryGetValue(person, out var number)) People.Add(person, number = new Number(NumberOf(NearFigures.IdentityOf(person))));
        var key = new Key(number.Value, action.Anim, action.Tool?.Index ?? -1, action.Cargo?.Index ?? -1, (int)facing);
        if (Get(item, foot, key, () => Painter.Person(person, action.Anim, action.Tool, action.Cargo, facing)) is not { } e) return false;
        Put(item, foot, e, frame, scale * person.WidthScale, scale * person.HeightScale, new Color(1, 1, 1, alpha));
        return true;
    }

    /// <summary>Draws a beast's near picture; false = there is none (yet).</summary>
    public static bool Draw(CanvasItem item, Vector2 foot, BeastFigure beast, int anim, int frame, int facing, float alpha)
    {
        Figures.Add(item);
        if (!_near && Uses.Count == 0 || anim < 0 || frame < 0) return false;
        var key = new Key(NumberOf($"beast|{beast.Look.Id}|{beast.Variant}"), anim, -1, -1, facing);
        if (Get(item, foot, key, () => Painter.Beast(beast.Look, beast.Variant, anim, facing)) is not { } e) return false;
        var s = BeastSprites.ScaleOf(beast);
        Put(item, foot, e, frame, s, s, PeopleSprites.ToColor(beast.Coat) with { A = alpha });
        return true;
    }

    private static void Put(CanvasItem item, Vector2 foot, Entry e, int frame, double scaleX, double scaleY, Color colour)
    {
        var r = e.Sheet!.Frames[frame % e.Sheet.Frames.Count];
        float sx = (float)scaleX / Scale, sy = (float)scaleY / Scale;
        item.DrawTextureRectRegion(e.Texture, new Rect2(foot.X - (float)r.AnchorX * sx, foot.Y - (float)r.AnchorY * sy, r.Width * sx, r.Height * sy),
            new Rect2(r.X, r.Y, r.Width, r.Height), colour);
    }

    /// <summary>Frees everything (the end of the run).</summary>
    public static void Clear()
    {
        foreach (var e in Working) e.Work?.Wait();
        Working.Clear();
        Waiting.Clear();
        foreach (var e in Entries.Values) e.Texture?.Dispose();
        Entries.Clear();
        Uses.Clear();
        Outside.Clear();
        Figures.Clear();
        (Bytes, Ready, _near) = (0, 0, false);
    }
}
