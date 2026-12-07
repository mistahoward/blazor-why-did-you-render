namespace Blazor.WhyDidYouRender.Attributes;

/// <summary>
/// Always compares this field or property between renders, ahead of <c>MaxTrackedFieldsPerComponent</c> and even with
/// <c>AutoTrackFields</c> off. It's compared by value, with the type's own <c>Equals</c> and, for an immutable type,
/// every field as well, so a new record with the same values isn't a change.
/// </summary>
/// <remarks>
/// Fields that aren't <c>readonly</c> are tracked without it: simple values and structs, tuples included, by value, and
/// other objects by reference. It also works on a computed property with no backing field, and on a <c>[Parameter]</c>.
/// <code>
/// [TrackState]
/// private Filter _filter = new("all");
///
/// [TrackState(TrackCollectionContents = true)]
/// private readonly List&lt;string&gt; _tags = [];
/// </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed partial class TrackStateAttribute : Attribute
{
	/// <summary>
	/// <c>0</c> compares an object by reference only, and a struct or tuple still by value. Any other value (the default is
	/// <c>1</c>) compares by value, with the type's own <c>Equals</c> and, for an immutable type, every field as well,
	/// nested objects included.
	/// </summary>
	public int MaxComparisonDepth { get; set; } = 1;

	/// <summary>
	/// Copies the collection's elements at every render and compares the copies, so items added, removed or replaced
	/// in place are changes. It copies up to 1,000 elements, from lists, arrays, sets and dictionaries; it never
	/// enumerates a lazy sequence such as an <c>IQueryable</c>.
	/// </summary>
	/// <remarks>
	/// The copy holds the elements themselves, so a change inside a mutable element looks the same. Keep the elements
	/// immutable, such as records, for the tracker to see every change. It holds nothing else either, so renders where the
	/// items didn't change are "can't tell" for a collection that can hold more than those, such as a page with a total
	/// count. The copy costs time at every render.
	/// On a value that isn't a collection, it does nothing: the value is compared as if this weren't set.
	/// </remarks>
	public bool TrackCollectionContents { get; set; } = false;

	/// <summary>A note for whoever reads the code. WhyDidYouRender doesn't show it.</summary>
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
