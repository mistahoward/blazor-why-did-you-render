using Blazor.WhyDidYouRender.Samples.Shared;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Blazor.WhyDidYouRender.Samples.MauiHybrid;

/// <summary>One BlazorWebView showing the shared sample pages.</summary>
public sealed class MainPage : ContentPage
{
	public MainPage()
	{
		var webView = new BlazorWebView { HostPage = "wwwroot/index.html" };
		webView.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(SampleRoutes) });
		Content = webView;
	}
}
