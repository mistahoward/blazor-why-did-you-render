using System;

namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Provides fine-grained control over state tracking behavior for a specific component.
/// This attribute allows customizing state tracking settings at the component level,
/// overriding global configuration for the decorated component.
/// </summary>
/// <remarks>
/// Use this attribute when you need different state tracking behavior for specific components
/// compared to the global configuration. This is useful for performance-critical components
/// or components with unique state tracking requirements.
///
/// Example usage:
/// <code>
/// [StateTrackingOptions(MaxFields = 20, AutoTrackSimpleTypes = false)]
/// public class CustomComponent : ComponentBase
/// {
///     // Only explicitly marked fields will be tracked, max 20 fields
/// }
///
/// [StateTrackingOptions(EnableStateTracking = false)]
/// public class NoStateTrackingComponent : ComponentBase
/// {
///     // State tracking completely disabled for this component
/// }
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class StateTrackingOptionsAttribute : Attribute
{
	/// <summary>
	/// Gets or sets whether state tracking is enabled for this component.
	/// When not set, uses global configuration. When false, no state tracking will occur regardless of other settings.
	/// Default is true.
	/// </summary>
	public bool EnableStateTracking { get; set; } = true;

	/// <summary>
	/// Gets or sets whether simple value types should be automatically tracked.
	/// When false, only fields with [TrackState] attribute will be tracked.
	/// Default is true.
	/// </summary>
	public bool AutoTrackSimpleTypes { get; set; } = true;

	/// <summary>
	/// Gets or sets the maximum number of fields to track for this component.
	/// Helps prevent performance issues with components that have many fields.
	/// Default is -1 (use global configuration).
	/// </summary>
	public int MaxFields { get; set; } = -1;

	/// <summary>
	/// Gets or sets whether state changes should be logged for this component.
	/// When false, state changes won't appear in diagnostic output.
	/// Default is true.
	/// </summary>
	public bool LogStateChanges { get; set; } = true;

	/// <summary>
	/// Gets or sets the maximum depth for complex object comparison.
	/// Only applies to fields with [TrackState(UseCustomComparer = true)].
	/// Default is -1 (use global configuration).
	/// </summary>
	public int MaxComparisonDepth { get; set; } = -1;

	/// <summary>
	/// Gets or sets whether to track inherited fields from base classes.
	/// When false, only fields declared directly in this component are tracked.
	/// Default is true.
	/// </summary>
	public bool TrackInheritedFields { get; set; } = true;

	/// <summary>
	/// Gets or sets a custom description for this component's state tracking configuration.
	/// This description will be included in diagnostic output.
	/// </summary>
	public string? Description { get; set; }

	/// <summary>
	/// Initializes a new instance of the <see cref="StateTrackingOptionsAttribute"/> class.
	/// </summary>
	public StateTrackingOptionsAttribute() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="StateTrackingOptionsAttribute"/> class with a description.
	/// </summary>
	/// <param name="description">A description of the state tracking configuration for this component.</param>
	public StateTrackingOptionsAttribute(string description)
	{
		Description = description;
	}
}
