using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class ComponentFilterTests
{
	[Fact]
	public void Allows_everything_with_no_lists() => Assert.True(ComponentFilter.All.Allows(typeof(CounterWidget)));

	[Theory]
	[InlineData("CounterWidget", true)]
	[InlineData("counterwidget", true)]
	[InlineData("Counter*", true)]
	[InlineData("*Widget", true)]
	[InlineData("Grid*", false)]
	public void Include_names_match_case_insensitively_with_wildcards(string pattern, bool allowed) =>
		Assert.Equal(allowed, new ComponentFilter([pattern], null).Allows(typeof(CounterWidget)));

	[Fact]
	public void A_cached_answer_allocates_nothing()
	{
		// Allows runs on every render of every component, so its hot path mustn't make garbage.
		var filter = new ComponentFilter(["Counter*"], null);
		Assert.True(filter.Allows(typeof(CounterWidget)));

		var before = GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 100; i++)
			filter.Allows(typeof(CounterWidget));

		Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[Fact]
	public void Exclusions_win_over_inclusions()
	{
		var filter = new ComponentFilter(["*"], ["CounterWidget"]);

		Assert.False(filter.Allows(typeof(CounterWidget)));
	}

	[Fact]
	public void Namespace_patterns_match_the_full_type_name()
	{
		var thisNamespace = typeof(CounterWidget).Namespace!;

		Assert.True(new ComponentFilter(null, null, includeNamespaces: [thisNamespace + "*"]).Allows(typeof(CounterWidget)));
		Assert.False(new ComponentFilter(null, null, includeNamespaces: ["Somewhere.Else*"]).Allows(typeof(CounterWidget)));
		Assert.False(new ComponentFilter(null, null, excludeNamespaces: [thisNamespace + "*"]).Allows(typeof(CounterWidget)));
	}

	[Fact]
	public void Name_patterns_only_match_full_names_when_asked_to()
	{
		var fullName = typeof(CounterWidget).FullName!;

		Assert.False(new ComponentFilter([fullName], null).Allows(typeof(CounterWidget)));
		Assert.True(new ComponentFilter([fullName], null, namePatternsMatchFullNames: true).Allows(typeof(CounterWidget)));
	}

	[Fact]
	public void Blank_patterns_are_ignored()
	{
		Assert.True(new ComponentFilter(null, ["", "  "]).Allows(typeof(CounterWidget)));
	}

	private sealed class CounterWidget;
}
