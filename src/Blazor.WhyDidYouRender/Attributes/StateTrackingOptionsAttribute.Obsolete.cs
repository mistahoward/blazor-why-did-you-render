using System.ComponentModel;

namespace Blazor.WhyDidYouRender.Attributes;

// 3.x properties, kept so 3.x code still compiles. Removed in 5.0.
public sealed partial class StateTrackingOptionsAttribute
{
	/// <summary>Still works in 4.0: the 3.x name of <see cref="AutoTrackFields"/>.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyRenamed,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	public bool AutoTrackSimpleTypes
	{
		get => AutoTrackFields;
		set => AutoTrackFields = value;
	}

	/// <summary>Does nothing in 4.0: the app's <c>Verbosity</c> setting decides how much each render shows.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogStateChanges { get; set; } = true;

	/// <summary>Does nothing in 4.0: how a field is compared depends on its type and on <c>[TrackState]</c>, not on a depth.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxComparisonDepth { get; set; } = -1;
}
