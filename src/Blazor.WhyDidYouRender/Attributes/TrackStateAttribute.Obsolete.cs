using System.ComponentModel;

namespace Blazor.WhyDidYouRender.Attributes;

// 3.x properties, kept so 3.x code still compiles. Removed in 5.0.
public sealed partial class TrackStateAttribute
{
	/// <summary>
	/// Does nothing in 4.0: a value with <c>[TrackState]</c> is compared with its own <c>Equals</c> and, if its type is
	/// immutable, field by field as well.
	/// </summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool UseCustomComparer { get; set; }
}
