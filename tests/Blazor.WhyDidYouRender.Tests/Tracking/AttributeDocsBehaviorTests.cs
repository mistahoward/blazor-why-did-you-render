using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// What docs/configuration.md, docs/getting-started.md and the XML docs say the settings and attributes do to a render's
/// verdict. If one of these has to change, change the sentence it's about too.
/// </summary>
public class AttributeDocsBehaviorTests
{
	[Theory]
	[InlineData(false, null)]
	[InlineData(true, nameof(AsksForStateTracking))]
	public async Task StateTrackingOptions_cannot_turn_on_what_the_app_turned_off(bool enableStateTracking, string? excluded)
	{
		var config = new WhyDidYouRenderConfig { EnableStateTracking = enableStateTracking };
		if (excluded is not null)
			config.ExcludeFromStateTracking = [excluded];

		var (render, _) = await RenderAgain<AsksForStateTracking>(config, component => component.Count++);

		Assert.Empty(render.StateChanges);
		AssertCannotSeeInside(render, "Count");
	}

	/// <summary>Renders a component, changes it, has it ask for another render, and returns that one and what it shows.</summary>
	private static async Task<(RenderEvent Render, string Markup)> RenderAgain<TComponent>(
		WhyDidYouRenderConfig config,
		Action<TComponent> change
	)
		where TComponent : Refreshable
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TrackingOptions.From(config, isBrowser: false));
		using var _ = bunit;
		var cut = bunit.Render<TComponent>();

		await cut.InvokeAsync(() =>
		{
			change(cut.Instance);
			cut.Instance.Refresh();
		});

		Assert.Equal(2, tracking.EventsFor<TComponent>().Count);
		Assert.Empty(tracking.Failures);
		return (tracking.LastFor<TComponent>(), cut.Markup);
	}

	private static void AssertCannotSeeInside(RenderEvent render, params string[] fields)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(fields, render.UnobservedFields);
	}

	private abstract class Refreshable : TrackedComponentBase
	{
		public void Refresh() => StateHasChanged();
	}

	[StateTrackingOptions(EnableStateTracking = true)]
	private sealed class AsksForStateTracking : Refreshable
	{
		public int Count { get; set; }
	}
}
