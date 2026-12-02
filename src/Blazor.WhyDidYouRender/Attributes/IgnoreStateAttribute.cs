using System;

namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Marks a field or property to be explicitly excluded from state tracking during render analysis.
/// This attribute can be applied to any field or property to opt it out of state change detection,
/// even if it would normally be auto-tracked (like simple value types) or explicitly tracked.
/// </summary>
/// <remarks>
/// Use this attribute when you have fields that change frequently but don't affect rendering,
/// or when you want to exclude performance-sensitive fields from tracking.
///
/// Example usage:
/// <code>
/// [IgnoreState]
/// private string _internalDebugId; // Excluded even though string is normally auto-tracked
///
/// [IgnoreState]
/// private DateTime _lastAccessTime; // Performance-sensitive field
///
/// [IgnoreState("This field is for internal caching only")]
/// private Dictionary&lt;string, object&gt; _cache = new();
/// </code>
///
/// On an <c>[Inject]</c> property, it says the service doesn't change what the component shows, so the service
/// doesn't keep the component's own renders from being called avoidable:
/// <code>
/// [Inject, IgnoreState]
/// private NavigationManager Navigation { get; set; } = default!;
/// </code>
/// On a <c>[Parameter]</c>, it leaves the parameter out of what the tracker watches between renders.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed partial class IgnoreStateAttribute : Attribute
{
	/// <summary>
	/// Gets the reason why this field is excluded from state tracking.
	/// This is used for documentation and diagnostic purposes.
	/// </summary>
	public string? Reason { get; }

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateAttribute"/> class.
	/// </summary>
	public IgnoreStateAttribute() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="IgnoreStateAttribute"/> class with a reason.
	/// </summary>
	/// <param name="reason">The reason why this field should be excluded from state tracking.</param>
	public IgnoreStateAttribute(string reason)
	{
		Reason = reason;
	}
}
