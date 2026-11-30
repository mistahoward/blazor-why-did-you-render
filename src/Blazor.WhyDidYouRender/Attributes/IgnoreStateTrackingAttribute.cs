using System;

namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Marks a component class to be completely excluded from state tracking during render analysis.
/// When applied to a component, no fields or properties will be tracked for state changes,
/// regardless of their types or other attributes.
/// </summary>
/// <remarks>
/// Use this attribute on components where state tracking is not needed or would cause
/// performance issues. Parameter tracking and other WhyDidYouRender features will still work.
///
/// Example usage:
/// <code>
/// [IgnoreStateTracking]
/// public class PerformanceCriticalComponent : ComponentBase
/// {
///     // No state tracking will occur for any fields in this component
/// }
///
/// [IgnoreStateTracking("This component has complex state that doesn't affect rendering")]
/// public class DataProcessingComponent : ComponentBase
/// {
///     // State changes won't be tracked
/// }
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class IgnoreStateTrackingAttribute : Attribute
{
	/// <summary>
	/// Gets the reason why state tracking is disabled for this component.
	/// This is used for documentation and diagnostic purposes.
	/// </summary>
	public string? Reason { get; }

	/// <summary>
	/// Gets or sets whether this exclusion should be logged for diagnostic purposes.
	/// When true, the state tracking system will log that this component was explicitly excluded.
	/// Default is false to avoid log noise.
	/// </summary>
	public bool LogExclusion { get; set; } = false;

	/// <summary>
	/// Gets or sets whether this exclusion should apply to derived classes.
	/// When true (default), classes that inherit from this component will also have state tracking disabled.
	/// When false, derived classes can re-enable state tracking.
	/// </summary>
	public bool ApplyToInheritedClasses { get; set; } = true;

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateTrackingAttribute"/> class.
	/// </summary>
	public IgnoreStateTrackingAttribute() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateTrackingAttribute"/> class with a reason.
	/// </summary>
	/// <param name="reason">The reason why state tracking should be disabled for this component.</param>
	public IgnoreStateTrackingAttribute(string reason)
	{
		Reason = reason;
	}
}
