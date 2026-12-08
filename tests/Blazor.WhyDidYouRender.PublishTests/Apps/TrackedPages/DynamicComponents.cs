using Blazor.WhyDidYouRender.Attributes;
using Microsoft.AspNetCore.Components;
using TrimmedLibrary;

namespace TrackedPages;

// The app's own components, which have no tag in its markup. Dynamic.razor shows the first ones.

public sealed class DynamicFromTrimmedLibrary : ShowsStaticState;

public sealed class DynamicFromKeptLibrary : KeptLibrary.ShowsStaticState;

public sealed class DynamicWithKeptProperty : KeepsTheStaticProperty;

public sealed class DynamicWithShownProperty : ShowsTheStaticProperty;

public sealed class DynamicOnItsOwn : CountingPage
{
	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Store.Count;

	protected override void Add() => Store.Count++;
}

public abstract class OwnBase : CountingPage
{
	[TrackState]
	private int Version => Store.Count;

	protected override int Count => Store.Count;

	protected override void Add() => Store.Count++;
}

public sealed class DynamicThroughOwnBase : OwnBase;

public sealed class AsLayoutFromTrimmedLibrary : ShowsStaticState
{
	[Parameter]
	public RenderFragment? Body { get; set; }
}

// TrackedPageTests has Blazor create these by name, as a Blazor Web App's server does.

public sealed class ByNameFromTrimmedLibrary : ShowsStaticState;

public sealed class ByNameThroughOwnBase : OwnBase;
