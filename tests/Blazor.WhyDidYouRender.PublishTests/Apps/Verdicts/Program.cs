using System.Diagnostics.CodeAnalysis;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Verdicts;

// Renders each scenario three times: first, after a change, and after nothing. It prints every render the library reports,
// in order, and then what the scenario shows, which says that it rendered even if nothing was reported. The settings come
// from configuration, so binding them is part of what gets published.
var settings = new ConfigurationBuilder().AddInMemoryCollection([new("Output", "Console")]).Build();
await using var services = new ServiceCollection()
	.AddLogging(logging => logging.AddProvider(new PrintingLogger()))
	.AddWhyDidYouRender(settings)
	.BuildServiceProvider();

await RunBothAsync<Immutable>();
await RunBothAsync<Mutable>();
await RunBothAsync<HoldsMutable>();
await RunBothAsync<UnusedMember>();
await RunAsync<RefersToItself>();

async Task RunBothAsync<T>()
	where T : IValue<T>
{
	await RunAsync<InField<T>>();
	await RunAsync<AsParameter<T>>();
}

async Task RunAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>()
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
