namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Changes the state-tracking settings for one component. When the attribute is there, its <see cref="AutoTrackFields"/>
/// and <see cref="TrackInheritedFields"/> win over the app's settings, even if you didn't set them: they're <c>true</c>
/// then. <see cref="EnableStateTracking"/> can only turn comparing fields off.
/// </summary>
/// <remarks>
/// <code>
/// [StateTrackingOptions(MaxFields = 10, TrackInheritedFields = false)]
/// public partial class OrderGrid : TrackedComponentBase
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed partial class StateTrackingOptionsAttribute : Attribute
{
	/// <summary>
	/// <c>false</c> stops comparing this component's fields. Its parameters still are. <c>true</c>, the default, leaves it
	/// to the app's settings: it can't turn this back on when they have it off, or leave the component out.
	/// </summary>
	public bool EnableStateTracking { get; set; } = true;

	/// <summary>
	/// Whether fields without <c>[TrackState]</c> are compared: simple values and structs, tuples included, by value, and
	/// other objects by reference. When <c>false</c>, only <c>[TrackState]</c> members are. Default: <c>true</c>.
	/// </summary>
	public bool AutoTrackFields { get; set; } = true;

	/// <summary>
	/// The most fields compared for this component, <c>[TrackState]</c> members first. Default: <c>-1</c>, which uses
	/// <c>MaxTrackedFieldsPerComponent</c>.
	/// </summary>
	public int MaxFields { get; set; } = -1;

	/// <summary>
	/// Whether fields declared in base classes are compared. When <c>false</c>, only the ones marked <c>[TrackState]</c>
	/// are. The others can still change, so a component that has any gets "can't tell" instead of avoidable. Default:
	/// <c>true</c>.
	/// </summary>
	public bool TrackInheritedFields { get; set; } = true;

	/// <summary>A note for whoever reads the code. WhyDidYouRender doesn't show it.</summary>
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
