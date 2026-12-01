using Blazor.WhyDidYouRender.Components;
using Bunit;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Issue #6: a render says whether its StateHasChanged came straight from the component or through InvokeAsync.</summary>
public class InvokeAsyncTriggerTests
{
	[Fact]
	public async Task StateHasChanged_inside_InvokeAsync_from_a_background_thread_says_so()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Poller>();

		await Task.Run(() => cut.Instance.UpdateThroughInvokeAsync());

		var render = tracking.EventsFor<Poller>()[^1];
		Assert.Equal((1, 1), (render.Triggers.StateHasChangedCalls, render.Triggers.StateHasChangedViaInvokeAsync));
		Assert.Empty(tracking.Warnings);
	}

	[Fact]
	public async Task A_direct_call_on_the_renderer_thread_is_not_counted_as_InvokeAsync()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Poller>();

		await cut.InvokeAsync(cut.Instance.UpdateDirectly);

		var render = tracking.EventsFor<Poller>()[^1];
		Assert.Equal((1, 0), (render.Triggers.StateHasChangedCalls, render.Triggers.StateHasChangedViaInvokeAsync));
	}

	[Fact]
	public async Task Only_the_part_of_async_work_before_its_first_await_counts_as_InvokeAsync()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Poller>();

		await Task.Run(cut.Instance.UpdateBeforeAndAfterAwaitAsync);

		var renders = tracking.EventsFor<Poller>();
		Assert.Equal(1, renders[^2].Triggers.StateHasChangedViaInvokeAsync);
		Assert.Equal(0, renders[^1].Triggers.StateHasChangedViaInvokeAsync);
		Assert.Equal(1, renders[^1].Triggers.StateHasChangedCalls);
		Assert.Empty(tracking.Warnings);
	}

	private sealed class Poller : TrackedComponentBase
	{
		private int _readings;

		public Task UpdateThroughInvokeAsync() =>
			InvokeAsync(() =>
			{
				_readings++;
				StateHasChanged();
			});

		public void UpdateDirectly()
		{
			_readings++;
			StateHasChanged();
		}

		/// <summary>
		/// Task.Yield on the renderer's synchronization context always posts the rest of the work behind the current
		/// item, so the second call is never part of the synchronous start. An await of something already finished
		/// would continue synchronously, and that part does count as InvokeAsync.
		/// </summary>
		public Task UpdateBeforeAndAfterAwaitAsync() =>
			InvokeAsync(async () =>
			{
				_readings++;
				StateHasChanged();
				await Task.Yield();
				_readings++;
				StateHasChanged();
			});

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _readings);
	}
}
