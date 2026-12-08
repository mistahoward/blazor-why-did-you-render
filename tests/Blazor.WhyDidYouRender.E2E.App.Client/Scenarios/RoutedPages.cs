using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blazor.WhyDidYouRender.E2E.App.Client.Scenarios;

// A page's render mode is part of its class, so there's one page per mode. Their routes win over ScenarioHost's, which
// has parameters where these have words.

[Route("/e2e/static/routed-page")]
public sealed class StaticPage : RoutedPage;

[Route("/e2e/server/routed-page"), PageRenderMode("server")]
public sealed class ServerPage : RoutedPage;

[Route("/e2e/wasm/routed-page"), PageRenderMode("wasm")]
public sealed class WasmPage : RoutedPage;

[Route("/e2e/auto/routed-page"), PageRenderMode("auto")]
public sealed class AutoPage : RoutedPage;

/// <summary>What <c>@rendermode</c> makes for a page written in Razor.</summary>
internal sealed class PageRenderModeAttribute(string mode) : RenderModeAttribute
{
	public override IComponentRenderMode Mode =>
		mode switch
		{
			"server" => RenderMode.InteractiveServer,
			"wasm" => RenderMode.InteractiveWebAssembly,
			"auto" => RenderMode.InteractiveAuto,
			_ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Use server, wasm or auto."),
		};
}
