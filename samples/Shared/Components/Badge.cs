namespace Blazor.WhyDidYouRender.Samples.Shared.Components;

/// <summary>An immutable parameter: the tracker can tell whether a new one equals the old.</summary>
public sealed record Badge(string Level, int Stars);
