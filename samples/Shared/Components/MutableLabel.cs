namespace Blazor.WhyDidYouRender.Samples.Shared.Components;

/// <summary>A mutable parameter: the same instance may have changed inside, so the tracker can't tell.</summary>
public sealed class MutableLabel
{
	public string Text { get; set; } = "";
}
