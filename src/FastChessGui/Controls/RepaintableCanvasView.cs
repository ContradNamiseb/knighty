using SkiaSharp.Views.Maui.Controls;

namespace FastChessGui.Controls;

// Coalesces bursty InvalidateSurface calls from several property-changed
// handlers for one logical move/thinking update into a single queued paint.
public abstract class RepaintableCanvasView : SKCanvasView
{
    int repaintQueued;

    public void Repaint()
    {
        if (Interlocked.Exchange(ref repaintQueued, 1) != 0)
            return;
        var dispatcher = Dispatcher;
        if (dispatcher is null)
        {
            Interlocked.Exchange(ref repaintQueued, 0);
            InvalidateSurface();
            return;
        }
        dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16), () =>
        {
            Interlocked.Exchange(ref repaintQueued, 0);
            try
            {
                if (Handler is not null)
                    InvalidateSurface();
            }
            catch { }
        });
    }
}
