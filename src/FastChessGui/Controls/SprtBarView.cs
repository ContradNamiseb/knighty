using FastChessGui.Themes;
using FastChessGui.Tournaments;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Compact SPRT LLR bar: range [LowerBound, UpperBound], zero tick, fill from
// zero toward the current LLR, and a crisp LLR / bounds / result label.
public class SprtBarView : RepaintableCanvasView
{
    static readonly SKTypeface ConsolasFace = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;

    public SprtStatus? Status { get; set; }
    public Theme? Theme { get; set; }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var w = e.Info.Width;
        var h = e.Info.Height;
        canvas.Clear(SKColors.Transparent);
        if (w <= 4 || h <= 4)
            return;

        var theme = Theme;
        var status = Status;
        var card = theme is null ? SKColor.Parse("#151528") : SKColor.Parse(theme.Card);
        var border = theme is null ? SKColor.Parse("#2c2c48") : SKColor.Parse(theme.Border);
        var text = theme is null ? SKColors.White : SKColor.Parse(theme.Text);
        var muted = theme is null ? SKColors.Gray : SKColor.Parse(theme.Muted);
        var accent = theme is null ? SKColors.LimeGreen : SKColor.Parse(theme.Accent);
        var success = theme is null ? SKColors.Green : SKColor.Parse(theme.Success);
        var warning = theme is null ? SKColors.Orange : SKColor.Parse(theme.Warning);

        var radius = Math.Min(8f, h * 0.2f);
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = card };
        canvas.DrawRoundRect(new SKRect(0, 0, w, h), radius, radius, fill);
        using var stroke = new SKPaint
        {
            Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeWidth = 1.3f, Color = border,
        };
        canvas.DrawRoundRect(new SKRect(0.65f, 0.65f, w - 0.65f, h - 0.65f), radius, radius, stroke);
        if (status is null)
            return;

        using var font = new SKFont(ConsolasFace, Math.Clamp(h * 0.25f, 9.5f, 12f));
        using var textPaint = new SKPaint { Color = text, IsAntialias = true };
        var sign = status.Llr >= 0 ? "+" : string.Empty;
        var label = $"SPRT LLR {sign}{status.Llr:0.00} [{status.LowerBound:+0.00;-0.00}, {status.UpperBound:+0.00;-0.00}] · {status.Result}";
        canvas.DrawText(label, 10f, Math.Max(12f, h * 0.35f), SKTextAlign.Left, font, textPaint);

        var pad = 12f;
        var barY = h * 0.67f;
        var barH = Math.Max(6f, h * 0.20f);
        var lo = status.LowerBound;
        var hi = status.UpperBound;
        if (hi - lo < 1e-6)
        {
            var span0 = Math.Max(1.0, Math.Abs(lo) + 1.0);
            lo = -span0;
            hi = span0;
        }
        var range = hi - lo;
        float X(double v) => pad + (float)((Math.Clamp(v, lo, hi) - lo) / range) * (w - pad * 2f);

        using var track = new SKPaint
        {
            Style = SKPaintStyle.Fill, IsAntialias = true, Color = muted.WithAlpha(60),
        };
        canvas.DrawRoundRect(new SKRect(pad, barY - barH / 2f, w - pad, barY + barH / 2f),
            barH / 2f, barH / 2f, track);

        var zeroX = X(0.0);
        var llrX = X(status.Llr);
        var positive = status.Llr >= 0;
        var barColor = positive
            ? status.Result == "h1" ? success : accent
            : warning;
        using var barFill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = barColor };
        var left = Math.Min(zeroX, llrX);
        var right = Math.Max(zeroX, llrX);
        if (right - left > 1f)
            canvas.DrawRoundRect(new SKRect(left, barY - barH / 2f, right, barY + barH / 2f),
                barH / 2f, barH / 2f, barFill);

        using var tick = new SKPaint
        {
            Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeWidth = 1.2f, Color = muted,
        };
        canvas.DrawLine(X(lo), barY - barH * 0.9f, X(lo), barY + barH * 0.9f, tick);
        canvas.DrawLine(X(hi), barY - barH * 0.9f, X(hi), barY + barH * 0.9f, tick);
        canvas.DrawLine(zeroX, barY - barH * 1.2f, zeroX, barY + barH * 1.2f, tick);

        using var dot = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = barColor };
        canvas.DrawCircle(llrX, barY, barH * 0.72f, dot);
    }
}
