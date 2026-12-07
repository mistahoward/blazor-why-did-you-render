using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>What a threshold of 0 and each <c>[StateTrackingOptions]</c> value do to the renders that get reported.</summary>
public class SettingEffectTests
{
	[Fact]
	public async Task A_frequent_render_threshold_of_zero_flags_nothing()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { FrequentRenderThreshold = 0 });
		using var _ = bunit;
		var cut = bunit.Render<NothingSet>();

		await cut.InvokeAsync(cut.Instance.ChangeEveryField);

		Assert.Equal([false, false], tracking.EventsFor<NothingSet>().Select(render => render.IsFrequent));
	}

	[Fact]
	public async Task A_component_can_leave_out_its_inherited_fields() =>
		Assert.Equal(["_own"], await ChangesSeenIn<OwnFieldsOnly>(TestTrackingOptions.Default));

	[Theory]
	[InlineData(0)]
	[InlineData(50)]
	public async Task A_components_own_field_limit_wins_over_the_setting(int setting)
	{
		var options = TestTrackingOptions.Default with { MaxTrackedFieldsPerComponent = setting };

		Assert.Equal(["_own"], await ChangesSeenIn<OneField>(options));
		Assert.Empty(await ChangesSeenIn<NoFields>(options));
	}

	[Fact]
	public async Task A_component_that_sets_no_field_limit_gets_the_settings() =>
		Assert.Equal(["_own"], await ChangesSeenIn<NothingSet>(TestTrackingOptions.Default with { MaxTrackedFieldsPerComponent = 1 }));

	[Fact]
	public async Task The_attributes_unset_values_are_true_and_win_over_settings_that_are_off()
	{
		var options = TestTrackingOptions.Default with { AutoTrackFields = false, TrackInheritedFields = false };

		Assert.Equal(["_own", "_inherited"], await ChangesSeenIn<NothingSet>(options));
	}

	private static async Task<IEnumerable<string>> ChangesSeenIn<TWidget>(TrackingOptions options)
		where TWidget : Widget
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(options);
		using var _ = bunit;
		var cut = bunit.Render<TWidget>();

		await cut.InvokeAsync(cut.Instance.ChangeEveryField);

		Assert.Equal(2, tracking.EventsFor<TWidget>().Count);
		return tracking.LastFor<TWidget>().StateChanges.Select(change => change.Name);
	}

	[StateTrackingOptions(TrackInheritedFields = false)]
	private sealed class OwnFieldsOnly : Widget
	{
		private int _own;

		protected override void ChangeOwnField() => _own++;
	}

	[StateTrackingOptions(MaxFields = 1)]
	private sealed class OneField : Widget
	{
		private int _own;

		protected override void ChangeOwnField() => _own++;
	}

	[StateTrackingOptions(MaxFields = 0)]
	private sealed class NoFields : Widget
	{
		private int _own;

		protected override void ChangeOwnField() => _own++;
	}

	[StateTrackingOptions]
	private sealed class NothingSet : Widget
	{
		private int _own;

		protected override void ChangeOwnField() => _own++;
	}

	private abstract class Widget : TrackedComponentBase
	{
		private int _inherited;

		public void ChangeEveryField()
		{
			_inherited++;
			ChangeOwnField();
			StateHasChanged();
		}

		protected abstract void ChangeOwnField();
	}
}
