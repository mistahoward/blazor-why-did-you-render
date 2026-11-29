namespace Blazor.WhyDidYouRender.E2E.App.Client.Scenarios;

/// <summary>
/// A reference-type parameter. Blazor can't tell it's unchanged, so a child taking it re-renders whenever its parent does.
/// </summary>
public sealed class ChildSettings(string label)
{
	public string Label { get; } = label;
}
