namespace Blazor.WhyDidYouRender;

/// <summary>
/// WhyDidYouRender's session for the current DI scope: a circuit in Interactive Server, a request in static
/// SSR, the app in WebAssembly, the WebView in MAUI Hybrid. Use it to show which session a page's renders are
/// logged under.
/// </summary>
/// <remarks>
/// <para>
/// Get it from an injected <see cref="IServiceProvider"/> with <c>GetService&lt;IRenderTrackingSession&gt;()</c>, and
/// show nothing when that's null. Injecting it directly throws wherever WhyDidYouRender isn't registered, like in
/// production when the app only registers it in development.
/// </para>
/// <para>
/// In a tracked component, mark that provider <c>[Inject, IgnoreState]</c> if the session is all you get from it.
/// Without <c>[IgnoreState]</c>, renders that changed nothing are "can't tell", never "avoidable". An <c>@inject</c>
/// directive can't take an attribute, so declare the property in <c>@code</c>.
/// </para>
/// </remarks>
public interface IRenderTrackingSession
{
	/// <summary>A short random id, for telling sessions apart in output. Not unique enough to be a key.</summary>
	string Id { get; }
}
