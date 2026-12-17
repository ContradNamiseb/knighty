using FastChessGui.Models;
using FastChessGui.Themes;

namespace FastChessGui;

// Shared WinUI-safe view cleanup and pooled notation rows. Reusing row controls
// across moves/games avoids creating & discarding thousands of native WinUI
// Button/Grid visual trees during fast games and tournaments.
internal static class UiHelpers
{
    public static void DisconnectAndClear(Layout layout)
    {
        // Remove children from the live layout before disconnecting handlers;
        // WinUI LayoutHandler.Remove needs the child's MauiContext to unparent it.
        var removed = new List<VisualElement>(layout.Children.Count);
        for (var i = 0; i < layout.Children.Count; i++)
            if (layout.Children[i] is VisualElement ve)
                removed.Add(ve);
        layout.Children.Clear();
        foreach (var ve in removed)
            DisconnectSubtree(ve);
    }

    public static void DisconnectSubtree(VisualElement element)
    {
        if (element is Layout layout)
        {
            for (var i = layout.Children.Count - 1; i >= 0; i--)
                if (layout.Children[i] is VisualElement child)
                    DisconnectSubtree(child);
        }
        else if (element is Border { Content: VisualElement borderChild })
        {
            DisconnectSubtree(borderChild);
        }
        else if (element is ContentView { Content: VisualElement contentChild })
        {
            DisconnectSubtree(contentChild);
        }
        else if (element is ScrollView { Content: VisualElement scrollChild })
        {
            DisconnectSubtree(scrollChild);
        }
        element.Handler?.DisconnectHandler();
    }
}

internal sealed class NotationRowPool
{
    // Bound the live notation visual tree: long tournament games can reach
    // hundreds of plies and each WinUI row/button is heavy. Show a window
    // around the viewed ply (tail when live); history stays reachable via
    // graph/keyboard/toolbar scrubbing.
    public const int MaxRenderedRows = 64;

    sealed class RowSlot
    {
        public required Grid Container;
        public required Label MoveNum;
        public required Button WhiteBtn;
        public required Button BlackBtn;
        public int MoveNumber = -1;
    }

    readonly VerticalStackLayout host;
    readonly List<RowSlot> slots = new();
    readonly Label emptyLabel;
    readonly EventHandler onCellClicked;
    readonly double numColWidth;
    readonly double fontSize;
    readonly double rowHeight;
    readonly bool highlightActive;
    int windowStart;
    int windowTotal = -1;
    MovePairRow[] windowRows = Array.Empty<MovePairRow>();

    public NotationRowPool(
        VerticalStackLayout host,
        EventHandler onCellClicked,
        string emptyText,
        double numColWidth = 34,
        double fontSize = 12,
        double rowHeight = 26,
        bool highlightActive = true,
        int preallocateRows = 0)
    {
        this.host = host;
        this.onCellClicked = onCellClicked;
        this.numColWidth = numColWidth;
        this.fontSize = fontSize;
        this.rowHeight = rowHeight;
        this.highlightActive = highlightActive;
        emptyLabel = new Label
        {
            Text = emptyText,
            FontSize = fontSize,
            Padding = new Thickness(4, 4),
        };
        host.Children.Add(emptyLabel);
        // Watch pane builds its fixed row pool up front so long tournaments
        // do not allocate native controls move-by-move while the user watches.
        for (var i = 0; i < Math.Min(preallocateRows, MaxRenderedRows); i++)
            EnsureSlot(i);
    }

    public View? Sync(IReadOnlyList<MovePairRow> rows, int activePly, Theme t, string emptyText)
    {
        var muted = Color.FromArgb(t.Muted);
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);

        if (emptyLabel.Text != emptyText) emptyLabel.Text = emptyText;
        if (!Equals(emptyLabel.TextColor, muted)) emptyLabel.TextColor = muted;
        var emptyVisible = rows.Count == 0;
        if (emptyLabel.IsVisible != emptyVisible) emptyLabel.IsVisible = emptyVisible;

        var total = rows.Count;
        var start = 0;
        if (total > MaxRenderedRows)
        {
            var activeRow = total - 1;
            for (var i = 0; i < total; i++)
            {
                if (rows[i].WhitePly == activePly || rows[i].BlackPly == activePly)
                {
                    activeRow = i;
                    break;
                }
            }
            if (activeRow >= total - 1)
                start = total - MaxRenderedRows;
            else
                start = Math.Clamp(activeRow - MaxRenderedRows / 2, 0, total - MaxRenderedRows);
        }
        var shown = Math.Min(total, MaxRenderedRows);

