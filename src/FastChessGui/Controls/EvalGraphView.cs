using FastChessGui.Models;
using FastChessGui.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Eval-over-plies graph (White POV): themed card, 0.0 baseline, white area
// above / black area below, accent curve, marker at ViewingPly, and
// click-to-scrub (fires PlySelected with the nearest ply 0..N).
public class EvalGraphView : RepaintableCanvasView
{
    static readonly SKTypeface ConsolasFace = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;

    public static readonly BindableProperty ViewModelProperty =
        BindableProperty.Create(nameof(ViewModel), typeof(MainViewModel), typeof(EvalGraphView),
            propertyChanged: OnViewModelChanged);

    public MainViewModel? ViewModel
    {
        get => (MainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public event Action<int>? PlySelected;

    public EvalGraphView()
    {
        EnableTouchEvents = true;
    }

    static void OnViewModelChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var view = (EvalGraphView)bindable;
        if (oldValue is MainViewModel oldVm)
            oldVm.PropertyChanged -= view.OnVmPropertyChanged;
        if (newValue is MainViewModel newVm)
            newVm.PropertyChanged += view.OnVmPropertyChanged;
    }

    void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EvalPoints)
            or nameof(MainViewModel.ViewingPly) or nameof(MainViewModel.Theme)
            or nameof(MainViewModel.BoardState))
            Repaint();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null && ViewModel is { } vm)
            vm.PropertyChanged -= OnVmPropertyChanged;
    }

    protected override void OnTouch(SKTouchEventArgs e)
    {
        base.OnTouch(e);
        if (e.ActionType != SKTouchAction.Pressed || ViewModel is null)
            return;
        var vm = ViewModel;
        if (vm.EvalPoints.Count < 2)
            return;
        var maxPly = vm.EvalPoints.Count - 1;
        var w = (float)CanvasSize.Width;
        if (w <= 1f)
            return;
        const float pad = 8f;
        var x = Math.Clamp(e.Location.X, pad, w - pad);
        var ply = (int)Math.Round((x - pad) / Math.Max(1f, w - pad * 2f) * maxPly);
        e.Handled = true;
        PlySelected?.Invoke(Math.Clamp(ply, 0, maxPly));
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var w = e.Info.Width;
        var h = e.Info.Height;
        canvas.Clear(SKColors.Transparent);
        if (w <= 4 || h <= 4)
            return;

        var vm = ViewModel;
        var theme = vm?.Theme;
        var card = theme is null ? SKColor.Parse("#151528") : SKColor.Parse(theme.Card);
        var border = theme is null ? SKColor.Parse("#2c2c48") : SKColor.Parse(theme.Border);
        var muted = theme is null ? SKColors.Gray : SKColor.Parse(theme.Muted);
        var accent = theme is null ? SKColors.LimeGreen : SKColor.Parse(theme.Accent);
        var whiteArea = theme is null ? SKColors.White : SKColor.Parse(theme.EvalWhite);
        var blackArea = theme is null ? SKColors.Black : SKColor.Parse(theme.EvalBlack);
        var secondary = theme is null ? SKColors.DimGray : SKColor.Parse(theme.Secondary);

        var radius = Math.Min(8f, h * 0.2f);
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = card };
        canvas.DrawRoundRect(new SKRect(0, 0, w, h), radius, radius, fill);
        using var stroke = new SKPaint
        {
            Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeWidth = 1.4f, Color = border,
        };
        canvas.DrawRoundRect(new SKRect(0.7f, 0.7f, w - 0.7f, h - 0.7f), radius, radius, stroke);

        const float padX = 8f;
        const float padY = 6f;
        var plotW = Math.Max(1f, w - padX * 2f);
        var plotH = Math.Max(1f, h - padY * 2f);
        var mid = padY + plotH / 2f;

        // Baseline + quarter guide lines.
        stroke.StrokeWidth = 1f;
        stroke.Color = muted.WithAlpha(115);
        canvas.DrawLine(padX, mid, padX + plotW, mid, stroke);
        stroke.Color = muted.WithAlpha(42);
        canvas.DrawLine(padX, mid - plotH * 0.25f, padX + plotW, mid - plotH * 0.25f, stroke);
        canvas.DrawLine(padX, mid + plotH * 0.25f, padX + plotW, mid + plotH * 0.25f, stroke);

        var points = vm?.EvalPoints ?? Array.Empty<EvalPoint>();
        if (points.Count < 2)
        {
            using var emptyFont = new SKFont(ConsolasFace, Math.Clamp(h * 0.18f, 9f, 12f));
            using var emptyPaint = new SKPaint { Color = muted, IsAntialias = true };
            canvas.DrawText("No eval data yet", w / 2f, h / 2f + emptyFont.Size * 0.35f,
                SKTextAlign.Center, emptyFont, emptyPaint);
            return;
        }

        var maxPly = points.Count - 1;
        float X(int i) => padX + plotW * i / maxPly;
        float Y(double v) => mid - (float)Math.Clamp(v, -1.0, 1.0) * (plotH * 0.44f);

        using var curve = new SKPath();
        for (var i = 0; i < points.Count; i++)
        {
            var px = X(i);
            var py = Y(points[i].Value);
            if (i == 0) curve.MoveTo(px, py);
            else curve.LineTo(px, py);
        }
        using var area = new SKPath();
        area.MoveTo(X(0), mid);
        for (var i = 0; i < points.Count; i++)
            area.LineTo(X(i), Y(points[i].Value));
        area.LineTo(X(maxPly), mid);
        area.Close();

        canvas.Save();
        canvas.ClipRect(new SKRect(padX, 0, padX + plotW, mid));
        fill.Color = whiteArea.WithAlpha(145);
        canvas.DrawPath(area, fill);
        canvas.Restore();
        canvas.Save();
        canvas.ClipRect(new SKRect(padX, mid, padX + plotW, h));
        fill.Color = (theme?.Dark == true ? secondary : blackArea).WithAlpha(150);
        canvas.DrawPath(area, fill);
        canvas.Restore();

        using var curveStroke = new SKPaint
        {
            Style = SKPaintStyle.Stroke, IsAntialias = true,
            StrokeWidth = Math.Max(1.5f, h * 0.032f), Color = accent,
            StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
        };
        canvas.DrawPath(curve, curveStroke);

        // Subtle move-quality markers (Inaccuracy / Mistake / Blunder) on the curve.
        var qualities = vm?.MoveQualities;
        if (qualities is not null && qualities.Count > 0)
        {
            var dotR = Math.Max(2.2f, h * 0.044f);
            for (var i = 0; i < qualities.Count && i + 1 < points.Count; i++)
            {
                var q = qualities[i];
                if (q == MoveQuality.Normal) continue;
                fill.Color = q switch
                {
                    MoveQuality.Blunder => SKColor.Parse("#ef4444"),
                    MoveQuality.Mistake => SKColor.Parse("#f97316"),
                    _ => SKColor.Parse("#eab308"),
                };
                canvas.DrawCircle(X(i + 1), Y(points[i + 1].Value), dotR, fill);
            }
        }

        var vp = Math.Clamp(vm?.ViewingPly ?? maxPly, 0, maxPly);
        var mx = X(vp);
        using var marker = new SKPaint
        {
            Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeWidth = 1.4f, Color = accent.WithAlpha(210),
        };
        canvas.DrawLine(mx, padY, mx, h - padY, marker);
        fill.Color = accent;
        canvas.DrawCircle(mx, Y(points[vp].Value), Math.Max(2.5f, h * 0.05f), fill);

        // Current eval tooltip near the marker (with move quality glyph if any).
        var qGlyph = vp > 0 && qualities is not null && vp - 1 < qualities.Count
            ? MoveClassifier.Glyph(qualities[vp - 1])
            : string.Empty;
        var tip = string.IsNullOrEmpty(qGlyph) ? points[vp].Tooltip : $"{points[vp].Tooltip} {qGlyph}";
        using var tipFont = new SKFont(ConsolasFace, Math.Clamp(h * 0.19f, 9f, 12f));
        using var tipPaint = new SKPaint { Color = accent, IsAntialias = true };
        var tipWidth = tip.Length * tipFont.Size * 0.62f;
        var tipX = Math.Clamp(mx + 5f, padX, Math.Max(padX, w - tipWidth - 4f));
        var tipY = Y(points[vp].Value) >= mid - 1f
            ? Math.Clamp(Y(points[vp].Value) - 4f, padY + tipFont.Size, h - padY)
            : Math.Clamp(Y(points[vp].Value) + tipFont.Size + 3f, padY + tipFont.Size, h - padY);
        canvas.DrawText(tip, tipX, tipY, SKTextAlign.Left, tipFont, tipPaint);
    }
}
