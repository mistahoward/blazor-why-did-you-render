namespace Blazor.WhyDidYouRender.Samples.Shared.Components;

/// <summary>An immutable parameter: the tracker can tell whether a new one equals the old.</summary>
public sealed record Badge(string Level, int Stars);

/// <summary>A mutable parameter: the same instance may have changed inside, so the tracker can't tell.</summary>
public sealed class MutableLabel
{
	public string Text { get; set; } = "";
}
