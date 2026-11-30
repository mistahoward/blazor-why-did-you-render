using Blazor.WhyDidYouRender.Configuration;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// An immutable snapshot of the settings the tracker reads on every render, with the filters already
/// compiled. A new snapshot replaces it when configuration reloads, so a render never sees half of one.
/// </summary>
internal sealed class TrackingOptions
{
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

	public static TrackingOptions From(WhyDidYouRenderConfig config) =>
		new()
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
		};
}
