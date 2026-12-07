using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Hosting;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// An immutable snapshot of the settings the tracker reads on every render, with the filters already
/// compiled. A new snapshot replaces it when configuration reloads, so a render never sees half of one.
/// The only way to make one is <see cref="From(WhyDidYouRenderConfig, bool, IHostEnvironment?)"/>, so the defaults live
/// in one place, <see cref="WhyDidYouRenderConfig"/>. Every property is <c>required</c>, so <c>From</c> can't leave one
/// out. Tests change one with <c>with</c>.
/// </summary>
internal sealed record TrackingOptions
{
	/// <summary>
	/// Tracking switched off and writing nowhere, for when the configuration can't be used. With every output off too,
	/// nothing reaches a browser console even if something reads the outputs without checking <see cref="Enabled"/>.
	/// </summary>
	public static TrackingOptions Disabled { get; } =
		From(new WhyDidYouRenderConfig { Enabled = false, Output = TrackingOutput.None }, isBrowser: false);

	private TrackingOptions() { }

	public required bool Enabled { get; init; }

	public required bool TrackParameterChanges { get; init; }

	public required bool DetectAvoidableRenders { get; init; }

	public required bool EnableStateTracking { get; init; }

	public required bool AutoTrackFields { get; init; }

	public required bool TrackInheritedFields { get; init; }

	public required int MaxTrackedFieldsPerComponent { get; init; }

	public required bool TrackRenderDuration { get; init; }

	/// <summary>Renders in one second above which a component counts as rendering frequently.</summary>
	public required double FrequentRenderThreshold { get; init; }

	public required ComponentFilter Components { get; init; }

	public required ComponentFilter StateTrackedComponents { get; init; }

	public required TrackingVerbosity Verbosity { get; init; }

	/// <summary>How many parameter and state changes output lists per render before it says "and N more".</summary>
	public required int MaxChangesListed { get; init; }

	/// <summary>Write renders through <c>ILogger</c>.</summary>
	public required bool WritesToLogger { get; init; }

	public required bool WritesToBrowserConsole { get; init; }

	/// <summary>
	/// Whether the settings ask for <c>ILogger</c> too, but it's off only because it would repeat the browser console. If the
	/// browser console turns itself off, there's nothing left to repeat.
	/// </summary>
	public required bool FallsBackToLogger { get; init; }

	/// <summary>
	/// Whether the settings ask for the browser console but it's off, because this is a server outside the Development
	/// environment and <see cref="WhyDidYouRenderConfig.AllowBrowserConsoleOutsideDevelopment"/> isn't set.
	/// </summary>
	public required bool IsBrowserConsoleHeldBack { get; init; }

	public required bool WritesTelemetryMetrics { get; init; }

	public required TelemetrySpans TelemetrySpans { get; init; }

	public static TrackingOptions From(WhyDidYouRenderConfig config) => From(config, OperatingSystem.IsBrowser());

	/// <summary>A snapshot for an app that isn't served by ASP.NET Core.</summary>
	public static TrackingOptions From(WhyDidYouRenderConfig config, bool isBrowser) => From(config, isBrowser, serverEnvironment: null);

	/// <param name="config">The configuration to take a snapshot of.</param>
	/// <param name="isBrowser">Whether this is running in WebAssembly, where <c>ILogger</c> already writes to the browser console.</param>
	/// <param name="serverEnvironment">The ASP.NET Core host's environment, or null when the app isn't served by ASP.NET Core.</param>
	public static TrackingOptions From(WhyDidYouRenderConfig config, bool isBrowser, IHostEnvironment? serverEnvironment)
	{
		var asksForBrowserConsole = config.Output.HasFlag(TrackingOutput.BrowserConsole);
		// On a server, the values in the browser console are server memory, and every user's browser gets them.
		var isServerOutsideDevelopment = !isBrowser && serverEnvironment is not null && !serverEnvironment.IsDevelopment();
		var isBrowserConsoleHeldBack = asksForBrowserConsole && isServerOutsideDevelopment && !config.AllowBrowserConsoleOutsideDevelopment;
		var writesToBrowserConsole = asksForBrowserConsole && !isBrowserConsoleHeldBack;
		var writesTelemetry = config.Output.HasFlag(TrackingOutput.OpenTelemetry) || config.AsksForOpenTelemetryTheOldWay;
		var spans =
			config.OpenTelemetrySpans != TelemetrySpans.None ? config.OpenTelemetrySpans
			: config.AsksForAllSpansTheOldWay ? TelemetrySpans.All
			: TelemetrySpans.None;

		var asksForLogger = config.Output.HasFlag(TrackingOutput.Console) || config.AsksForLoggerTheOldWay;
		// In WebAssembly, ILogger output lands in the browser console too, so with both on every render would
		// show twice. In MAUI, ILogger goes to the IDE's output window instead, so both stay on there.
		var isLoggerDuplicateOfBrowserConsole = isBrowser && writesToBrowserConsole;

		return new()
		{
			Enabled = config.Enabled,
			TrackParameterChanges = config.TrackParameterChanges,
			DetectAvoidableRenders = config.DetectAvoidableRenders,
			EnableStateTracking = config.EnableStateTracking,
			AutoTrackFields = config.AutoTrackFields,
			TrackInheritedFields = config.TrackInheritedFields,
			MaxTrackedFieldsPerComponent = config.MaxTrackedFieldsPerComponent,
			TrackRenderDuration = config.TrackPerformance,
			FrequentRenderThreshold = config.FrequentRerenderThreshold,
			Components = new ComponentFilter(
				config.IncludeComponents,
				config.ExcludeComponents,
				config.IncludeNamespaces,
				config.ExcludeNamespaces
			),
			StateTrackedComponents = new ComponentFilter(
				config.IncludeInStateTracking,
				config.ExcludeFromStateTracking,
				namePatternsMatchFullNames: true
			),
			Verbosity = config.Verbosity,
			MaxChangesListed = config.MaxChangesListed,
			WritesToLogger = asksForLogger && !isLoggerDuplicateOfBrowserConsole,
			WritesToBrowserConsole = writesToBrowserConsole,
			FallsBackToLogger = asksForLogger && isLoggerDuplicateOfBrowserConsole,
			IsBrowserConsoleHeldBack = isBrowserConsoleHeldBack,
			WritesTelemetryMetrics = writesTelemetry && config.EnableOtelMetrics,
			TelemetrySpans = writesTelemetry ? spans : TelemetrySpans.None,
		};
	}
}
