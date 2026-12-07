namespace Blazor.WhyDidYouRender.E2E.App.Client.Scenarios;

/// <summary>A service that changes without the component's fields changing, so the tracker can't see whether it did.</summary>
public sealed class Cart
{
	public int Items { get; private set; }

	public void Add() => Items++;
}
