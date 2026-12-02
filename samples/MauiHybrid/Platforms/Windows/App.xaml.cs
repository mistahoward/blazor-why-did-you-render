namespace Blazor.WhyDidYouRender.Samples.MauiHybrid.WinUI;

/// <summary>The Windows entry point MAUI starts from.</summary>
public partial class App : MauiWinUIApplication
{
	public App() => InitializeComponent();

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
