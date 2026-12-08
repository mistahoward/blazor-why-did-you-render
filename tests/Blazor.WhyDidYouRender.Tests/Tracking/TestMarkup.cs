using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Markup that test components share.</summary>
internal static class TestMarkup
{
	/// <summary>A button whose click goes through the component (its receiver), as Razor's @onclick does.</summary>
	public static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
	}
}
