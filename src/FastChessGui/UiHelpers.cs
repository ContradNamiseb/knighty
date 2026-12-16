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
        for (var i = layout.Children.Count - 1; i >= 0; i--)
        {
            if (layout.Children[i] is VisualElement ve)
                DisconnectSubtree(ve);
        }
        layout.Children.Clear();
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
    sealed class RowSlot
    {
        public required Grid Container;
        public required Label MoveNum;
        public required Button WhiteBtn;
        public required Button BlackBtn;
    }

    readonly VerticalStackLayout host;
    readonly List<RowSlot> slots = new();
    readonly Label emptyLabel;
    readonly EventHandler onCellClicked;
    readonly double numColWidth;
    readonly double fontSize;
    readonly double rowHeight;

    public NotationRowPool(
        VerticalStackLayout host,
        EventHandler onCellClicked,
        string emptyText,
        double numColWidth = 34,
        double fontSize = 12,
        double rowHeight = 26)
    {
        this.host = host;
        this.onCellClicked = onCellClicked;
        this.numColWidth = numColWidth;
        this.fontSize = fontSize;
        this.rowHeight = rowHeight;
        emptyLabel = new Label
        {
            Text = emptyText,
            FontSize = fontSize,
            Padding = new Thickness(4, 4),
        };
        host.Children.Add(emptyLabel);
    }

    public View? Sync(IReadOnlyList<MovePairRow> rows, int activePly, Theme t, string emptyText)
    {
        var muted = Color.FromArgb(t.Muted);
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);

        emptyLabel.Text = emptyText;
        emptyLabel.TextColor = muted;
        emptyLabel.IsVisible = rows.Count == 0;

        View? activeCell = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var slot = EnsureSlot(i);
            var row = rows[i];
            slot.Container.IsVisible = true;
            slot.MoveNum.Text = $"{row.MoveNumber}.";
            slot.MoveNum.TextColor = muted;

            UpdateButton(slot.WhiteBtn, row.WhiteSan, row.WhitePly, activePly, card, text, accent, accentText);
            if (row.WhitePly == activePly) activeCell = slot.WhiteBtn;

            UpdateButton(slot.BlackBtn, row.BlackSan, row.BlackPly, activePly, card, text, accent, accentText);
            if (row.BlackPly == activePly) activeCell = slot.BlackBtn;
        }
        for (var i = rows.Count; i < slots.Count; i++)
            slots[i].Container.IsVisible = false;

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
        Color card, Color text, Color accent, Color accentText)
    {
        if (san is null || ply is null)
        {
            btn.IsVisible = false;
            return;
        }
        var active = ply.Value == activePly;
        btn.IsVisible = true;
        if (btn.Text != san) btn.Text = san;
        btn.CommandParameter = ply.Value;
        btn.BackgroundColor = active ? accent : card;
        btn.TextColor = active ? accentText : text;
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
