using Blazor.WhyDidYouRender.Attributes;
using Microsoft.AspNetCore.Components;
using TrimmedLibrary;

namespace TrackedPages;

[Route("/IgnoredFromTrimmedLibrary")]
public sealed class IgnoredFromTrimmedLibrary : IgnoresWhatItShows;

[Route("/StaticFromTrimmedLibrary")]
public sealed class StaticFromTrimmedLibrary : ShowsStaticState;

[Route("/HttpClientFromTrimmedLibrary")]
public sealed class HttpClientFromTrimmedLibrary : ShowsAnHttpClient;

[Route("/IgnoredFromKeptLibrary")]
public sealed class IgnoredFromKeptLibrary : KeptLibrary.IgnoresWhatItShows;

[Route("/StaticFromKeptLibrary")]
public sealed class StaticFromKeptLibrary : KeptLibrary.ShowsStaticState;

[Route("/IgnoredWithKeptProperty")]
public sealed class IgnoredWithKeptProperty : KeepsTheProperty;

[Route("/StaticWithKeptProperty")]
public sealed class StaticWithKeptProperty : KeepsTheStaticProperty;

[Route("/IgnoredWithShownProperty")]
public sealed class IgnoredWithShownProperty : ShowsTheProperty;

[Route("/StaticWithShownProperty")]
public sealed class StaticWithShownProperty : ShowsTheStaticProperty;

/// <summary>The same property on a page of the app's own, which is kept with the page.</summary>
[Route("/IgnoredOnItsOwn")]
public sealed class IgnoredOnItsOwn : CountingPage
{
	[IgnoreState]
	private readonly Cart _cart = new();

	[TrackState]
	private int Version => _cart.Count;

	protected override int Count => _cart.Count;

	protected override void Add() => _cart.Add();
}

[Route("/StaticOnItsOwn")]
public sealed class StaticOnItsOwn : CountingPage
{
	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Store.Count;

	protected override void Add() => Store.Count++;
}
