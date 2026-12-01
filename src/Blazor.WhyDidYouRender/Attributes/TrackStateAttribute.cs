using System;
using System.Collections;

namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Marks a field or property to be explicitly tracked for state changes during render analysis.
/// This attribute is required for complex types (classes, custom structs, collections) to opt them into state tracking.
/// Simple value types (string, int, bool, DateTime, etc.) are tracked automatically without this attribute.
/// </summary>
/// <remarks>
/// Use this attribute when you want to track changes to complex objects that affect component rendering.
/// The state tracking system will monitor changes to the decorated field/property and include them
/// in unnecessary render detection analysis.
///
/// Example usage:
/// <code>
/// [TrackState]
/// private MyCustomStateObject _complexState = new();
///
/// [TrackState]
/// private List&lt;string&gt; _items = new();
///
/// [TrackState(TrackCollectionContents = true)]
/// private Dictionary&lt;string, object&gt; _data = new();
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed partial class TrackStateAttribute : Attribute
{
	/// <summary>
	/// <c>0</c> compares the field by reference only. Any other value (the default is <c>1</c>) compares it by value,
	/// with the type's own <c>Equals</c>, one level deep.
	/// </summary>
	public int MaxComparisonDepth { get; set; } = 1;

	/// <summary>
	/// Gets or sets whether to track changes to collection contents (for IEnumerable types).
	/// When true, changes to collection items will trigger state change detection.
	/// When false (default), only collection reference changes are detected.
	/// </summary>
	/// <remarks>
	/// Enabling this for large collections can significantly impact performance.
	/// Consider using this only for small collections or when collection content changes
	/// are critical for render analysis.
	/// </remarks>
	public bool TrackCollectionContents { get; set; } = false;

	/// <summary>
	/// Gets or sets a custom description for this tracked state field.
	/// This description will be included in diagnostic output to help identify
	/// which state changes triggered renders.
	/// </summary>
	public string? Description { get; set; }

	/// <summary>
	/// Initializes a new instance of the <see cref="TrackStateAttribute"/> class.
	/// </summary>
	public TrackStateAttribute() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="TrackStateAttribute"/> class with a description.
	/// </summary>
	/// <param name="description">A description of what this state field represents.</param>
	public TrackStateAttribute(string description)
	{
		Description = description;
	}
}
