using Blazor.WhyDidYouRender.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// A tracked button that counts its clicks, for tests of what happens around a render rather than in it. Test classes share
/// this type, so don't use it where tracking fails: a failure is reported once per component type.
/// </summary>
internal sealed class Counter : TrackedComponentBase
{
	private int _count;

	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		builder.OpenElement(0, "button");
		builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, Increment));
		builder.AddContent(2, _count);
		builder.CloseElement();
	}

	private void Increment() => _count++;
}
