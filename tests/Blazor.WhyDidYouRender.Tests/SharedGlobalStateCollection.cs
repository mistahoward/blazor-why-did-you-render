namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Tests that touch process-wide state: <c>ActivityListener</c>/<c>MeterListener</c>, which see every
/// activity and measurement in the process, and the type-metadata caches that Hot Reload clears.
/// xUnit runs this collection on its own, after the parallel collections, so they can't interfere.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedGlobalStateCollection
{
	public const string Name = "Shared global state";
}
