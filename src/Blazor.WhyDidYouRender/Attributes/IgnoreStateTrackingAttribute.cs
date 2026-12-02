using System;

namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Don't compare this component's fields. Its parameters are still compared, and its renders still reported, but the
/// renders it asks for itself (events, <c>StateHasChanged</c>) are never called avoidable.
/// </summary>
/// <remarks>
/// <code>
/// [IgnoreStateTracking("Holds a large cache that doesn't change what it shows")]
/// public partial class ReportViewer : TrackedComponentBase
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed partial class IgnoreStateTrackingAttribute : Attribute
{
	/// <summary>A note for whoever reads the code. WhyDidYouRender doesn't show it.</summary>
	public string? Reason { get; }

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
