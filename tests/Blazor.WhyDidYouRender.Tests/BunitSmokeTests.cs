using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Proves bUnit resolves and renders on every target framework. The v4 tracking tests build on it.
/// </summary>
public class BunitSmokeTests
{
	[Fact]
	public void Renders_a_component_and_handles_a_click()
	{
		using var context = new BunitContext();

		var cut = context.Render<ClickCounter>();
		Assert.Equal("0", cut.Find("button").TextContent);

		cut.Find("button").Click();
		Assert.Equal("1", cut.Find("button").TextContent);
	}

	private sealed class ClickCounter : ComponentBase
	{
		private int _count;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => _count++));
			builder.AddContent(2, _count);
			builder.CloseElement();
		}
	}
}
