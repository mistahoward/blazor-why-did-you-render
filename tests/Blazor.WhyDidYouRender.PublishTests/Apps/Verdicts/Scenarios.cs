using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Verdicts;

/// <summary>
/// Renders each scenario three times: first, after a change, and after nothing. It prints every render the library reports,
/// in order, and then what the scenario shows, which says that it rendered even if nothing was reported. The settings come
/// from configuration, so binding them is part of what gets published.
/// </summary>
public static class Scenarios
{
	public static async Task RunAsync()
	{
		var settings = new ConfigurationBuilder()
			.AddInMemoryCollection([
				new("Output", "Console"),
				new("Verbosity", "Verbose"),
				new("TrackPerformance", "false"),
				new("MaxTrackedFieldsPerComponent", "49"),
				new("FrequentRerenderThreshold", "7.5"),
				new("ExcludeComponents:0", "Not*"),
				new("ExcludeComponents:1", "Nor*"),
			])
			.Build();
		await using var services = new ServiceCollection()
			.AddLogging(logging => logging.AddProvider(new PrintingLogger()))
			.AddWhyDidYouRender(settings)
			.BuildServiceProvider();

		// Native AOT can't bind the list, and nothing is tracked there whatever the settings say.
		if (RuntimeFeature.IsDynamicCodeSupported)
			PrintSettings(services.GetRequiredService<IOptions<WhyDidYouRenderConfig>>().Value);

		await RunBothAsync<Immutable>(services);
		await RunBothAsync<Mutable>(services);
		await RunBothAsync<HoldsMutable>(services);
		await RunBothAsync<UnusedMember>(services);
		await RunAsync<RefersToItself>(services);
	}

	private static void PrintSettings(WhyDidYouRenderConfig bound) =>
		Console.WriteLine(
			$"settings {bound.Output} {bound.Verbosity} {bound.TrackPerformance} {bound.MaxTrackedFieldsPerComponent} "
				+ FormattableString.Invariant($"{bound.FrequentRerenderThreshold} {string.Join('+', bound.ExcludeComponents ?? [])}")
		);

	private static async Task RunBothAsync<T>(ServiceProvider services)
		where T : IValue<T>
	{
		await RunAsync<InField<T>>(services);
		await RunAsync<AsParameter<T>>(services);
	}

	private static async Task RunAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(ServiceProvider services)
		where T : Scenario
	{
		await using var scope = services.CreateAsyncScope();
		await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
		await renderer.Dispatcher.InvokeAsync(async () =>
		{
			var root = await renderer.RenderComponentAsync<T>();
			await Scenario.Latest!.RenderAgainAsync(afterChange: true);
			await Scenario.Latest.RenderAgainAsync(afterChange: false);
			Console.WriteLine($"shows {root.ToHtmlString()}");
		});
	}
}

internal sealed class PrintingLogger : ILoggerProvider, ILogger
{
	public ILogger CreateLogger(string categoryName) => this;

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

	public void Log<TState>(LogLevel logLevel, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		var values = (state as IEnumerable<KeyValuePair<string, object?>> ?? []).ToDictionary(value => value.Key, value => value.Value);
		Console.WriteLine(
			values.TryGetValue("Verdict", out var verdict)
				? $"{values["Component"]} #{values["RenderNumber"]}: {verdict}"
				: $"event {id.Id} {logLevel}"
		);
	}

	public void Dispose() { }
}
