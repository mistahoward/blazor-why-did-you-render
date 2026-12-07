namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>
/// The messages on what this package keeps only so 3.x code compiles. The main package has its own copy of the guide's
/// address, because its <c>ObsoleteMessages</c> is internal to it; <c>MigrationGuideTests</c> checks both packages.
/// </summary>
internal static class ObsoleteMessages
{
	/// <summary>The guide as of this build's release tag, or main for a local -dev build, like the main package's.</summary>
	public const string MigrationGuide =
		"https://github.com/mistahoward/blazor-why-did-you-render/blob/" + GuideRef.Name + "/docs/migrating-to-v4.md";

	/// <summary>The main package's id, so one <c>NoWarn</c> entry silences both packages. It can never change.</summary>
	public const string DiagnosticId = "WDYR001";

	/// <summary>Where the IDE's link for <see cref="DiagnosticId"/> goes: the guide's section on silencing it.</summary>
	public const string UrlFormat = MigrationGuide + "#wdyr001-silencing-the-3x-warnings";

	public const string AddWhyDidYouRenderAspire =
		"Use AddWhyDidYouRenderTelemetry instead. This still works in 4.0, and is removed in 5.0. See "
		+ MigrationGuide
		+ "#addwhydidyourenderaspire";
}
