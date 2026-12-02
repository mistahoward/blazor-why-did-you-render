namespace Blazor.WhyDidYouRender.Samples.MauiHybrid;

public sealed class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Title = "WhyDidYouRender samples" };
}
