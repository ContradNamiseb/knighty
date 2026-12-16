using FastChessGui.Models;
using SkiaSharp;

namespace FastChessGui.Art;

// Cburnett Staunton art (embedded SVG, see pieces/CREDITS.md) rasterized once
// per square size and cached. Glyph fallback stays for sizes never requested.
public sealed class PieceArt : IDisposable
{
    readonly Dictionary<(string Name, int Px), SKImage> cache = new();
    bool disposed;

    public SKImage Get(Piece piece, int px)
    {
        var cacheKey = (Name: Key(piece), Px: px);
        if (cache.TryGetValue(cacheKey, out var img))
            return img;
        // Keep cache bounded when the user drags/resizes the window across many sizes.
        if (cache.Count >= 48)
        {
            foreach (var old in cache.Values)
                old.Dispose();
            cache.Clear();
        }
        img = Render(cacheKey.Name, px);
        cache[cacheKey] = img;
        return img;
    }

    public static string Key(Piece piece)
    {
        var color = piece.Side == Side.White ? 'l' : 'd';
        var kind = piece.Kind switch
        {
            PieceKind.King => 'k',
            PieceKind.Queen => 'q',
            PieceKind.Rook => 'r',
            PieceKind.Bishop => 'b',
            PieceKind.Knight => 'n',
            _ => 'p',
        };
        return $"Chess_{kind}{color}t45";
    }

    static SKImage Render(string key, int px)
    {
        var asm = typeof(PieceArt).Assembly;
        var resource = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(key + ".png"))
            ?? throw new InvalidOperationException($"Piece art missing: {key}");
        using var stream = asm.GetManifestResourceStream(resource)!;
        using var bitmap = SKBitmap.Decode(stream)
            ?? throw new InvalidOperationException($"Cannot decode piece art: {key}");
        using var surface = SKSurface.Create(new SKImageInfo(px, px));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        using var image = SKImage.FromBitmap(bitmap);
        using var paint = new SKPaint();
        canvas.DrawImage(image, new SKRect(0, 0, bitmap.Width, bitmap.Height), new SKRect(0, 0, px, px), sampling, paint);
        canvas.Flush();
        return surface.Snapshot();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        foreach (var img in cache.Values)
            img.Dispose();
        cache.Clear();
    }
}
