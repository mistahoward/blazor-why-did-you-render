namespace Blazor.WhyDidYouRender;

/// <summary>
/// WhyDidYouRender's session for the current DI scope: a circuit in Interactive Server, a request in static
/// SSR, the app in WebAssembly, the WebView in MAUI Hybrid. Inject it to show which session a page's renders
/// are logged under.
/// </summary>
public interface IRenderTrackingSession
{
	/// <summary>A short random id, for telling sessions apart in output. Not unique enough to be a key.</summary>
	string Id { get; }
}
