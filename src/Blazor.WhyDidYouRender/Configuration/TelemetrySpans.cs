namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>Which renders get an OpenTelemetry span. Metrics cover every render either way.</summary>
public enum TelemetrySpans
{
	/// <summary>No spans. The default: one span per render adds up fast.</summary>
	None,

	/// <summary>A span for each avoidable render only.</summary>
	Avoidable,

	/// <summary>A span for every render.</summary>
	All,
}