        // Live games append rows at the tail. Rotate one visual row per new
        // row instead of rewriting every slot's text/colors on each move.
        var delta = total - windowTotal;
        var canAppend = total > MaxRenderedRows && delta > 0 && delta < MaxRenderedRows &&
            windowRows.Length == MaxRenderedRows && windowStart + MaxRenderedRows == windowTotal &&
            start == windowStart + delta;
        if (canAppend)
        {
            for (var i = 0; i < MaxRenderedRows - delta; i++)
            {
                if (!Equals(rows[windowStart + delta + i], windowRows[delta + i]))
                {
                    canAppend = false;
                    break;
                }
            }
        }
        if (canAppend)
        {
            for (var r = 0; r < delta; r++)
            {
                var moved = slots[0];
                slots.RemoveAt(0);
                slots.Add(moved);
                host.Children.Remove(moved.Container);
                host.Children.Add(moved.Container);
            }
        }
        windowStart = start;

        View? activeCell = null;
        for (var i = 0; i < shown; i++)
        {
            var slot = EnsureSlot(i);
            var row = rows[start + i];
            if (!slot.Container.IsVisible) slot.Container.IsVisible = true;
            if (slot.MoveNumber != row.MoveNumber)
            {
                slot.MoveNumber = row.MoveNumber;
                slot.MoveNum.Text = $"{row.MoveNumber}.";
            }
            if (!Equals(slot.MoveNum.TextColor, muted)) slot.MoveNum.TextColor = muted;

            UpdateButton(slot.WhiteBtn, row.WhiteSan, row.WhitePly, activePly, card, text, accent, accentText, highlightActive);
            if (row.WhitePly == activePly) activeCell = slot.WhiteBtn;

            UpdateButton(slot.BlackBtn, row.BlackSan, row.BlackPly, activePly, card, text, accent, accentText, highlightActive);
            if (row.BlackPly == activePly) activeCell = slot.BlackBtn;
        }
        for (var i = shown; i < slots.Count; i++)
            if (slots[i].Container.IsVisible) slots[i].Container.IsVisible = false;

        windowTotal = total;
        if (windowRows.Length != shown)
            windowRows = new MovePairRow[shown];
        for (var i = 0; i < shown; i++)
            windowRows[i] = rows[start + i];

        return activeCell;
    }

    RowSlot EnsureSlot(int index)
    {
        while (slots.Count <= index)
        {
            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(numColWidth)),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                },
                ColumnSpacing = 2,
                IsVisible = false,
            };
            var num = new Label
            {
                FontSize = fontSize,
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = TextAlignment.End,
                Padding = new Thickness(0, 0, 3, 0),
            };
            var wBtn = MakeCellButton();
            var bBtn = MakeCellButton();
            grid.Add(num, 0);
            grid.Add(wBtn, 1);
            grid.Add(bBtn, 2);
            host.Children.Add(grid);
            slots.Add(new RowSlot { Container = grid, MoveNum = num, WhiteBtn = wBtn, BlackBtn = bBtn });
        }
        return slots[index];
    }

    Button MakeCellButton()
    {
        var btn = new Button
        {
            FontSize = fontSize,
            Padding = new Thickness(2, 0),
            HeightRequest = rowHeight,
            MinimumHeightRequest = rowHeight,
            CornerRadius = 4,
            BorderWidth = 0,
            IsVisible = false,
        };
        btn.Clicked += onCellClicked;
        return btn;
    }

    static void UpdateButton(
        Button btn, string? san, int? ply, int activePly,
        Color card, Color text, Color accent, Color accentText, bool highlightActive = true)
    {
        if (san is null || ply is null)
        {
            if (btn.IsVisible) btn.IsVisible = false;
            return;
        }
        var active = highlightActive && ply.Value == activePly;
        if (!btn.IsVisible) btn.IsVisible = true;
        if (btn.Text != san) btn.Text = san;
        if (!(btn.CommandParameter is int cp && cp == ply.Value))
            btn.CommandParameter = ply.Value;
        var background = active ? accent : card;
        if (!Equals(btn.BackgroundColor, background)) btn.BackgroundColor = background;
        var foreground = active ? accentText : text;
        if (!Equals(btn.TextColor, foreground)) btn.TextColor = foreground;
    }

    public void Dispose()
    {
        foreach (var s in slots)
        {
            s.WhiteBtn.Clicked -= onCellClicked;
            s.BlackBtn.Clicked -= onCellClicked;
        }
        slots.Clear();
        UiHelpers.DisconnectAndClear(host);
    }
}
