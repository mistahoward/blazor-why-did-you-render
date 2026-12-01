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
		var resume = new TaskCompletionSource();

		var work = Task.Run(() => cut.Instance.UpdateBeforeAndAfterAwaitAsync(resume.Task));
		await cut.Instance.FirstUpdateDone.Task;
		resume.SetResult();
		await work;

		var renders = tracking.EventsFor<Poller>();
		Assert.Equal(1, renders[^2].Triggers.StateHasChangedViaInvokeAsync);
		Assert.Equal(0, renders[^1].Triggers.StateHasChangedViaInvokeAsync);
		Assert.Equal(1, renders[^1].Triggers.StateHasChangedCalls);
		Assert.Empty(tracking.Warnings);
	}

	private sealed class Poller : TrackedComponentBase
	{
		private int _readings;

		public TaskCompletionSource FirstUpdateDone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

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

		public Task UpdateBeforeAndAfterAwaitAsync(Task resume) =>
			InvokeAsync(async () =>
			{
				_readings++;
				StateHasChanged();
				FirstUpdateDone.SetResult();
				await resume;
				_readings++;
				StateHasChanged();
			});

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _readings);
	}
}
