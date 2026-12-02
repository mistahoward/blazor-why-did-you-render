namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>
/// The messages on what this package keeps only so 3.x code compiles. The main package has its own copy of the guide's
/// address, because its <c>ObsoleteMessages</c> is internal to it; <c>MigrationGuideTests</c> checks both packages.
/// </summary>
internal static class ObsoleteMessages
{
	public const string MigrationGuide = "https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md";

	public const string AddWhyDidYouRenderAspire =
		"Use AddWhyDidYouRenderTelemetry instead. This still works in 4.0, and is removed in 5.0. See "
		+ MigrationGuide
		+ "#addwhydidyourenderaspire";
}
