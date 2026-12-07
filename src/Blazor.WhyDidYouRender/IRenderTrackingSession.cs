namespace Blazor.WhyDidYouRender;

/// <summary>
/// WhyDidYouRender's session for the current DI scope: a circuit in Interactive Server, a request in static
/// SSR, the app in WebAssembly, the WebView in MAUI Hybrid. Use it to show which session a page's renders are
/// logged under.
/// </summary>
/// <remarks>
/// Get it from an injected <see cref="IServiceProvider"/> with <c>GetService&lt;IRenderTrackingSession&gt;()</c>, and
/// show nothing when that's null. Injecting it directly throws wherever WhyDidYouRender isn't registered, like in
/// production when the app only registers it in development.
/// </remarks>
public interface IRenderTrackingSession
{
	/// <summary>A short random id, for telling sessions apart in output. Not unique enough to be a key.</summary>
	string Id { get; }
}
