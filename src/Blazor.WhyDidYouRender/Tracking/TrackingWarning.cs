namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>Something a component did that's worth fixing, apart from any one render.</summary>
internal enum TrackingWarningKind
{
	/// <summary>
	/// <c>StateHasChanged</c> ran on a thread other than the component's renderer thread, from a timer or a
	/// <c>Task.Run</c>, say. Blazor throws there, or quietly does nothing when a render is already queued.
	/// </summary>
	StateHasChangedOffRendererThread,
}

/// <summary>One warning about one component instance. Built on the renderer's thread, like a render event.</summary>
internal sealed record TrackingWarning(
	TrackingWarningKind Kind,
	Type ComponentType,
	string ComponentName,
	string? RendererName,
	bool? IsInteractive,
	DateTimeOffset Timestamp
);
