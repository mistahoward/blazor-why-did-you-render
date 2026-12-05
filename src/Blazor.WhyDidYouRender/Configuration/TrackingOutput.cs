using System;

namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>
/// Output destinations for render tracking logs.
/// </summary>
[Flags]
public enum TrackingOutput
{
	/// <summary>
	/// No output.
	/// </summary>
	None = 0,

	/// <summary>
	/// Render logs through <c>ILogger</c>: the server console, the IDE's output window, or wherever the app's logging
	/// goes. In WebAssembly that's the browser console.
	/// </summary>
	Console = 1,

	/// <summary>
	/// The user's own browser console, one collapsed group per render. Prerendered and static renders happen before
	/// there's a browser connection, so they aren't sent.
	/// </summary>
	BrowserConsole = 2,

	/// <summary>
	/// <see cref="Console"/> and <see cref="BrowserConsole"/>, the default. In WebAssembly, where <c>ILogger</c> already
	/// writes to the browser console, it's the browser console alone.
	/// </summary>
	Both = Console | BrowserConsole,

	/// <summary>
	/// Still works in 4.0, as a second name for <see cref="Console"/>: render logs go through <c>ILogger</c>, so they
	/// reach whatever logging the app has set up, Aspire's included.
	/// </summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	Logger = 4,

	/// <summary>
	/// OpenTelemetry metrics (and spans, when <see cref="WhyDidYouRenderConfig.OpenTelemetrySpans"/> asks for them),
	/// under the names in <see cref="WhyDidYouRenderTelemetry"/>.
	/// </summary>
	OpenTelemetry = 8,
}
