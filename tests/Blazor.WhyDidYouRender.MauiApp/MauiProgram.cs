using System.Collections.Concurrent;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.MauiChecks;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
		builder.Services.AddMauiBlazorWebView();
		builder.Logging.AddProvider(new AppLog());
		builder.Services.AddWhyDidYouRender();
		return builder.Build();
	}
}

public sealed class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
	{
		var webView = new BlazorWebView { HostPage = "wwwroot/index.html" };
		webView.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(Checks) });
		return new(new ContentPage { Content = webView });
	}
}

/// <summary>Keeps everything the app logs, and prints it for whoever reads a failed run.</summary>
public sealed class AppLog : ILoggerProvider, ILogger
{
	public static ConcurrentQueue<(LogLevel Level, int Id, string Message)> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		Entries.Enqueue((level, id.Id, $"{formatter(state, exception)}{exception}"));
		Console.WriteLine($"{level} {id.Id}: {formatter(state, exception)}{exception}");
	}

	public void Dispose() { }
}
