namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// One place render events go: ILogger, OpenTelemetry, the browser console. The session calls each one in
/// its own try/catch, and turns off only the one that failed.
/// </summary>
internal interface IRenderEventSink
{
	/// <summary>A short name for logs, like "logger" or "browser console".</summary>
	string Name { get; }

	/// <summary>Whether the options ask for this output at all. Checked on every event, so a reload takes effect at once.</summary>
	bool IsEnabled(TrackingOptions options);

	void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options);

	/// <summary>Writes a warning about something a component did, apart from any one render.</summary>
	void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options);
}
