using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Samples.MauiHybrid;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();

		builder.Services.AddMauiBlazorWebView();
		// F12 in the window opens the WebView's dev tools, where the browser console output shows.
		builder.Services.AddBlazorWebViewDeveloperTools();
		// ILogger goes to the debugger's Output window, which is where #13 wanted to read renders.
		builder.Logging.AddDebug();

		// Both outputs: unlike WebAssembly in a browser, ILogger here doesn't reach the browser console, so nothing doubles up.
		builder.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Both);

		return builder.Build();
	}
}
