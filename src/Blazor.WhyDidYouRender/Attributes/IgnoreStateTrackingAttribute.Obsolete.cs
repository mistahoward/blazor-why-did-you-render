using System.ComponentModel;

namespace Blazor.WhyDidYouRender.Attributes;

// 3.x properties, kept so 3.x code still compiles. Removed in 5.0.
public sealed partial class IgnoreStateTrackingAttribute
{
	/// <summary>Does nothing in 4.0: ignored components are never logged.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogExclusion { get; set; }

	/// <summary>Does nothing in 4.0: derived components inherit the attribute, as attributes do.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool ApplyToInheritedClasses { get; set; } = true;
}
