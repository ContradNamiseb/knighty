using FastChessGui.Art;
using FastChessGui.Models;
using FastChessGui.Themes;
using FastChessGui.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Arena-style 2D board: themed frame with outer gutter coordinates, Cburnett
// piece art, legal-move dots/rings, last-move + check highlights, PV arrows,
// click-to-move and live drag preview. Orientation only changes via VM.Flip().
public class BoardView : RepaintableCanvasView
{
    static readonly SKTypeface SymbolFace = SKTypeface.FromFamilyName("Segoe UI Symbol") ?? SKTypeface.Default;

    public static readonly BindableProperty ViewModelProperty =
        BindableProperty.Create(nameof(ViewModel), typeof(MainViewModel), typeof(BoardView),
            propertyChanged: OnViewModelChanged);

    public MainViewModel? ViewModel
    {
        get => (MainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public event Action<string>? SquareTapped;
    public event Action<string, string>? MoveDropped;
    public event Action? RightClicked;

    public BoardAnnotations Annotations { get; } = new();

    public void ClearAnnotations()
    {
        if (Annotations.Clear())
            Repaint();
    }

    PieceArt? art = new();
    string? pressSquare;
    SKPoint pressPoint;
    bool dragging;
    SKPoint dragPoint;
    string? dragSquare;
    string? rightPressSquare;
    string? rightHoverSquare;
    bool rightHadPremove;
    AnnotationColor rightActiveArrowColor = AnnotationColor.Orange;

    public BoardView()
    {
        EnableTouchEvents = true;
    }

    struct Geo
    {
        public float Ox, Oy, Board, Sq, Gutter;

        public static Geo From(float width, float height)
        {
            var total = Math.Min(width, height);
            var gutter = total * 0.048f;
            var board = total - gutter * 2;
            return new Geo
            {
                Gutter = gutter,
                Board = board,
                Sq = board / 8f,
                Ox = (width - total) / 2f + gutter,
                Oy = (height - total) / 2f + gutter,
            };
        }
    }

    static void OnViewModelChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var view = (BoardView)bindable;
        if (oldValue is MainViewModel oldVm)
            oldVm.PropertyChanged -= view.OnVmPropertyChanged;
        if (newValue is MainViewModel newVm)
            newVm.PropertyChanged += view.OnVmPropertyChanged;
    }

    void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.State) or nameof(MainViewModel.Theme)
            or nameof(MainViewModel.Flipped) or nameof(MainViewModel.Selected)
            or nameof(MainViewModel.ViewingPly) or nameof(MainViewModel.Arrows)
            or nameof(MainViewModel.PremoveFrom) or nameof(MainViewModel.PremoveTo))
            Repaint();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null)
        {
            if (ViewModel is { } vm)
                vm.PropertyChanged -= OnVmPropertyChanged;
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
        if (ViewModel is null)
            return;
        if (e.DeviceType == SKTouchDeviceType.Mouse && e.MouseButton != SKMouseButton.Left)
        {
            if (e.MouseButton == SKMouseButton.Right)
                HandleRightMouse(e);
            return;
        }
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed:
                e.Handled = true;
                if (Annotations.Clear())
                    Repaint();
                pressSquare = PointToSquare(e.Location);
                pressPoint = e.Location;
                dragging = false;
                dragSquare = null;
                break;
            case SKTouchAction.Moved:
                if (pressSquare is null) return;
                e.Handled = true;
                var dx = e.Location.X - pressPoint.X;
                var dy = e.Location.Y - pressPoint.Y;
                if (!dragging && (dx * dx + dy * dy) > 36f && ViewModel.State[pressSquare] is not null)
                {
                    dragging = true;
                    dragSquare = pressSquare;
                }
                if (dragging)
                {
                    dragPoint = e.Location;
                    Repaint();
                }
                break;
            case SKTouchAction.Released:
                e.Handled = true;
                var from = pressSquare;
                pressSquare = null;
                dragging = false;
                dragSquare = null;
                if (from is null) { Repaint(); return; }
                var to = PointToSquare(e.Location);
                if (to is not null && to != from && ViewModel.State[from] is not null)
                    MoveDropped?.Invoke(from, to);
                else if (to is not null)
                    SquareTapped?.Invoke(to);
                Repaint();
                break;
            case SKTouchAction.Cancelled:
                e.Handled = true;
                pressSquare = null;
                dragging = false;
                dragSquare = null;
                Repaint();
                break;
        }
    }

    void HandleRightMouse(SKTouchEventArgs e)
    {
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed:
                e.Handled = true;
                rightHadPremove = ViewModel?.PremoveFrom is not null;
                if (rightHadPremove)
                    RightClicked?.Invoke();
                rightPressSquare = PointToSquare(e.Location);
                rightHoverSquare = rightPressSquare;
                rightActiveArrowColor = CurrentAnnotationColor(forSquare: false);
                break;
            case SKTouchAction.Moved:
                if (rightPressSquare is null) return;
                e.Handled = true;
                var hover = PointToSquare(e.Location);
                var col = CurrentAnnotationColor(forSquare: false);
                if (hover != rightHoverSquare || col != rightActiveArrowColor)
                {
                    rightHoverSquare = hover;
                    rightActiveArrowColor = col;
                    Repaint();
                }
                break;
            case SKTouchAction.Released:
                e.Handled = true;
                var from = rightPressSquare;
                var hadPremove = rightHadPremove;
                rightPressSquare = null;
                rightHoverSquare = null;
                rightHadPremove = false;
                if (from is null) { Repaint(); return; }
                var to = PointToSquare(e.Location);
                if (to is not null && to != from)
                    Annotations.ToggleArrow(from, to, CurrentAnnotationColor(forSquare: false));
                else if (to is not null && !hadPremove)
                    Annotations.ToggleSquare(to, CurrentAnnotationColor(forSquare: true));
                Repaint();
                break;
            case SKTouchAction.Cancelled:
                e.Handled = true;
                rightPressSquare = null;
                rightHoverSquare = null;
                rightHadPremove = false;
                Repaint();
                break;
        }
    }

