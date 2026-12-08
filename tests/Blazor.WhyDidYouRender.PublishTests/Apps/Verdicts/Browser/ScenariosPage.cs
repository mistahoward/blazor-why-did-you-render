using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Verdicts;

/// <summary>
/// Runs the same scenarios in a browser, as a page of Apps/TrackedPages. What they print goes to the browser's console.
/// The page isn't tracked, so nothing else is reported there.
/// </summary>
[Route("/Scenarios")]
public sealed class ScenariosPage : ComponentBase
{
	private string _state = "Running";

	protected override async Task OnInitializedAsync()
	{
		Console.WriteLine(
			$"runtime IsDynamicCodeSupported={RuntimeFeature.IsDynamicCodeSupported} IsDynamicCodeCompiled={RuntimeFeature.IsDynamicCodeCompiled}"
		);
		await Scenarios.RunAsync();
		_state = "Done";
	}

	protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _state);
}
