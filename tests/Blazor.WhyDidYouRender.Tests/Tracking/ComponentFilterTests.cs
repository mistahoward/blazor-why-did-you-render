using Blazor.WhyDidYouRender.Configuration;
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

	[Fact]
	public void Options_build_both_filters_from_config()
	{
		var options = TrackingOptions.From(
			new WhyDidYouRenderConfig { ExcludeComponents = ["CounterWidget"], ExcludeFromStateTracking = [typeof(GridWidget).FullName!] }
		);

		Assert.False(options.Components.Allows(typeof(CounterWidget)));
		Assert.True(options.Components.Allows(typeof(GridWidget)));
		Assert.False(options.StateTrackedComponents.Allows(typeof(GridWidget)));
	}

	[Fact]
	public void Options_copy_every_setting_the_tracker_reads_from_config()
	{
		var options = TrackingOptions.From(
			new WhyDidYouRenderConfig
			{
				Enabled = false,
				TrackParameterChanges = false,
				DetectAvoidableRenders = false,
				EnableStateTracking = false,
				AutoTrackFields = false,
				TrackInheritedFields = false,
				MaxTrackedFieldsPerComponent = 7,
				TrackPerformance = false,
				FrequentRerenderThreshold = 12.5,
			}
		);

		Assert.False(options.Enabled);
		Assert.False(options.TrackParameterChanges);
		Assert.False(options.DetectAvoidableRenders);
		Assert.False(options.EnableStateTracking);
		Assert.False(options.AutoTrackFields);
		Assert.False(options.TrackInheritedFields);
		Assert.Equal(7, options.MaxTrackedFieldsPerComponent);
		Assert.False(options.TrackRenderDuration);
		Assert.Equal(12.5, options.FrequentRenderThreshold);
	}

	[Fact]
	public void Each_renamed_setting_reaches_its_own_option()
	{
		var noDetection = TrackingOptions.From(new WhyDidYouRenderConfig { DetectAvoidableRenders = false });
		var noAutoTracking = TrackingOptions.From(new WhyDidYouRenderConfig { AutoTrackFields = false });
		var limits = TrackingOptions.From(new WhyDidYouRenderConfig { MaxChangesListed = 3, MaxTrackedFieldsPerComponent = 7 });

		Assert.Equal((false, true), (noDetection.DetectAvoidableRenders, noDetection.AutoTrackFields));
		Assert.Equal((true, false), (noAutoTracking.DetectAvoidableRenders, noAutoTracking.AutoTrackFields));
		Assert.Equal((3, 7), (limits.MaxChangesListed, limits.MaxTrackedFieldsPerComponent));
	}

	private sealed class CounterWidget;

	private sealed class GridWidget;
}
