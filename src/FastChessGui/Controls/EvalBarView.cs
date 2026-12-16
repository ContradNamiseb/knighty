using FastChessGui.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Slim vertical eval bar, themed with border and top/bottom numeric readouts.
// Default orientation: White at the bottom (matches board). When the board is
// flipped, White moves to the top so the bottom always matches the bottom player.
public class EvalBarView : SKCanvasView
{
    static readonly SKTypeface ConsolasFace = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;

    public static readonly BindableProperty ViewModelProperty =
        BindableProperty.Create(nameof(ViewModel), typeof(MainViewModel), typeof(EvalBarView),
            propertyChanged: OnViewModelChanged);

    public MainViewModel? ViewModel
    {
        get => (MainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    static void OnViewModelChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var view = (EvalBarView)bindable;
        if (oldValue is MainViewModel oldVm)
            oldVm.PropertyChanged -= view.OnVmPropertyChanged;
        if (newValue is MainViewModel newVm)
            newVm.PropertyChanged += view.OnVmPropertyChanged;
    }

    void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EvalText)
            or nameof(MainViewModel.Flipped) or nameof(MainViewModel.Theme))
            InvalidateSurface();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null && ViewModel is { } vm)
            vm.PropertyChanged -= OnVmPropertyChanged;
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var vm = ViewModel;
        var theme = vm?.Theme;
        var black = theme is null ? SKColor.Parse("#0b0b10") : SKColor.Parse(theme.EvalBlack);
        var white = theme is null ? SKColor.Parse("#f4f6ec") : SKColor.Parse(theme.EvalWhite);
        var accent = theme is null ? SKColors.Gold : SKColor.Parse(theme.Accent);
        var border = theme is null ? SKColors.DimGray : SKColor.Parse(theme.Border);
        var flipped = vm?.Flipped ?? false;
        var eval = vm?.EvalText ?? "+0.00";

        var w = e.Info.Width;
        var h = e.Info.Height;
        using var fill = new SKPaint { Style = SKPaintStyle.Fill };
        fill.Color = black;
        canvas.DrawRect(0, 0, w, h, fill);

        var share = (float)WhiteShare(eval);
        var whiteHeight = h * share;
        var whiteTop = flipped ? 0 : h - whiteHeight;
        fill.Color = white;
        canvas.DrawRect(0, whiteTop, w, whiteHeight, fill);

        // Border + marker at the dividing line (accent).
        using var borderPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = border,
            IsAntialias = true,
        };
        canvas.DrawRect(1, 1, w - 2, h - 2, borderPaint);
        using var marker = new SKPaint { Style = SKPaintStyle.Fill, Color = accent };
        // flipped: white fills [0, whiteHeight], so the divider is at whiteHeight;
        // unflipped: white fills [whiteTop, h], so the divider is at whiteTop.
        canvas.DrawRect(0, (flipped ? whiteHeight : whiteTop) - 2, w, 4, marker);

        // Numeric readouts: top from the top player's POV, bottom from bottom's.
        var topIsWhite = flipped;
        var bottomIsWhite = !flipped;
        var topText = topIsWhite ? eval : NegateEval(eval);
        var bottomText = bottomIsWhite ? eval : NegateEval(eval);
        using var text = new SKPaint { IsAntialias = true };
        using var font = new SKFont(ConsolasFace, Math.Min(11f, w * 0.27f));
        var baselineTop = 14f;
        text.Color = topIsWhite ? black : white;
        canvas.DrawText(topText, w / 2f, baselineTop, SKTextAlign.Center, font, text);
        text.Color = bottomIsWhite ? black : white;
        canvas.DrawText(bottomText, w / 2f, h - 6, SKTextAlign.Center, font, text);
    }

    static string NegateEval(string eval)
    {
        eval = eval.Trim();
        if (eval.StartsWith('#'))
            return eval.StartsWith("#-") ? "#" + eval[2..] : "#-" + eval[1..];
        if (eval.StartsWith('-')) return "+" + eval[1..];
        if (eval.StartsWith('+')) return "-" + eval[1..];
        return eval;
    }

    internal static double WhiteShare(string? eval)
    {
        if (string.IsNullOrWhiteSpace(eval))
            return 0.5;
        eval = eval.Trim();
        if (eval.StartsWith('#'))
        {
            var mate = eval[1..];
            if (mate.StartsWith('-'))
                return 0.0;
            return int.TryParse(mate, out var m) && m != 0 ? 1.0 : 0.5;
        }
        var sign = eval.StartsWith('-') ? -1 : 1;
        var body = eval.TrimStart('+', '-');
        var parts = body.Split('.');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var pawns) || !int.TryParse(parts[1], out var centis))
            return 0.5;
        var cp = sign * (pawns * 100 + centis);
        return 1.0 / (1.0 + Math.Pow(10.0, -cp / 400.0));
    }
}
