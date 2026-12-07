namespace Blazor.WhyDidYouRender;

/// <summary>
/// The names WhyDidYouRender's OpenTelemetry output uses. Add the source and meter to your OpenTelemetry
/// setup: <c>.AddSource(WhyDidYouRenderTelemetry.ActivitySourceName)</c> for spans and
/// <c>.AddMeter(WhyDidYouRenderTelemetry.MeterName)</c> for metrics.
/// </summary>
public static class WhyDidYouRenderTelemetry
{
	/// <summary>The <see cref="System.Diagnostics.ActivitySource"/> name for render spans.</summary>
	public const string ActivitySourceName = "Blazor.WhyDidYouRender";

	/// <summary>The <see cref="System.Diagnostics.Metrics.Meter"/> name for render metrics.</summary>
	public const string MeterName = "Blazor.WhyDidYouRender";

	/// <summary>Counter of tracked renders, tagged with <see cref="ComponentTag"/>, <see cref="TriggerTag"/> and <see cref="VerdictTag"/>.</summary>
	public const string RendersInstrument = "blazor.whydidyourender.renders";

	/// <summary>Histogram of how long each render's <c>BuildRenderTree</c> took, in seconds, with the same tags.</summary>
	public const string RenderDurationInstrument = "blazor.whydidyourender.render.duration";

	/// <summary>Counter of warnings about what a component did, tagged with <see cref="ComponentTag"/> and <see cref="WarningTag"/>.</summary>
	public const string WarningsInstrument = "blazor.whydidyourender.warnings";

	/// <summary>The span name for a render.</summary>
	public const string RenderSpanName = "WhyDidYouRender.Render";

	/// <summary>The component's type name, with generic arguments. On metrics and spans.</summary>
	public const string ComponentTag = "whydidyourender.component";

	/// <summary>
	/// What asked for the render: first, intentional, event, state_has_changed, parameters, lifecycle or none.
	/// A render can have several causes at once (an event handler that also called <c>StateHasChanged</c>, say),
	/// but the tag holds one, the first that applies in that order: first for a first render, then intentional,
	/// event, state_has_changed, parameters and lifecycle, and none when nothing was seen.
	/// </summary>
	public const string TriggerTag = "whydidyourender.trigger";

	/// <summary>The render's verdict: first_render, necessary, avoidable or undetermined.</summary>
	public const string VerdictTag = "whydidyourender.verdict";

	/// <summary>The component instance's render number, counting from 1 for its first render. On spans only.</summary>
	public const string RenderNumberTag = "whydidyourender.render_number";

	/// <summary>
	/// The id of the tracking session the render happened in: one per circuit, SSR request, WebAssembly app or
	/// WebView. On spans only, since it would give metrics a new series per session.
	/// </summary>
	public const string SessionTag = "whydidyourender.session";

	/// <summary>What a warning is about. Today that's only state_has_changed_off_renderer_thread.</summary>
	public const string WarningTag = "whydidyourender.warning";
}
