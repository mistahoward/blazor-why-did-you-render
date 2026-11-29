using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Core;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Regression tests for https://github.com/mistahoward/blazor-why-did-you-render/issues/14:
/// tracking must never keep a component alive, and Enabled = false must track nothing.
/// </summary>
public class TrackingLifetimeTests
{
	private sealed class HeavyComponent : ComponentBase
	{
		[Parameter]
		public string? Text { get; set; }

		// a field that points back at the component, like an event handler or callback would
		private readonly object _selfReference;

		public HeavyComponent() => _selfReference = this;
	}

	[Fact]
	public void PerformanceTracker_WhenDisabled_TracksNothing_EvenWithTrackPerformanceOn()
	{
		var config = new WhyDidYouRenderConfig { Enabled = false, TrackPerformance = true };
		var tracker = new PerformanceTracker(config);
		var component = new HeavyComponent();

		tracker.StartRenderTiming(component);
		var duration = tracker.GetAndResetRenderDuration(component, "OnInitialized");

		Assert.Null(duration);
		Assert.Equal(0, tracker.GetTrackedComponentCount());
	}

	[Fact]
	public void PerformanceTracker_DoesNotKeepComponentsAlive()
	{
		var tracker = new PerformanceTracker(new WhyDidYouRenderConfig { Enabled = true, TrackPerformance = true });

		var weakRef = TrackAndRelease(c =>
		{
			tracker.StartRenderTiming(c);
			tracker.GetAndResetRenderDuration(c, "OnAfterRender");
		});

		AssertCollected(weakRef);
		Assert.Equal(0, tracker.GetTrackedComponentCount());
	}

	[Fact]
	public void RenderFrequencyTracker_DoesNotKeepComponentsAlive()
	{
		var tracker = new RenderFrequencyTracker(new WhyDidYouRenderConfig());

		var weakRef = TrackAndRelease(c => tracker.TrackRenderFrequency(c));

		AssertCollected(weakRef);
		Assert.Equal(0, tracker.GetTrackedComponentCount());
	}

	[Fact]
	public void ParameterChangeDetector_DoesNotKeepComponentsAlive()
	{
		var detector = new ParameterChangeDetector();

		var weakRef = TrackAndRelease(c =>
		{
			c.Text = "hello";
			detector.DetectParameterChanges(c, "OnParametersSet");
		});

		AssertCollected(weakRef);
		Assert.Equal(0, detector.GetTrackedComponentCount());
	}

	[Fact]
	public void UnnecessaryRerenderDetector_DoesNotKeepComponentsAlive_EvenWhenSnapshotReferencesComponent()
	{
		var detector = new UnnecessaryRerenderDetector(
			new WhyDidYouRenderConfig { DetectUnnecessaryRerenders = true, EnableStateTracking = false }
		);

		// the legacy snapshot stores private field values, including _selfReference
		var weakRef = TrackAndRelease(c => detector.DetectUnnecessaryRerender(c, "StateHasChanged", null, null, false));

		AssertCollected(weakRef);
		Assert.Equal(0, detector.GetTrackedComponentCount());
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference TrackAndRelease(Action<HeavyComponent> track)
	{
		var component = new HeavyComponent();
		track(component);
		return new WeakReference(component);
	}

	private static void AssertCollected(WeakReference weakRef)
	{
		for (var i = 0; i < 5 && weakRef.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		}

		Assert.False(weakRef.IsAlive, "Tracking kept the component alive after it was released.");
	}
}
