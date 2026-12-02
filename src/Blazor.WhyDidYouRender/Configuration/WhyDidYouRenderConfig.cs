namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>
/// Configuration options for the WhyDidYouRender tracking system.
/// </summary>
public partial class WhyDidYouRenderConfig
{
	/// <summary>
	/// Gets or sets whether tracking is enabled.
	/// </summary>
	public bool Enabled { get; set; } = true;

	/// <summary>
	/// Gets or sets the verbosity level for tracking output.
	/// </summary>
	public TrackingVerbosity Verbosity { get; set; } = TrackingVerbosity.Normal;

	/// <summary>
	/// Where renders are reported. The default, <see cref="TrackingOutput.Both"/>, is <c>ILogger</c> and the user's
	/// browser console. In WebAssembly, <c>ILogger</c> already writes to the browser console, so each render shows
	/// there once.
	/// </summary>
	public TrackingOutput Output { get; set; } = TrackingOutput.Both;

	/// <summary>
	/// Gets or sets whether to track parameter changes.
	/// </summary>
	public bool TrackParameterChanges { get; set; } = true;

	/// <summary>
	/// Gets or sets whether to track render performance metrics.
	/// </summary>
	public bool TrackPerformance { get; set; } = true;

	/// <summary>
	/// Gets or sets component name patterns to include (null means include all).
	/// Supports wildcards like "Counter*" or "*Component".
	/// </summary>
	public List<string>? IncludeComponents { get; set; }

	/// <summary>
	/// Gets or sets component name patterns to exclude.
	/// Supports wildcards like "System.*" or "*Layout*".
	/// </summary>
	public List<string>? ExcludeComponents { get; set; }

	/// <summary>
	/// Gets or sets namespace patterns to include (null means include all).
	/// </summary>
	public List<string>? IncludeNamespaces { get; set; }

	/// <summary>
	/// Gets or sets namespace patterns to exclude.
	/// </summary>
	public List<string>? ExcludeNamespaces { get; set; }

	/// <summary>
	/// Gets or sets the maximum number of parameter changes to log per component.
	/// Helps prevent log spam for components with many parameters.
	/// </summary>
	public int MaxParameterChangesToLog { get; set; } = 10;

	/// <summary>
	/// Gets or sets whether to detect and warn about unnecessary re-renders.
	/// This includes manual StateHasChanged calls that don't change anything,
	/// and parameter updates that are functionally identical.
	/// </summary>
	public bool DetectUnnecessaryRerenders { get; set; } = true;

	/// <summary>
	/// Gets or sets the threshold for considering a re-render "frequent" (renders per second).
	/// Components exceeding this threshold will be flagged for potential optimization.
	/// </summary>
	public double FrequentRerenderThreshold { get; set; } = 5.0;

	/// <summary>
	/// Gets or sets whether state tracking is enabled.
	/// When enabled, the system will track changes to component fields and properties
	/// to provide more accurate unnecessary render detection.
	/// </summary>
	public bool EnableStateTracking { get; set; } = true;

	/// <summary>
	/// Gets or sets whether simple value types should be automatically tracked.
	/// When true, fields of types like string, int, bool, DateTime, etc. are tracked automatically.
	/// When false, only fields with [TrackState] attribute are tracked.
	/// </summary>
	public bool AutoTrackSimpleTypes { get; set; } = true;

	/// <summary>
	/// Gets or sets the maximum number of fields to track per component.
	/// This helps prevent performance issues with components that have many fields.
	/// </summary>
	public int MaxTrackedFieldsPerComponent { get; set; } = 50;

	/// <summary>
	/// Gets or sets whether to track fields inherited from base classes.
	/// When true, fields from base component classes are included in state tracking.
	/// When false, only fields declared directly in the component are tracked.
	/// </summary>
	public bool TrackInheritedFields { get; set; } = true;

	/// <summary>
	/// Gets or sets component name patterns to exclude from state tracking.
	/// Supports wildcards like "System.*" or "*Layout*".
	/// </summary>
	public List<string>? ExcludeFromStateTracking { get; set; }

	/// <summary>
	/// Gets or sets component name patterns to include in state tracking.
	/// When specified, only matching components will have state tracking enabled.
	/// </summary>
	public List<string>? IncludeInStateTracking { get; set; }

	/// <summary>
	/// Which renders get an OpenTelemetry span when OpenTelemetry output is on. Each span is its own trace,
	/// linked to whatever was running when the render happened, so a long-lived circuit doesn't collect
	/// thousands of child spans. Default: <see cref="TelemetrySpans.None"/>.
	/// </summary>
	public TelemetrySpans OpenTelemetrySpans { get; set; } = TelemetrySpans.None;

	/// <summary>
	/// When OpenTelemetry is enabled, controls whether metrics are emitted via Meter.
	/// Default: true.
	/// </summary>
	public bool EnableOtelMetrics { get; set; } = true;
}
