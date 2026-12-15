using FastChessGui.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Slim vertical eval bar. White share follows the logistic curve
// 1 / (1 + 10^(-cp/400)); mate for the side to move fills the bar.
public class EvalBarView : SKCanvasView
{
    public static readonly BindableProperty ViewModelProperty =
        BindableProperty.Create(nameof(ViewModel), typeof(MainViewModel), typeof(EvalBarView));

    public MainViewModel? ViewModel
    {
        get => (MainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(ViewModel) && ViewModel is not null)
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.EvalText))
                    InvalidateSurface();
            };
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var theme = ViewModel?.Theme;
        var black = theme is null ? SKColors.Black : SKColor.Parse(theme.EvalBlack);
        var white = theme is null ? SKColors.White : SKColor.Parse(theme.EvalWhite);
        var accent = theme is null ? SKColors.Gold : SKColor.Parse(theme.Accent);

        var w = e.Info.Width;
        var h = e.Info.Height;
        using var fill = new SKPaint { Style = SKPaintStyle.Fill };
        fill.Color = black;
        canvas.DrawRect(0, 0, w, h, fill);
        var share = WhiteShare(ViewModel?.EvalText);
        var whiteTop = h * (1 - (float)share);
        fill.Color = white;
        canvas.DrawRect(0, whiteTop, w, h - whiteTop, fill);
        using var marker = new SKPaint { Style = SKPaintStyle.Fill, Color = accent };
        canvas.DrawRect(0, whiteTop - 2, w, 4, marker);
    }

    internal static double WhiteShare(string? eval)
    {
        if (string.IsNullOrWhiteSpace(eval))
            return 0.5;
        eval = eval.Trim();
        if (eval.StartsWith('#'))
        {
            // #3 (mate for White) fills white; #-2 fills black.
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
