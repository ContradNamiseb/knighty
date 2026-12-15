using FastChessGui.Themes;
using FastChessGui.ViewModels;

namespace FastChessGui;

public partial class MainPage : ContentPage
{
    readonly MainViewModel vm;

    public MainPage()
    {
        InitializeComponent();
        vm = new MainViewModel(new ThemeManager(ThemeLoader.LoadEmbedded(), "Neon Lime"));
        BindingContext = vm;
        Board.ViewModel = vm;
        EvalBar.ViewModel = vm;
        ThemePicker.ItemsSource = vm.Themes.Available.Select(t => t.Name).ToList();
        ThemePicker.SelectedItem = vm.Theme.Name;
        vm.Themes.Changed += (_, _) => ApplyTheme();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.EvalText))
                EvalLabel.Text = vm.EvalText;
            else if (e.PropertyName == nameof(MainViewModel.EngineText))
                EngineLabel.Text = vm.EngineText;
            else if (e.PropertyName == nameof(MainViewModel.MovesText))
                MovesLabel.Text = vm.MovesText;
            else if (e.PropertyName == nameof(MainViewModel.ScoreText))
                ScoreLabel.Text = vm.ScoreText;
            else if (e.PropertyName == nameof(MainViewModel.StatusText))
                StatusLabel.Text = vm.StatusText;
        };
        EvalLabel.Text = vm.EvalText;
        MovesLabel.Text = "No moves yet.";
        StatusLabel.Text = vm.StatusText;
        EngineLabel.Text = "No engine attached — attach one in Engines (next iteration).";
        ScoreLabel.Text = string.Empty;
        FooterLabel.Text = "fastchess GUI · UCI · click a piece, then a square";
        ApplyTheme();
    }

    void ApplyTheme()
    {
        var t = vm.Theme;
        Root.BackgroundColor = Color.FromArgb(t.Background);
        EvalLabel.TextColor = Color.FromArgb(t.Accent);
        EngineLabel.TextColor = Color.FromArgb(t.Muted);
        MovesLabel.TextColor = Color.FromArgb(t.Text);
        ScoreLabel.TextColor = Color.FromArgb(t.Text);
        StatusLabel.TextColor = Color.FromArgb(t.Muted);
        FooterLabel.TextColor = Color.FromArgb(t.Muted);
        NewButton.BackgroundColor = Color.FromArgb(t.Accent);
        NewButton.TextColor = Color.FromArgb(t.AccentText);
        FlipButton.BackgroundColor = Color.FromArgb(t.Card);
        FlipButton.TextColor = Color.FromArgb(t.Text);
        ThemePicker.BackgroundColor = Color.FromArgb(t.Card);
        ThemePicker.TextColor = Color.FromArgb(t.Text);
        Board.InvalidateSurface();
        EvalBar.InvalidateSurface();
    }

    void OnNewClicked(object? sender, EventArgs e)
    {
        vm.NewGame();
        Board.InvalidateSurface();
        EvalBar.InvalidateSurface();
    }

    void OnFlipClicked(object? sender, EventArgs e)
    {
        vm.Flip();
        Board.InvalidateSurface();
    }

    void OnThemePicked(object? sender, EventArgs e)
    {
        if (ThemePicker.SelectedItem is string name)
            vm.Themes.Apply(name);
    }
}
