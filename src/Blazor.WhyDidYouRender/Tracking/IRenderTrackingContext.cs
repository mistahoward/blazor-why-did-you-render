namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// What a tracker needs from its DI scope: the current options and somewhere to send render events.
/// One per scope (a circuit, an SSR request, a WebAssembly app or a WebView), so events never cross users.
/// </summary>
internal interface IRenderTrackingContext
{
	/// <summary>The current options. A new snapshot replaces this one when configuration reloads.</summary>
	TrackingOptions Options { get; }

	void Publish(RenderEvent renderEvent);

	/// <summary>Sends a warning about a component to every output. Called on the renderer's thread.</summary>
	void PublishWarning(TrackingWarning warning);

	/// <summary>
	/// Reports a failure inside tracking. The tracker calls this at most once per component type and kind of
	/// failure. Depending on the failure it has either stopped tracking that instance or carried on without the
	/// piece it couldn't get (one unreadable field, a handler's name, a sink that threw).
	/// </summary>
	void ReportFailure(TrackingFailure failure, Type componentType, Exception exception);
}
