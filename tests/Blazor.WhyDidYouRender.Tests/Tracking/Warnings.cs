using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

internal static class Warnings
{
	public static TrackingWarning OffRendererThread(bool? isInteractive = true) =>
		new(TrackingWarningKind.StateHasChangedOffRendererThread, "Ticker", "Server", isInteractive);
}
