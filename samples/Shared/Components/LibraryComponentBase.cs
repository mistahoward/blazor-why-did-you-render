using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Samples.Shared.Components;

/// <summary>Stands in for a component library's base class, which its components have to inherit.</summary>
public abstract class LibraryComponentBase : ComponentBase
{
	[Parameter]
	public string Class { get; set; } = "child";
}
