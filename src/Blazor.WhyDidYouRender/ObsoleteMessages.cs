namespace Blazor.WhyDidYouRender;

/// <summary>
/// The messages on everything v4 keeps only so v3 code still compiles. Each one points at its section of the
/// migration guide; <c>MigrationGuideTests</c> checks that every section exists.
/// </summary>
internal static class ObsoleteMessages
{
	public const string MigrationGuide = "https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md";

	public const string InitializeCalls =
		"AddWhyDidYouRender sets everything up in v4, so this call does nothing. Remove it. See "
		+ MigrationGuide
		+ "#remove-the-initialize-calls";

	public const string RenderTrackerService =
		"RenderTrackerService is gone in v4. Each tracked component has its own ComponentRenderTracker, and renders are "
		+ "reported through ILogger, OpenTelemetry and the browser console. See "
		+ MigrationGuide
		+ "#rendertrackerservice-is-gone";
}
