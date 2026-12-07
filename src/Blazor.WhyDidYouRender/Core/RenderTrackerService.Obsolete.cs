namespace Blazor.WhyDidYouRender.Core;

/// <summary>
/// Removed in v4. Each tracked component has its own <see cref="Tracking.ComponentRenderTracker"/>, and renders
/// are reported through <c>ILogger</c>, OpenTelemetry and the browser console. Kept as a compile error that
/// points at the migration guide. Removed in 5.0.
/// </summary>
[Obsolete(
	ObsoleteMessages.RenderTrackerService,
	error: true,
	DiagnosticId = ObsoleteMessages.DiagnosticId,
	UrlFormat = ObsoleteMessages.UrlFormat
)]
public sealed class RenderTrackerService
{
	private RenderTrackerService() { }
}
