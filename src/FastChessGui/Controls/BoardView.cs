using FastChessGui.Art;
using FastChessGui.Models;
using FastChessGui.Themes;
using FastChessGui.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// 2D board: themed squares, coordinates, last-move + selection highlight,
// Cburnett-style glyphs (Unicode until the SVG art is wired to SkiaSharp).
// Orientation is fixed unless the VM is flipped; moves never flip it.
public class BoardView : SKCanvasView
{
    public static readonly BindableProperty ViewModelProperty =
        BindableProperty.Create(nameof(ViewModel), typeof(MainViewModel), typeof(BoardView));

    public MainViewModel? ViewModel
    {
        get => (MainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public BoardView()
    {
        EnableTouchEvents = true;
    }

    readonly PieceArt art = new();
    string? pressSquare;

    public event Action<string>? SquareTapped;
    public event Action<string, string>? MoveDropped;

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(ViewModel) && ViewModel is not null)
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.State) or nameof(MainViewModel.Theme)
                    or nameof(MainViewModel.Flipped) or nameof(MainViewModel.Selected)
                    or nameof(MainViewModel.LegalMoves) or nameof(MainViewModel.InCheck)
                    or nameof(MainViewModel.ViewingPly) or nameof(MainViewModel.BoardState))
                    InvalidateSurface();
            };
    }

    protected override void OnTouch(SKTouchEventArgs e)
    {
        base.OnTouch(e);
        if (ViewModel is null)
            return;
        if (e.ActionType == SKTouchAction.Pressed)
        {
            e.Handled = true;
            pressSquare = PointToSquare(e.Location);
            return;
        }
        if (e.ActionType == SKTouchAction.Cancelled)
        {
            e.Handled = true;
            pressSquare = null;
            return;
        }
        if (e.ActionType is SKTouchAction.Released)
        {
            e.Handled = true;
            var from = pressSquare;
            pressSquare = null;
            if (from is null)
                return;
            var to = PointToSquare(e.Location);
            if (to is not null && to != from)
                MoveDropped?.Invoke(from, to);
            else if (to == from)
                SquareTapped?.Invoke(from);
        }
    }

    string? PointToSquare(SKPoint p)
    {
        var size = Math.Min(CanvasSize.Width, CanvasSize.Height);
        var ox = (CanvasSize.Width - size) / 2;
        var oy = (CanvasSize.Height - size) / 2;
        var sq = size / 8;
        var x = (int)((p.X - ox) / sq);
        var y = (int)((p.Y - oy) / sq);
        if (x is < 0 or > 7 || y is < 0 or > 7)
            return null;
        var flipped = ViewModel?.Flipped ?? false;
        var file = flipped ? 7 - x : x;
        var rank = flipped ? y : 7 - y;
        return GameState.SquareName(GameState.Square(file, rank));
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var vm = ViewModel;
        var theme = vm?.Theme;
        canvas.Clear(theme is null ? SKColors.Black : SKColor.Parse(theme.Background));

        var size = Math.Min(e.Info.Width, e.Info.Height);
        var ox = (e.Info.Width - size) / 2;
        var oy = (e.Info.Height - size) / 2;
        var sq = size / 8f;
        var flipped = vm?.Flipped ?? false;
        var light = theme is null ? SKColors.Beige : SKColor.Parse(theme.LightSquare);
        var dark = theme is null ? SKColors.SaddleBrown : SKColor.Parse(theme.DarkSquare);
        var lastMove = theme is null ? SKColors.Yellow : SKColor.Parse(theme.LastMove);
        var muted = theme is null ? SKColors.Gray : SKColor.Parse(theme.Muted);

        var lastFrom = -1;
        var lastTo = -1;
        string? lastUci = null;
        if (vm?.BoardState is not null)
        {
            var ply = vm.ViewingPly;
            if (ply > 0 && ply <= vm.BoardState.History.Count)
                lastUci = vm.BoardState.History[ply - 1].Uci;
        }
        else if (vm?.State.Moves.Count > 0)
        {
            lastUci = vm.State.Moves[^1];
        }
        if (lastUci is { Length: >= 4 })
        {
            lastFrom = GameState.Square(lastUci[..2]);
            lastTo = GameState.Square(lastUci.Substring(2, 2));
        }
        var selected = -1;
        if (vm?.Selected is not null)
            selected = GameState.Square(vm.Selected);

        var kingInCheck = -1;
        if (vm is not null && vm.InCheck && !vm.IsViewingHistory)
        {
            for (var i = 0; i < 64; i++)
            {
                var p = vm.State[i % 8, i / 8];
                if (p is not null && p.Kind == PieceKind.King && p.Side == vm.State.SideToMove)
                {
                    kingInCheck = i;
                    break;
                }
            }
        }

        using var fill = new SKPaint { Style = SKPaintStyle.Fill };
        for (var file = 0; file < 8; file++)
        {
            for (var rank = 0; rank < 8; rank++)
            {
                var df = flipped ? 7 - file : file;
                var dr = flipped ? rank : 7 - rank;
                var idx = GameState.Square(file, rank);
                fill.Color = (file + rank) % 2 == 0 ? dark : light;
                canvas.DrawRect(ox + df * sq, oy + dr * sq, sq, sq, fill);
                if (idx == lastFrom || idx == lastTo)
                {
                    fill.Color = lastMove.WithAlpha(110);
                    canvas.DrawRect(ox + df * sq, oy + dr * sq, sq, sq, fill);
                }
                if (idx == selected)
                {
                    fill.Color = lastMove.WithAlpha(190);
                    canvas.DrawRect(ox + df * sq, oy + dr * sq, sq, sq, fill);
                }
                if (idx == kingInCheck)
                {
                    fill.Color = SKColor.Parse("#e05555").WithAlpha(140);
                    canvas.DrawRect(ox + df * sq, oy + dr * sq, sq, sq, fill);
                }
            }
        }

        // Rank/file coordinates in the outer corners.
        using var coord = new SKPaint
        {
            Color = muted,
            TextSize = sq * 0.20f,
            TextAlign = SKTextAlign.Center,
            IsAntialias = true,
        };
        for (var f = 0; f < 8; f++)
        {
            var df = flipped ? 7 - f : f;
            var letter = ((char)('a' + f)).ToString();
            canvas.DrawText(letter, ox + df * sq + sq - sq * 0.14f, oy + size - sq * 0.08f, coord);
        }
        for (var r = 0; r < 8; r++)
        {
            var dr = flipped ? r : 7 - r;
            canvas.DrawText((r + 1).ToString(), ox + sq * 0.10f, oy + dr * sq + sq * 0.24f, coord);
        }

        if (vm is not null)
        {
            for (var i = 0; i < 64; i++)
            {
                var piece = PieceAt(vm, i);
                if (piece is null)
                    continue;
                var file = i % 8;
                var rank = i / 8;
                var df = flipped ? 7 - file : file;
                var dr = flipped ? rank : 7 - rank;
                var pad = sq * 0.05f;
                try
                {
                    var img = art.Get(piece, Math.Max(16, (int)sq));
                    canvas.DrawImage(img, new SKRect(
                        ox + df * sq + pad, oy + dr * sq + pad,
                        ox + df * sq + sq - pad, oy + dr * sq + sq - pad));
                }
                catch
                {
                    DrawGlyph(canvas, piece, ox + df * sq + sq / 2, oy + dr * sq + sq / 2, sq);
                }
            }
        }

        // Legal-move indicators: dots on empty targets, rings on captures.
        if (vm is not null && vm.Selected is not null && !vm.IsViewingHistory)
        {
            using var dot = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = lastMove.WithAlpha(180) };
            using var ring = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = sq * 0.06f, IsAntialias = true, Color = lastMove.WithAlpha(190) };
            foreach (var move in vm.LegalMoves)
            {
                if (move.Length < 4 || !move.StartsWith(vm.Selected, StringComparison.Ordinal))
                    continue;
                var to = GameState.Square(move.Substring(2, 2));
                var file = to % 8;
                var rank = to / 8;
                var df = flipped ? 7 - file : file;
                var dr = flipped ? rank : 7 - rank;
                var cx = ox + df * sq + sq / 2;
                var cy = oy + dr * sq + sq / 2;
                if (vm.State[file, rank] is null)
                    canvas.DrawCircle(cx, cy, sq * 0.14f, dot);
                else
                    canvas.DrawCircle(cx, cy, sq * 0.40f, ring);
            }
        }
    }

    static void DrawGlyph(SKCanvas canvas, Piece piece, float cx, float cy, float sq)
    {
        var face = SKTypeface.FromFamilyName("Segoe UI Symbol") ?? SKTypeface.Default;
        using var glyph = new SKPaint
        {
            Typeface = face,
            TextSize = sq * 0.74f,
            TextAlign = SKTextAlign.Center,
            IsAntialias = true,
        };
        using var edge = new SKPaint
        {
            Typeface = face,
            TextSize = sq * 0.74f,
            TextAlign = SKTextAlign.Center,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = sq * 0.03f,
        };
        var text = Glyph(piece);
        var bounds = default(SKRect);
        glyph.MeasureText(text, ref bounds);
        var y = cy - bounds.Top - bounds.Height / 2;
        if (piece.Side == Side.White)
        {
            edge.Color = SKColors.Black.WithAlpha(220);
            glyph.Color = SKColors.White;
        }
        else
        {
            edge.Color = SKColors.White.WithAlpha(200);
            glyph.Color = SKColors.Black;
        }
        canvas.DrawText(text, cx, y, edge);
        canvas.DrawText(text, cx, y, glyph);
    }

    static Piece? PieceAt(MainViewModel vm, int index) =>
        vm.State[index % 8, index / 8];

    static string Glyph(Piece piece) => (piece.Side, piece.Kind) switch
    {
        (Side.White, PieceKind.King) => "\u2654",
        (Side.White, PieceKind.Queen) => "\u2655",
        (Side.White, PieceKind.Rook) => "\u2656",
        (Side.White, PieceKind.Bishop) => "\u2657",
        (Side.White, PieceKind.Knight) => "\u2658",
        (Side.White, PieceKind.Pawn) => "\u2659",
        (Side.Black, PieceKind.King) => "\u265A",
        (Side.Black, PieceKind.Queen) => "\u265B",
        (Side.Black, PieceKind.Rook) => "\u265C",
        (Side.Black, PieceKind.Bishop) => "\u265D",
        (Side.Black, PieceKind.Knight) => "\u265E",
        _ => "\u265F",
    };
}
