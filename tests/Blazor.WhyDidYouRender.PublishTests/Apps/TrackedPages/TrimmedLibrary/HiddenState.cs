using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
#if KEPT
namespace KeptLibrary;

#else
namespace TrimmedLibrary;

#endif

/// <summary>Something that changes in place, which the tracker can't see into.</summary>
public sealed class Cart
{
	public int Count { get; private set; }

	public void Add() => Count++;
}

/// <summary>Static state, which the tracker can't see at all.</summary>
public static class Store
{
	public static int Count { get; set; }
}

/// <summary>A page that shows a count, with a button that adds to it.</summary>
public abstract class CountingPage : TrackedComponentBase
{
	protected abstract int Count { get; }

	protected abstract void Add();

	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		builder.OpenElement(0, "button");
		builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, Add));
		builder.AddContent(2, $"Count: {Count}");
		builder.CloseElement();
	}
}

/// <summary>Only the tracker reads Version, so the trimmer removes it. Then nothing says that the cart it shows changed.</summary>
public abstract class IgnoresWhatItShows : CountingPage
{
	[IgnoreState]
	private readonly Cart _cart = new();

	[TrackState]
	private int Version => _cart.Count;

	protected override int Count => _cart.Count;

	protected override void Add() => _cart.Add();
}

/// <summary>The same, without [IgnoreState]: nothing but Version ever said that the store changed.</summary>
public abstract class ShowsStaticState : CountingPage
{
	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Store.Count;

	protected override void Add() => Store.Count++;
}
