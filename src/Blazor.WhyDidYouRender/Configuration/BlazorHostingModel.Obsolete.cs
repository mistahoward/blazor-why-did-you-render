namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>
/// The Blazor hosting models. Only used by 3.x settings that do nothing in 4.0, because tracking works the same on
/// every hosting model. Removed in 5.0.
/// </summary>
[Obsolete(ObsoleteMessages.TypeOfRemovedSetting, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
public enum BlazorHostingModel
{
	/// <summary>
	/// Blazor Server hosting model.
	/// Components run on the server and UI updates are sent to the client via SignalR.
	/// </summary>
	Server = 0,

	/// <summary>
	/// Blazor WebAssembly hosting model.
	/// Components run entirely in the browser using WebAssembly.
	/// </summary>
	WebAssembly = 1,

	/// <summary>
	/// Server-Side Rendering (SSR) hosting model.
	/// Components are pre-rendered on the server and sent as static HTML.
	/// </summary>
	ServerSideRendering = 2,
}
