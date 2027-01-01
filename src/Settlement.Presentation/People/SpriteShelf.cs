namespace Settlement.Presentation.People;

/// <summary>Packs painted sprites on shelves of one texture, tallest first; ties keep their order (deterministic). Pictures that are the same to the pixel share one place.</summary>
internal static class SpriteShelf
{
    public const int Padding = 2;

    /// <returns>Rows in use, the texture's height (a power of two, or a multiple of <paramref name="step"/>), its pixels, and where each sprite went.</returns>
    public static (int Used, int Height, byte[] Rgba, (int X, int Y)[] Places) Pack(IReadOnlyList<PaintedSprite> sprites, int width, int step = 0)
    {
        var order = Enumerable.Range(0, sprites.Count).OrderByDescending(i => sprites[i].Height).ThenBy(i => i).ToList();
        var places = new (int X, int Y)[sprites.Count];
        int cx = Padding, cy = Padding, shelf = 0;
        var seen = new Dictionary<(int, int, ulong), List<int>>();
        foreach (var i in order)
        {
            var key = (sprites[i].Width, sprites[i].Height, Print(sprites[i].Rgba));
            if (!seen.TryGetValue(key, out var like)) seen[key] = like = [];
            var twin = like.FindIndex(j => sprites[j].Rgba.AsSpan().SequenceEqual(sprites[i].Rgba));
            if (twin >= 0) { places[i] = places[like[twin]]; continue; }
            like.Add(i);
            if (cx + sprites[i].Width + Padding > width)
            {
                cx = Padding;
                cy += shelf + Padding;
                shelf = 0;
            }
            places[i] = (cx, cy);
            cx += sprites[i].Width + Padding;
            shelf = Math.Max(shelf, sprites[i].Height);
        }
        var used = cy + shelf + Padding;
        var height = 1;
        if (step > 0) height = (used + step - 1) / step * step;
        while (height < used) height *= 2;
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < sprites.Count; i++)
        {
            var sp = sprites[i];
            for (var y = 0; y < sp.Height; y++)
                Array.Copy(sp.Rgba, y * sp.Width * 4, rgba, ((places[i].Y + y) * width + places[i].X) * 4, sp.Width * 4);
        }
        return (used, height, rgba, places);
    }

    /// <summary>FNV-1a over whole words: only to find candidates, the pixels are compared.</summary>
    private static ulong Print(byte[] pixels)
    {
        var hash = 14695981039346656037UL;
        foreach (var word in System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels)) hash = (hash ^ word) * 1099511628211UL;
        return hash;
    }
}
