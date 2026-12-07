using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// What the default settings mean for an app that isn't served by ASP.NET Core and isn't in a browser, so the browser
/// console is on. It lives here, not in the library, so nothing in production can skip the server's browser console guard
/// with it. Tests change it with <c>with</c>.
/// </summary>
internal static class TestTrackingOptions
{
	public static TrackingOptions Default { get; } = TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false);
}
