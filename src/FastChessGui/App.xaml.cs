using Microsoft.Extensions.DependencyInjection;

namespace FastChessGui;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		Routing.RegisterRoute(nameof(EnginesPage), typeof(EnginesPage));
		Routing.RegisterRoute(nameof(TournamentPage), typeof(TournamentPage));
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell())
		{
			Title = "FastChess GUI",
			TitleBar = new TitleBar
			{
				Title = "FastChess GUI",
				Icon = ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "windowicon.png")),
				BackgroundColor = Color.FromArgb("#060612"),
				ForegroundColor = Color.FromArgb("#dfe4f0"),
			},
		};
#if WINDOWS
		// Taskbar / Alt-Tab icon for unpackaged WinUI; the title bar icon itself
		// comes from TitleBar.Icon above.
		window.HandlerChanged += (_, _) =>
		{
			try
			{
				if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window nativeWindow &&
				    nativeWindow.AppWindow is { } appWindow)
				{
					var iconPath = Path.Combine(AppContext.BaseDirectory, "windowicon.ico");
					if (!File.Exists(iconPath))
						iconPath = Path.Combine(AppContext.BaseDirectory, "appicon.ico");
					if (File.Exists(iconPath))
						appWindow.SetIcon(iconPath);
				}
			}
			catch
			{
				// Icon is cosmetic; never block startup.
			}
		};
#endif
		try
		{
			// Open at ~92% of the logical display so the board is comfortable on
			// 150% DPI laptops without exceeding the screen.
			var info = DeviceDisplay.Current.MainDisplayInfo;
			var logicalW = info.Width / info.Density;
			var logicalH = info.Height / info.Density;
			var width = Math.Clamp(logicalW * 0.92, 900, 1500);
			var height = Math.Clamp(logicalH * 0.92, 560, 940);
			window.Width = width;
			window.Height = height;
			window.X = Math.Max(0, (logicalW - width) / 2);
			window.Y = Math.Max(0, (logicalH - height) / 2);
			window.MinimumWidth = 900;
			window.MinimumHeight = 540;
		}
		catch
		{
			// Keep platform default size if display info is unavailable.
		}
		return window;
	}
}
