using Blazor.WhyDidYouRender.Configuration;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// An immutable snapshot of the settings the tracker reads on every render, with the filters already
/// compiled. A new snapshot replaces it when configuration reloads, so a render never sees half of one.
/// </summary>
internal sealed class TrackingOptions
{
	/// <summary>Tracking switched off, for when the configuration can't be used.</summary>
	public static TrackingOptions Disabled { get; } = new() { Enabled = false };

	public bool Enabled { get; init; } = true;

	public bool TrackParameterChanges { get; init; } = true;

	public bool DetectAvoidableRenders { get; init; } = true;

	public bool EnableStateTracking { get; init; } = true;

	public bool AutoTrackFields { get; init; } = true;

	public bool TrackInheritedFields { get; init; } = true;

	public int MaxTrackedFieldsPerComponent { get; init; } = 50;

	public bool TrackRenderDuration { get; init; } = true;

	/// <summary>Renders in one second above which a component counts as rendering frequently.</summary>
	public double FrequentRenderThreshold { get; init; } = 5.0;

	public ComponentFilter Components { get; init; } = ComponentFilter.All;

	public ComponentFilter StateTrackedComponents { get; init; } = ComponentFilter.All;

	public TrackingVerbosity Verbosity { get; init; } = TrackingVerbosity.Normal;

	/// <summary>How many parameter and state changes output lists per render before it says "and N more".</summary>
	public int MaxChangesListed { get; init; } = 10;

	/// <summary>Write renders through <c>ILogger</c>.</summary>
	public bool WritesToLogger { get; init; } = true;

	public bool WritesToBrowserConsole { get; init; }

	public bool WritesTelemetryMetrics { get; init; }

	public TelemetrySpans TelemetrySpans { get; init; } = TelemetrySpans.None;

	public static TrackingOptions From(WhyDidYouRenderConfig config) => From(config, OperatingSystem.IsBrowser());

	/// <param name="config">The configuration to take a snapshot of.</param>
	/// <param name="isBrowser">Whether this is running in WebAssembly, where <c>ILogger</c> already writes to the browser console.</param>
	public static TrackingOptions From(WhyDidYouRenderConfig config, bool isBrowser)
	{
		var writesToBrowserConsole = config.Output.HasFlag(TrackingOutput.BrowserConsole);
		var writesTelemetry = config.Output.HasFlag(TrackingOutput.OpenTelemetry) || config.AsksForOpenTelemetryTheOldWay;
		var spans =
			config.OpenTelemetrySpans != TelemetrySpans.None ? config.OpenTelemetrySpans
			: config.AsksForAllSpansTheOldWay ? TelemetrySpans.All
			: TelemetrySpans.None;

		// In WebAssembly, ILogger output lands in the browser console too, so with both on every render would
		// show twice. In MAUI, ILogger goes to the IDE's output window instead, so both stay on there.
		var isLoggerDuplicateOfBrowserConsole = isBrowser && writesToBrowserConsole;

		return new()
		{
			Enabled = config.Enabled,
			TrackParameterChanges = config.TrackParameterChanges,
			DetectAvoidableRenders = config.DetectUnnecessaryRerenders,
			EnableStateTracking = config.EnableStateTracking,
			AutoTrackFields = config.AutoTrackSimpleTypes,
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
			MaxChangesListed = config.MaxParameterChangesToLog,
			WritesToLogger =
				(config.Output.HasFlag(TrackingOutput.Console) || config.AsksForLoggerTheOldWay) && !isLoggerDuplicateOfBrowserConsole,
			WritesToBrowserConsole = writesToBrowserConsole,
			WritesTelemetryMetrics = writesTelemetry && config.EnableOtelMetrics,
			TelemetrySpans = writesTelemetry ? spans : TelemetrySpans.None,
		};
	}
}
