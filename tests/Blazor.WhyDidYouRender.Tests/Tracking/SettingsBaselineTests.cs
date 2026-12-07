using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>New settings start every component over: what the last render saw, it saw under other rules.</summary>
public class SettingsBaselineTests
{
	[Fact]
	public async Task A_component_with_nothing_to_compare_starts_over_when_the_settings_change()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Empty>();

		tracking.Options = TestTrackingOptions.Default with { FrequentRenderThreshold = 7 };
		await cut.InvokeAsync(cut.Instance.Redraw);
		await cut.InvokeAsync(cut.Instance.Redraw);

		Assert.Equal(
			[RenderVerdict.FirstRender, RenderVerdict.FirstRender, RenderVerdict.Avoidable],
			tracking.EventsFor<Empty>().Select(render => render.Verdict)
		);
	}

	[Fact]
	public async Task A_component_that_only_captures_attributes_starts_over_too()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackParameterChanges = false });
		using var _ = bunit;
		var cut = bunit.Render<Splatting>(p => p.AddUnmatched("class", "a"));

		tracking.Options = TestTrackingOptions.Default;
		cut.Render(p => p.AddUnmatched("class", "a"));
		await cut.InvokeAsync(cut.Instance.Redraw);
		// This setting changes nothing about what is compared, but the settings are still others.
		tracking.Options = TestTrackingOptions.Default with
		{
			FrequentRenderThreshold = 7,
		};
		await cut.InvokeAsync(cut.Instance.Redraw);
		await cut.InvokeAsync(cut.Instance.Redraw);

		Assert.Equal(
			[
				RenderVerdict.FirstRender,
				RenderVerdict.FirstRender,
				RenderVerdict.Avoidable,
				RenderVerdict.FirstRender,
				RenderVerdict.Avoidable,
			],
			tracking.EventsFor<Splatting>().Select(render => render.Verdict)
		);
	}

	private class Empty : TrackedComponentBase
	{
		public void Redraw() => StateHasChanged();
	}

	private sealed class Splatting : Empty
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }
	}
}
