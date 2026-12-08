using System.Diagnostics.CodeAnalysis;
using Blazor.WhyDidYouRender.Attributes;

namespace TrimmedLibrary;

/// <summary>The constructor says that the property is needed.</summary>
public abstract class KeepsTheProperty : CountingPage
{
	[IgnoreState]
	private readonly Cart _cart = new();

	[DynamicDependency(nameof(Version))]
	protected KeepsTheProperty() { }

	[TrackState]
	private int Version => _cart.Count;

	protected override int Count => _cart.Count;

	protected override void Add() => _cart.Add();
}

/// <summary>The property is what it shows.</summary>
public abstract class ShowsTheProperty : CountingPage
{
	[IgnoreState]
	private readonly Cart _cart = new();

	[TrackState]
	private int Version => _cart.Count;

	protected override int Count => Version;

	protected override void Add() => _cart.Add();
}

/// <summary>An HttpClient never counts as something the tracker can't see into. This counts in its settings.</summary>
public abstract class ShowsAnHttpClient : CountingPage
{
	private readonly HttpClient _client = new() { MaxResponseContentBufferSize = 1 };

	[TrackState]
	private long Version => _client.MaxResponseContentBufferSize;

	protected override int Count => (int)_client.MaxResponseContentBufferSize - 1;

	protected override void Add() => _client.MaxResponseContentBufferSize++;
}

public abstract class KeepsTheStaticProperty : CountingPage
{
	[DynamicDependency(nameof(Version))]
	protected KeepsTheStaticProperty() { }

	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Store.Count;

	protected override void Add() => Store.Count++;
}

public abstract class ShowsTheStaticProperty : CountingPage
{
	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Version;

	protected override void Add() => Store.Count++;
}
