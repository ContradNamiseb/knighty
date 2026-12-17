using FastChessGui.Art;
using FastChessGui.Models;
using FastChessGui.Themes;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace FastChessGui.Controls;

// Interactive 8x8 canvas for the Board Setup overlay: left-click/drag paints
// the active brush (or clears a square if it already holds that piece);
// right-click always erases.
public sealed class BoardSetupView : RepaintableCanvasView
{
    PieceArt? art = new();
    string? lastPaintedSquare;
    bool erasingDrag;

    public BoardSetupModel Model { get; } = new();
    public Theme? Theme { get; set; }
    public Piece? ActiveBrush { get; set; } = new(Side.White, PieceKind.Pawn);
    public bool Flipped { get; set; }

    public event Action? BoardEdited;

    public BoardSetupView()
    {
        EnableTouchEvents = true;
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null)
        {
            art?.Dispose();
            art = null;
        }
        else if (art is null)
        {
            art = new PieceArt();
        }
    }

    protected override void OnTouch(SKTouchEventArgs e)
    {
        base.OnTouch(e);
        var sq = PointToSquare(e.Location);
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed:
                e.Handled = true;
                lastPaintedSquare = null;
                erasingDrag = e.DeviceType == SKTouchDeviceType.Mouse && e.MouseButton == SKMouseButton.Right;
                if (sq is not null)
                    ApplyToSquare(sq, toggleSame: !erasingDrag);
                break;
            case SKTouchAction.Moved:
                if (!e.InContact || sq is null || sq == lastPaintedSquare) return;
                e.Handled = true;
                ApplyToSquare(sq, toggleSame: false);
                break;
            case SKTouchAction.Released:
            case SKTouchAction.Cancelled:
                e.Handled = true;
                lastPaintedSquare = null;
                erasingDrag = false;
                break;
        }
    }

    void ApplyToSquare(string sq, bool toggleSame)
    {
        lastPaintedSquare = sq;
        var brush = erasingDrag ? null : ActiveBrush;
        var current = Model[sq];
        var next = toggleSame && Equals(current, brush) ? null : brush;
        if (Equals(current, next))
            return;
        Model[sq] = next;
        Repaint();
        BoardEdited?.Invoke();
    }

    string? PointToSquare(SKPoint p)
    {
        var w = (float)CanvasSize.Width;
        var h = (float)CanvasSize.Height;
        var total = Math.Min(w, h);
        var gutter = total * 0.055f;
        var board = total - gutter * 2f;
        if (board <= 8f) return null;
        var sq = board / 8f;
        var ox = (w - total) / 2f + gutter;
        var oy = (h - total) / 2f + gutter;
        var x = (int)Math.Floor((p.X - ox) / sq);
        var y = (int)Math.Floor((p.Y - oy) / sq);
        if (x is < 0 or > 7 || y is < 0 or > 7) return null;
        var file = Flipped ? 7 - x : x;
        var rank = Flipped ? y : 7 - y;
        return GameState.SquareName(GameState.Square(file, rank));
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var t = Theme;
        canvas.Clear(t is null ? SKColors.Black : SKColor.Parse(t.Panel));
        var w = (float)e.Info.Width;
        var h = (float)e.Info.Height;
        var total = Math.Min(w, h);
        var gutter = total * 0.055f;
        var board = total - gutter * 2f;
        if (board <= 8f) return;
        var sq = board / 8f;
        var ox = (w - total) / 2f + gutter;
        var oy = (h - total) / 2f + gutter;

        var light = t is null ? SKColors.Beige : SKColor.Parse(t.LightSquare);
        var dark = t is null ? SKColors.SaddleBrown : SKColor.Parse(t.DarkSquare);
        var muted = t is null ? SKColors.Gray : SKColor.Parse(t.Muted);
        var border = t is null ? SKColors.DimGray : SKColor.Parse(t.Border);

        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        fill.Color = border;
        var outer = SKRect.Inflate(new SKRect(ox, oy, ox + board, oy + board), gutter * 0.85f, gutter * 0.85f);
        canvas.DrawRoundRect(outer, sq * 0.12f, sq * 0.12f, fill);

        fill.IsAntialias = false;
        for (var file = 0; file < 8; file++)
        {
            for (var rank = 0; rank < 8; rank++)
            {
                var df = Flipped ? 7 - file : file;
                var dr = Flipped ? rank : 7 - rank;
                fill.Color = (file + rank) % 2 == 0 ? dark : light;
                canvas.DrawRect(new SKRect(ox + df * sq, oy + dr * sq, ox + (df + 1) * sq, oy + (dr + 1) * sq), fill);
            }
        }

        using var coord = new SKPaint { Color = muted, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, sq * 0.22f);
        for (var dc = 0; dc < 8; dc++)
        {
            var file = Flipped ? 7 - dc : dc;
            canvas.DrawText(((char)('a' + file)).ToString(),
                ox + dc * sq + sq * 0.80f, oy + board + gutter * 0.72f, SKTextAlign.Center, font, coord);
        }
        for (var dr = 0; dr < 8; dr++)
        {
            var label = Flipped ? (dr + 1).ToString() : (8 - dr).ToString();
            canvas.DrawText(label, ox - gutter * 0.55f, oy + dr * sq + sq * 0.32f, SKTextAlign.Center, font, coord);
        }

        art ??= new PieceArt();
        var pad = sq * 0.05f;
        for (var i = 0; i < 64; i++)
        {
            var piece = Model[i % 8, i / 8];
            if (piece is null) continue;
            var file = i % 8;
            var rank = i / 8;
            var df = Flipped ? 7 - file : file;
            var dr = Flipped ? rank : 7 - rank;
            var dest = new SKRect(ox + df * sq + pad, oy + dr * sq + pad, ox + (df + 1) * sq - pad, oy + (dr + 1) * sq - pad);
            try
            {
                var img = art.Get(piece, Math.Max(16, (int)sq));
                canvas.DrawImage(img, dest);
            }
            catch { }
        }
    }
}
