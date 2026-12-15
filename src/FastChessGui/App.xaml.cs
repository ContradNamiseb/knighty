using Microsoft.Extensions.DependencyInjection;

namespace FastChessGui;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		Routing.RegisterRoute(nameof(EnginesPage), typeof(EnginesPage));
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}
}