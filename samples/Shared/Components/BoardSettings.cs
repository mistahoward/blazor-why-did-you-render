namespace Blazor.WhyDidYouRender.Samples.Shared.Components;

/// <summary>The settings from issue #13: created once by the parent and passed down unchanged.</summary>
public sealed record BoardSettings(string Density, bool ShowArchived);