#if WINDOWS
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetKeyState(int nVirtKey);

    static AnnotationColor CurrentAnnotationColor(bool forSquare)
    {
        var shift = (GetKeyState(0x10) & 0x8000) != 0;
        var ctrl = (GetKeyState(0x11) & 0x8000) != 0;
        var alt = (GetKeyState(0x12) & 0x8000) != 0;
        if (shift) return AnnotationColor.Green;
        if (alt) return AnnotationColor.Blue;
        if (ctrl) return forSquare ? AnnotationColor.Orange : AnnotationColor.Red;
        return forSquare ? AnnotationColor.Red : AnnotationColor.Orange;
    }
#else
    static AnnotationColor CurrentAnnotationColor(bool forSquare) =>
        forSquare ? AnnotationColor.Red : AnnotationColor.Orange;
#endif

    string? PointToSquare(SKPoint p)
    {
        var g = Geo.From((float)CanvasSize.Width, (float)CanvasSize.Height);
        var x = (int)Math.Floor((p.X - g.Ox) / g.Sq);
        var y = (int)Math.Floor((p.Y - g.Oy) / g.Sq);
        if (x is < 0 or > 7 || y is < 0 or > 7)
            return null;
        var flipped = ViewModel?.Flipped ?? false;
        var file = flipped ? 7 - x : x;
        var rank = flipped ? y : 7 - y;
        return GameState.SquareName(GameState.Square(file, rank));
    }

    static SKPoint SquareCenter(string square, Geo g, bool flipped)
    {
        var idx = GameState.Square(square);
        var file = idx % 8;
        var rank = idx / 8;
        var df = flipped ? 7 - file : file;
        var dr = flipped ? rank : 7 - rank;
        return new SKPoint(g.Ox + df * g.Sq + g.Sq / 2f, g.Oy + dr * g.Sq + g.Sq / 2f);
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        var vm = ViewModel;
        var theme = vm?.Theme;
        canvas.Clear(theme is null ? SKColors.Black : SKColor.Parse(theme.Background));

        var g = Geo.From(e.Info.Width, e.Info.Height);
        var flipped = vm?.Flipped ?? false;
        var light = theme is null ? SKColors.Beige : SKColor.Parse(theme.LightSquare);
        var dark = theme is null ? SKColors.SaddleBrown : SKColor.Parse(theme.DarkSquare);
        var lastMove = theme is null ? SKColors.Yellow : SKColor.Parse(theme.LastMove);
        var muted = theme is null ? SKColors.Gray : SKColor.Parse(theme.Muted);
        var border = theme is null ? SKColors.DimGray : SKColor.Parse(theme.Border);
        var accent = theme is null ? SKColors.Gold : SKColor.Parse(theme.Accent);

        // Rounded dark frame behind board + gutter.
        using (var frame = new SKPaint { Color = border, Style = SKPaintStyle.Fill, IsAntialias = true })
        {
            var outer = SKRect.Inflate(new SKRect(g.Ox, g.Oy, g.Ox + g.Board, g.Oy + g.Board),
                g.Gutter * 0.85f, g.Gutter * 0.85f);
            canvas.DrawRoundRect(outer, g.Sq * 0.12f, g.Sq * 0.12f, frame);
        }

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
        var lastFrom = lastUci is { Length: >= 4 } ? GameState.Square(lastUci[..2]) : -1;
        var lastTo = lastUci is { Length: >= 4 } ? GameState.Square(lastUci.Substring(2, 2)) : -1;
        var selected = vm?.Selected is not null ? GameState.Square(vm.Selected) : -1;
        var premoveFrom = vm?.PremoveFrom is not null ? GameState.Square(vm.PremoveFrom) : -1;
        var premoveTo = vm?.PremoveTo is not null ? GameState.Square(vm.PremoveTo) : -1;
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

        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
        for (var file = 0; file < 8; file++)
        {
            for (var rank = 0; rank < 8; rank++)
            {
                var df = flipped ? 7 - file : file;
                var dr = flipped ? rank : 7 - rank;
                var idx = GameState.Square(file, rank);
                var rect = new SKRect(g.Ox + df * g.Sq, g.Oy + dr * g.Sq,
                    g.Ox + (df + 1) * g.Sq, g.Oy + (dr + 1) * g.Sq);
                fill.Color = (file + rank) % 2 == 0 ? dark : light;
                canvas.DrawRect(rect, fill);
                if (idx == lastFrom || idx == lastTo)
                {
                    fill.Color = lastMove.WithAlpha(110);
                    canvas.DrawRect(rect, fill);
                }
                if (idx == selected)
                {
                    fill.Color = lastMove.WithAlpha(190);
                    canvas.DrawRect(rect, fill);
                }
                if (idx == premoveFrom || idx == premoveTo)
                {
                    fill.Color = SKColor.Parse("#3b82f6").WithAlpha(135);
                    canvas.DrawRect(rect, fill);
                }
                if (Annotations.Highlights.Count > 0)
                {
                    var sqName = GameState.SquareName(idx);
                    for (var h = 0; h < Annotations.Highlights.Count; h++)
                    {
                        if (Annotations.Highlights[h].Square == sqName)
                        {
                            fill.Color = ToSkColor(Annotations.Highlights[h].Color).WithAlpha(145);
                            canvas.DrawRect(rect, fill);
                            break;
                        }
                    }
                }
                if (idx == kingInCheck)
                {
                    fill.Color = SKColor.Parse("#e05555").WithAlpha(145);
                    canvas.DrawRect(rect, fill);
                }
            }
        }

        // Outer gutter coordinates (flip with board, never overlap pieces).
        using var coord = new SKPaint { Color = muted, IsAntialias = true };
        using var coordFont = new SKFont(SKTypeface.Default, g.Sq * 0.22f);
        for (var dc = 0; dc < 8; dc++)
        {
            var file = flipped ? 7 - dc : dc;
            var letter = ((char)('a' + file)).ToString();
            canvas.DrawText(letter,
                g.Ox + dc * g.Sq + g.Sq * 0.80f,
                g.Oy + g.Board + g.Gutter * 0.72f, SKTextAlign.Center, coordFont, coord);
        }
        for (var dr = 0; dr < 8; dr++)
        {
            var label = flipped ? (dr + 1).ToString() : (8 - dr).ToString();
            canvas.DrawText(label,
                g.Ox - g.Gutter * 0.55f,
                g.Oy + dr * g.Sq + g.Sq * 0.32f, SKTextAlign.Center, coordFont, coord);
        }

        // Pieces (skip the origin square while a drag is in flight).
        if (vm is not null)
        {
            art ??= new PieceArt();
            var dragOrigin = dragging ? dragSquare : null;
            for (var i = 0; i < 64; i++)
            {
                var piece = vm.State[i % 8, i / 8];
                if (piece is null) continue;
                var sqName = GameState.SquareName(i);
                if (sqName == dragOrigin) continue;
                var file = i % 8;
                var rank = i / 8;
                var df = flipped ? 7 - file : file;
                var dr = flipped ? rank : 7 - rank;
                var pad = g.Sq * 0.05f;
                DrawPiece(canvas, art, piece,
                    new SKRect(g.Ox + df * g.Sq + pad, g.Oy + dr * g.Sq + pad,
                        g.Ox + (df + 1) * g.Sq - pad, g.Oy + (dr + 1) * g.Sq - pad), g.Sq);
            }
        }

        // Legal-move indicators: dots on empty targets, capture rings.
        if (vm is not null && vm.Selected is not null && !vm.IsViewingHistory)
        {
            using var dot = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = lastMove.WithAlpha(180) };
            using var ring = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = g.Sq * 0.06f, IsAntialias = true, Color = lastMove.WithAlpha(190) };
            foreach (var move in vm.LegalMoves)
            {
                if (move.Length < 4 || !move.StartsWith(vm.Selected, StringComparison.Ordinal)) continue;
                var to = GameState.Square(move.Substring(2, 2));
                var file = to % 8;
                var rank = to / 8;
                var center = SquareCenter(GameState.SquareName(to), g, flipped);
                if (vm.State[file, rank] is null)
                    canvas.DrawCircle(center, g.Sq * 0.14f, dot);
                else
                    canvas.DrawCircle(center, g.Sq * 0.40f, ring);
            }
        }

        // Drag hover: highlight hovered legal target; draw lifted piece + shadow.
        if (dragging && dragSquare is not null && vm is not null)
        {
            var hover = PointToSquare(dragPoint);
            if (hover is not null && hover != dragSquare &&
                vm.LegalMoves.Any(m => m.Length >= 4 && m.StartsWith(dragSquare, StringComparison.Ordinal) &&
                                       m.Substring(2, 2) == hover))
            {
                var center = SquareCenter(hover, g, flipped);
                using var hoverFill = new SKPaint { Color = accent.WithAlpha(90), Style = SKPaintStyle.Fill };
                canvas.DrawCircle(center, g.Sq * 0.46f, hoverFill);
                using var hoverRing = new SKPaint { Color = accent.WithAlpha(220), Style = SKPaintStyle.Stroke, StrokeWidth = g.Sq * 0.07f, IsAntialias = true };
                canvas.DrawCircle(center, g.Sq * 0.43f, hoverRing);
            }
            var dragIdx = GameState.Square(dragSquare);
            var piece = vm.State[dragIdx % 8, dragIdx / 8];
            if (piece is not null)
            {
                art ??= new PieceArt();
                var size = g.Sq * 1.12f;
                using var shadow = new SKPaint { Color = SKColors.Black.WithAlpha(90), Style = SKPaintStyle.Fill, IsAntialias = true };
                canvas.DrawCircle(dragPoint.X + size * 0.06f, dragPoint.Y + size * 0.12f, size * 0.46f, shadow);
                DrawPiece(canvas, art, piece,
                    new SKRect(dragPoint.X - size / 2, dragPoint.Y - size / 2,
                        dragPoint.X + size / 2, dragPoint.Y + size / 2), g.Sq);
            }
        }

        // PV / best-move arrows (primary accent, secondary muted). MainViewModel.Arrows
        // filters to the currently viewed ply so scrubbing during live analysis shows
        // arrows for the analyzed ply without showing stale live-position arrows.
        if (vm is not null && vm.Arrows.Count > 0)
        {
            foreach (var arrow in vm.Arrows)
            {
                var color = arrow.IsPrimary ? accent.WithAlpha(190) : SKColor.Parse(theme?.Secondary ?? "#6366f1").WithAlpha(120);
                DrawArrow(canvas, g, flipped, arrow, color, arrow.IsPrimary ? 1.0f : 0.72f);
            }
        }

        // User-drawn GothamChess / Chess.com-style annotation arrows (always visible,
        // including while scrubbing history or analyzing).
        for (var i = 0; i < Annotations.Arrows.Count; i++)
        {
            var a = Annotations.Arrows[i];
            DrawAnnotationArrow(canvas, g, flipped, a.From, a.To, ToSkColor(a.Color).WithAlpha(210));
        }

        // Live preview arrow while right-dragging across squares.
        if (rightPressSquare is not null && rightHoverSquare is not null && rightHoverSquare != rightPressSquare)
        {
            DrawAnnotationArrow(canvas, g, flipped, rightPressSquare, rightHoverSquare,
                ToSkColor(rightActiveArrowColor).WithAlpha(165));
        }
    }

    static SKColor ToSkColor(AnnotationColor c) => c switch
    {
        AnnotationColor.Red => SKColor.Parse("#eb4d4b"),
        AnnotationColor.Green => SKColor.Parse("#22c55e"),
        AnnotationColor.Blue => SKColor.Parse("#3b82f6"),
        _ => SKColor.Parse("#f59e0b"),
    };

    static void DrawAnnotationArrow(SKCanvas canvas, Geo g, bool flipped, string fromSq, string toSq, SKColor color)
    {
        var from = SquareCenter(fromSq, g, flipped);
        var to = SquareCenter(toSq, g, flipped);
        var shaftW = g.Sq * 0.175f;
        var headLen = g.Sq * 0.42f;
        var headW = g.Sq * 0.48f;

        if (BoardAnnotations.IsKnightMove(fromSq, toSq))
        {
            // Authentic L-shaped knight arrow: travel 2 squares along the longer axis,
            // turn 90 degrees at the elbow square, then point into the destination.
            var dxAll = to.X - from.X;
            var dyAll = to.Y - from.Y;
            var elbow = MathF.Abs(dxAll) > MathF.Abs(dyAll)
                ? new SKPoint(to.X, from.Y)
                : new SKPoint(from.X, to.Y);

            var dx1 = elbow.X - from.X;
            var dy1 = elbow.Y - from.Y;
            var len1 = MathF.Sqrt(dx1 * dx1 + dy1 * dy1);
            var dx2 = to.X - elbow.X;
            var dy2 = to.Y - elbow.Y;
            var len2 = MathF.Sqrt(dx2 * dx2 + dy2 * dy2);
            if (len1 < 1f || len2 < 1f) return;

            var u1x = dx1 / len1; var u1y = dy1 / len1;
            var u2x = dx2 / len2; var u2y = dy2 / len2;

            var start = new SKPoint(from.X + u1x * g.Sq * 0.22f, from.Y + u1y * g.Sq * 0.22f);
            var tip = new SKPoint(to.X - u2x * g.Sq * 0.10f, to.Y - u2y * g.Sq * 0.10f);
            var headBase = new SKPoint(tip.X - u2x * headLen, tip.Y - u2y * headLen);

            using var strokePaint = new SKPaint
            {
                Color = color,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = shaftW,
                StrokeCap = SKStrokeCap.Butt,
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true,
            };
            using var shaftPath = new SKPath();
            shaftPath.MoveTo(start);
            shaftPath.LineTo(elbow);
            shaftPath.LineTo(headBase);
            canvas.DrawPath(shaftPath, strokePaint);

            var px = -u2y; var py = u2x;
            using var headPath = new SKPath();
            headPath.MoveTo(tip);
            headPath.LineTo(headBase.X + px * headW / 2f, headBase.Y + py * headW / 2f);
            headPath.LineTo(headBase.X - px * headW / 2f, headBase.Y - py * headW / 2f);
            headPath.Close();
            using var fillPaint = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(headPath, fillPaint);
            return;
        }

        // Bold straight arrow (Chess.com / GothamChess proportions).
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return;
        var ux = dx / len;
        var uy = dy / len;
        var st = new SKPoint(from.X + ux * g.Sq * 0.22f, from.Y + uy * g.Sq * 0.22f);
        var tp = new SKPoint(to.X - ux * g.Sq * 0.10f, to.Y - uy * g.Sq * 0.10f);
        var bp = new SKPoint(tp.X - ux * headLen, tp.Y - uy * headLen);
        var perpX = -uy;
        var perpY = ux;
        var half = shaftW / 2f;

        using var path = new SKPath();
        path.MoveTo(st.X + perpX * half, st.Y + perpY * half);
        path.LineTo(bp.X + perpX * half, bp.Y + perpY * half);
        path.LineTo(bp.X + perpX * headW / 2f, bp.Y + perpY * headW / 2f);
        path.LineTo(tp.X, tp.Y);
        path.LineTo(bp.X - perpX * headW / 2f, bp.Y - perpY * headW / 2f);
        path.LineTo(bp.X - perpX * half, bp.Y - perpY * half);
        path.LineTo(st.X - perpX * half, st.Y - perpY * half);
        path.Close();
        using var paint = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = true };
        canvas.DrawPath(path, paint);
    }

    static void DrawPiece(SKCanvas canvas, PieceArt art, Piece piece, SKRect dest, float sq)
    {
        try
        {
            var px = Math.Max(16, (int)Math.Max(dest.Width, dest.Height));
            var img = art.Get(piece, px);
            canvas.DrawImage(img, dest);
        }
        catch
        {
            DrawGlyph(canvas, piece, dest.MidX, dest.MidY, sq);
        }
    }

    static void DrawArrow(SKCanvas canvas, Geo g, bool flipped, BoardArrow arrow, SKColor color, float scale)
    {
        var from = SquareCenter(arrow.From, g, flipped);
        var to = SquareCenter(arrow.To, g, flipped);
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return;
        var ux = dx / len;
        var uy = dy / len;
        var start = new SKPoint(from.X + ux * g.Sq * 0.20f, from.Y + uy * g.Sq * 0.20f);
        var tip = new SKPoint(to.X - ux * g.Sq * 0.14f, to.Y - uy * g.Sq * 0.14f);
        var headLen = g.Sq * 0.36f * scale;
        var headW = g.Sq * 0.36f * scale;
        var basePt = new SKPoint(tip.X - ux * headLen, tip.Y - uy * headLen);
        var px = -uy;
        var py = ux;
        var shaftW = g.Sq * 0.095f * scale;
        var half = shaftW / 2f;
        using var path = new SKPath();
        path.MoveTo(start.X + px * half, start.Y + py * half);
        path.LineTo(basePt.X + px * half, basePt.Y + py * half);
        path.LineTo(basePt.X + px * headW / 2f, basePt.Y + py * headW / 2f);
        path.LineTo(tip.X, tip.Y);
        path.LineTo(basePt.X - px * headW / 2f, basePt.Y - py * headW / 2f);
        path.LineTo(basePt.X - px * half, basePt.Y - py * half);
        path.LineTo(start.X - px * half, start.Y - py * half);
        path.Close();
        using var paint = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = true };
        canvas.DrawPath(path, paint);
    }

    static void DrawGlyph(SKCanvas canvas, Piece piece, float cx, float cy, float sq)
    {
        using var font = new SKFont(SymbolFace, sq * 0.74f);
        using var glyph = new SKPaint { IsAntialias = true };
        using var edge = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = sq * 0.03f,
        };
        var text = Glyph(piece);
        var metrics = font.Metrics;
        var y = cy - (metrics.Ascent + metrics.Descent) / 2f;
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
        canvas.DrawText(text, cx, y, SKTextAlign.Center, font, edge);
        canvas.DrawText(text, cx, y, SKTextAlign.Center, font, glyph);
    }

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
