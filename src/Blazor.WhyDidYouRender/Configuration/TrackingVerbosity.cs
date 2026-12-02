namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>
/// Verbosity levels for render tracking output.
/// </summary>
public enum TrackingVerbosity
{
	/// <summary>The verdict alone: one line per render.</summary>
	Minimal,

	/// <summary>Why, what asked for the render and how long it took. The browser console adds a table of the changes.</summary>
	Normal,

	/// <summary><see cref="Normal"/>, and each log line also lists the changes with their values.</summary>
	Verbose,
}
