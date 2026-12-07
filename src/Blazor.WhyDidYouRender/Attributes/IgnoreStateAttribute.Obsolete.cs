using System.ComponentModel;

namespace Blazor.WhyDidYouRender.Attributes;

// 3.x properties, kept so 3.x code still compiles. Removed in 5.0.
public sealed partial class IgnoreStateAttribute
{
	/// <summary>Does nothing in 4.0: ignored fields are never logged.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogExclusion { get; set; }

	/// <summary>Does nothing in 4.0: an ignored field stays ignored in every derived class.</summary>
	[Obsolete(
		ObsoleteMessages.AttributePropertyDoesNothing,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool ApplyToInheritedClasses { get; set; } = true;
}
