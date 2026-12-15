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
		return new Window(new AppShell());
	}
}