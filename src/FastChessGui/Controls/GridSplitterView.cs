using FastChessGui.Themes;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace FastChessGui.Controls;

public enum SplitterOrientation
{
    Vertical,   // Resizes left / right columns (SizeWestEast cursor)
    Horizontal, // Resizes top / bottom rows (SizeNorthSouth cursor)
}

/// <summary>
/// Arena-style draggable panel splitter. Uses native WinUI pointer capture and
/// window-relative coordinates on Windows so dragging stays 1:1 smooth without
/// feedback jitter as adjacent Grid tracks resize. Double-click resets to default.
/// </summary>
public class GridSplitterView : Grid
{
    public static readonly BindableProperty OrientationProperty =
        BindableProperty.Create(
            nameof(Orientation),
            typeof(SplitterOrientation),
            typeof(GridSplitterView),
            SplitterOrientation.Vertical,
            propertyChanged: OnOrientationChanged);

    public SplitterOrientation Orientation
    {
        get => (SplitterOrientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public event Action? DragStarted;
    public event Action<double>? DragDelta;
    public event Action? DragCompleted;
    public event Action? ResetRequested;

    readonly Border hitBackdrop;
    readonly Border trackLine;
    readonly Border gripPill;
    Color idleLineColor = Color.FromArgb("#30364a");
    Color idleGripColor = Color.FromArgb("#5c6580");
    Color activeColor = Color.FromArgb("#9ae66e");
    bool hovering;
    bool dragging;

    public GridSplitterView()
    {
        // Near-zero alpha brush guarantees WinUI 3 hit-testing across the entire
        // 10px splitter strip (alpha=0 transparent panels can be skipped by hit-test).
        BackgroundColor = Colors.Transparent;
        InputTransparent = false;

        hitBackdrop = new Border
        {
            StrokeThickness = 0,
            BackgroundColor = Color.FromRgba(0, 0, 0, 1),
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        };

        trackLine = new Border
        {
            StrokeThickness = 0,
            BackgroundColor = idleLineColor,
            Opacity = 0.55,
            InputTransparent = true,
            StrokeShape = new RoundRectangle { CornerRadius = 1 },
        };

        gripPill = new Border
        {
            StrokeThickness = 0,
            BackgroundColor = idleGripColor,
            Opacity = 0.85,
            InputTransparent = true,
            StrokeShape = new RoundRectangle { CornerRadius = 2 },
        };

        Children.Add(hitBackdrop);
        Children.Add(trackLine);
        Children.Add(gripPill);
        ApplyOrientationLayout();

#if !WINDOWS
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += OnFallbackPanUpdated;
        GestureRecognizers.Add(pan);

        var dbl = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
        dbl.Tapped += (_, _) => ResetRequested?.Invoke();
        GestureRecognizers.Add(dbl);
#endif
    }

    static void OnOrientationChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var view = (GridSplitterView)bindable;
        view.ApplyOrientationLayout();
#if WINDOWS
        view.ApplyWindowsCursor();
#endif
    }

    void ApplyOrientationLayout()
    {
        if (Orientation == SplitterOrientation.Vertical)
        {
            WidthRequest = 10;
            MinimumWidthRequest = 10;
            HeightRequest = -1;
            MinimumHeightRequest = 0;
            HorizontalOptions = LayoutOptions.Center;
            VerticalOptions = LayoutOptions.Fill;

            trackLine.WidthRequest = 1;
            trackLine.HeightRequest = -1;
            trackLine.HorizontalOptions = LayoutOptions.Center;
            trackLine.VerticalOptions = LayoutOptions.Fill;
            trackLine.Margin = new Thickness(0, 8);

            gripPill.WidthRequest = 3;
            gripPill.HeightRequest = 34;
            gripPill.HorizontalOptions = LayoutOptions.Center;
            gripPill.VerticalOptions = LayoutOptions.Center;
        }
        else
        {
            HeightRequest = 10;
            MinimumHeightRequest = 10;
            WidthRequest = -1;
            MinimumWidthRequest = 0;
            HorizontalOptions = LayoutOptions.Fill;
            VerticalOptions = LayoutOptions.Center;

            trackLine.HeightRequest = 1;
            trackLine.WidthRequest = -1;
            trackLine.HorizontalOptions = LayoutOptions.Fill;
            trackLine.VerticalOptions = LayoutOptions.Center;
            trackLine.Margin = new Thickness(8, 0);

            gripPill.HeightRequest = 3;
            gripPill.WidthRequest = 34;
            gripPill.HorizontalOptions = LayoutOptions.Center;
            gripPill.VerticalOptions = LayoutOptions.Center;
        }
    }

    public void ApplyTheme(Theme t)
    {
        idleLineColor = Color.FromArgb(t.Border);
        idleGripColor = Color.FromArgb(t.Muted);
        activeColor = Color.FromArgb(t.Accent);
        UpdateVisualState();
    }

    void UpdateVisualState()
    {
        var active = dragging || hovering;
        trackLine.BackgroundColor = active ? activeColor : idleLineColor;
        trackLine.Opacity = dragging ? 0.95 : hovering ? 0.75 : 0.50;
        gripPill.BackgroundColor = active ? activeColor : idleGripColor;
        gripPill.Opacity = active ? 1.0 : 0.75;
    }

#if WINDOWS
    static readonly System.Reflection.PropertyInfo? ProtectedCursorProp =
        typeof(Microsoft.UI.Xaml.UIElement).GetProperty(
            "ProtectedCursor",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    Microsoft.UI.Xaml.UIElement? nativeElement;
    Microsoft.UI.Input.InputSystemCursor? nativeCursor;
    Microsoft.UI.Xaml.Input.PointerEventHandler? pressedHandler;
    Microsoft.UI.Xaml.Input.PointerEventHandler? movedHandler;
    Microsoft.UI.Xaml.Input.PointerEventHandler? releasedHandler;
    uint activePointerId;
    double dragStartPos;
    long lastPressTick;
    double lastPressPos;

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (nativeElement is not null)
            DetachWindowsEvents(nativeElement);
        if (args.NewHandler is null)
        {
            nativeCursor?.Dispose();
            nativeCursor = null;
        }
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        if (Handler?.PlatformView is Microsoft.UI.Xaml.UIElement el)
        {
            nativeElement = el;
            AttachWindowsEvents(el);
            ApplyWindowsCursor();
        }
    }

    void AttachWindowsEvents(Microsoft.UI.Xaml.UIElement el)
    {
        pressedHandler ??= OnWinPointerPressed;
        movedHandler ??= OnWinPointerMoved;
        releasedHandler ??= OnWinPointerReleased;
        el.PointerEntered += OnWinPointerEntered;
        el.PointerExited += OnWinPointerExited;
        el.AddHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, pressedHandler, true);
        el.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, movedHandler, true);
        el.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, releasedHandler, true);
        el.PointerCaptureLost += OnWinPointerCaptureLost;
    }

    void DetachWindowsEvents(Microsoft.UI.Xaml.UIElement el)
    {
        el.PointerEntered -= OnWinPointerEntered;
        el.PointerExited -= OnWinPointerExited;
        if (pressedHandler is not null)
            el.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, pressedHandler);
        if (movedHandler is not null)
            el.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, movedHandler);
        if (releasedHandler is not null)
            el.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, releasedHandler);
        el.PointerCaptureLost -= OnWinPointerCaptureLost;
        nativeElement = null;
    }

    void ApplyWindowsCursor()
    {
        if (nativeElement is null || ProtectedCursorProp is null)
            return;
        try
        {
            var shape = Orientation == SplitterOrientation.Vertical
                ? Microsoft.UI.Input.InputSystemCursorShape.SizeWestEast
                : Microsoft.UI.Input.InputSystemCursorShape.SizeNorthSouth;
            var old = nativeCursor;
            nativeCursor = Microsoft.UI.Input.InputSystemCursor.Create(shape);
            ProtectedCursorProp.SetValue(nativeElement, nativeCursor);
            old?.Dispose();
        }
        catch { }
    }

    double GetWindowAxisPosition(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(null).Position;
        return Orientation == SplitterOrientation.Vertical ? pt.X : pt.Y;
    }

    void OnWinPointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        hovering = true;
        UpdateVisualState();
    }

    void OnWinPointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        hovering = false;
        UpdateVisualState();
    }

    void OnWinPointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(null).Properties;
        if (!props.IsLeftButtonPressed)
            return;

        var pos = GetWindowAxisPosition(e);
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var elapsedMs = lastPressTick == 0
            ? double.MaxValue
            : (now - lastPressTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (elapsedMs <= 380 && Math.Abs(pos - lastPressPos) <= 6)
        {
            lastPressTick = 0;
            e.Handled = true;
            ResetRequested?.Invoke();
            return;
        }
        lastPressTick = now;
        lastPressPos = pos;

        if (sender is Microsoft.UI.Xaml.UIElement el && el.CapturePointer(e.Pointer))
        {
            dragging = true;
            activePointerId = e.Pointer.PointerId;
            dragStartPos = pos;
            e.Handled = true;
            UpdateVisualState();
            DragStarted?.Invoke();
        }
    }

    void OnWinPointerMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!dragging || e.Pointer.PointerId != activePointerId)
            return;
        var delta = GetWindowAxisPosition(e) - dragStartPos;
        e.Handled = true;
        DragDelta?.Invoke(delta);
    }

    void OnWinPointerReleased(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!dragging || e.Pointer.PointerId != activePointerId)
            return;
        if (sender is Microsoft.UI.Xaml.UIElement el)
            el.ReleasePointerCapture(e.Pointer);
        FinishDrag();
        e.Handled = true;
    }

    void OnWinPointerCaptureLost(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (dragging)
            FinishDrag();
    }

    void FinishDrag()
    {
        dragging = false;
        UpdateVisualState();
        DragCompleted?.Invoke();
    }
#else
    void OnFallbackPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        switch (e.StatusType)
        {
            case GestureStatus.Started:
                dragging = true;
                UpdateVisualState();
                DragStarted?.Invoke();
                break;
            case GestureStatus.Running:
                var delta = Orientation == SplitterOrientation.Vertical ? e.TotalX : e.TotalY;
                DragDelta?.Invoke(delta);
                break;
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
                dragging = false;
                UpdateVisualState();
                DragCompleted?.Invoke();
                break;
        }
    }
#endif
}
