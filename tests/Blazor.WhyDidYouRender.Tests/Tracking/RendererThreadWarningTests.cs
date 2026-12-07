using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Issue #6: StateHasChanged called off the renderer's thread is reported once per component, with advice to use
/// InvokeAsync. bUnit's dispatcher is single-threaded like Blazor Server's: off its thread StateHasChanged throws,
/// or does nothing when a render is already queued.
/// </summary>
public class RendererThreadWarningTests
{
	[Fact]
	public async Task StateHasChanged_from_a_background_thread_is_reported_once()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		await Task.Run(cut.Instance.TickWithoutInvokeAsync);
		await Task.Run(cut.Instance.TickWithoutInvokeAsync);
		await WaitForRendererThreadAsync(cut);

		var warning = Assert.Single(tracking.Warnings);
		Assert.Equal(TrackingWarningKind.StateHasChangedOffRendererThread, warning.Kind);
		Assert.Equal((typeof(Clock), "Clock"), (warning.ComponentType, warning.ComponentName));
	}

	[Fact]
	public async Task The_call_still_fails_the_way_it_does_without_tracking()
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		await Task.Run(cut.Instance.TickWithoutInvokeAsync);

		Assert.Equal(1, cut.Instance.Failures);
	}

	[Fact]
	public async Task A_background_call_Blazor_ignores_because_a_render_is_queued_is_still_reported()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		cut.Find("#while-queued").Click();
		await WaitForRendererThreadAsync(cut);

		Assert.Equal(0, cut.Instance.Failures);
		Assert.Single(tracking.Warnings);
	}

	[Fact]
	public async Task A_background_call_asks_for_nothing_so_the_next_render_does_not_count_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		await Task.Run(cut.Instance.TickWithoutInvokeAsync);
		await Task.Run(cut.Instance.TickIntentionallyWithoutInvokeAsync);
		cut.Find("#direct").Click();

		var render = tracking.EventsFor<Clock>()[^1];
		Assert.Equal(1, render.Triggers.StateHasChangedCalls);
		Assert.False(render.Triggers.IsIntentional);
	}

	[Fact]
	public async Task Calls_on_the_renderer_thread_are_never_reported()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		cut.Find("#direct").Click();
		await Task.Run(cut.Instance.TickWithInvokeAsync);
		await WaitForRendererThreadAsync(cut);

		Assert.Empty(tracking.Warnings);
		Assert.Equal(0, cut.Instance.Failures);
	}

	[Fact]
	public async Task Nothing_is_reported_while_tracking_is_off()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = false });
		using var _ = bunit;
		var cut = bunit.Render<Clock>();

		await Task.Run(cut.Instance.TickWithoutInvokeAsync);
		await WaitForRendererThreadAsync(cut);

		Assert.Empty(tracking.Warnings);
	}

	[Fact]
	public async Task Without_WhyDidYouRender_registered_the_component_behaves_as_it_always_has()
	{
		using var bunit = new BunitContext();
		var cut = bunit.Render<Clock>();

		await Task.Run(cut.Instance.TickWithoutInvokeAsync);

		Assert.Equal(1, cut.Instance.Failures);
	}

	[Fact]
	public async Task A_background_intentional_call_is_reported_and_leaves_the_renderer_threads_mark_alone()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Gauge>();

		await cut.InvokeAsync(cut.Instance.RefreshIntentionallyWhileABackgroundCallRuns);
		await cut.InvokeAsync(() => { });

		var renders = tracking.EventsFor<Gauge>();
		Assert.Equal(2, renders.Count);
		Assert.True(renders[1].Triggers.IsIntentional);
		Assert.Equal((RenderVerdict.Necessary, RenderReason.Intentional), (renders[1].Verdict, renders[1].Reason));
		Assert.Equal(TrackingWarningKind.StateHasChangedOffRendererThread, Assert.Single(tracking.Warnings).Kind);
	}

	/// <summary>The warning is posted to the renderer's thread; work queued after it runs once it has been published.</summary>
	private static Task WaitForRendererThreadAsync(IRenderedComponent<Clock> cut) => cut.InvokeAsync(() => { });

	/// <summary>
	/// Runs the work on another thread and waits for it. Waiting for a plain <c>Task.Run</c> may run the work on the
	/// waiting thread itself, the renderer's, when no pool thread has picked it up yet. A long-running task gets a thread
	/// of its own.
	/// </summary>
	private static void RunOnAnotherThread(Action work) =>
		Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Wait();

	/// <summary>
	/// Makes a background call to StateHasChangedIntentionally land inside the renderer thread's own: after that
	/// call has marked its render intentional and before Blazor queues it. The background call's ShouldRender says
	/// no, so Blazor neither throws nor queues a render for it, and no render is pending while it runs.
	/// </summary>
	private sealed class Gauge : TrackedComponentBase
	{
		private Action? _duringNextShouldRender;
		private int _declinesRenders;

		public void RefreshIntentionallyWhileABackgroundCallRuns()
		{
			_duringNextShouldRender = () =>
			{
				Volatile.Write(ref _declinesRenders, 1);
				RunOnAnotherThread(StateHasChangedIntentionally);
				Volatile.Write(ref _declinesRenders, 0);
			};
			StateHasChangedIntentionally();
		}

		protected override bool ShouldRender()
		{
			var duringThisShouldRender = Interlocked.Exchange(ref _duringNextShouldRender, null);
			duringThisShouldRender?.Invoke();
			return duringThisShouldRender is not null || Volatile.Read(ref _declinesRenders) == 0;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "gauge");
	}

	private sealed class Clock : TrackedComponentBase
	{
		private int _ticks;
		private int _failures;

		public int Failures => Volatile.Read(ref _failures);

		public void TickWithoutInvokeAsync()
		{
			Interlocked.Increment(ref _ticks);
			try
			{
				StateHasChanged();
			}
			catch (InvalidOperationException)
			{
				Interlocked.Increment(ref _failures);
			}
		}

		public void TickIntentionallyWithoutInvokeAsync()
		{
			try
			{
				StateHasChangedIntentionally();
			}
			catch (InvalidOperationException)
			{
				Interlocked.Increment(ref _failures);
			}
		}

		public Task TickWithInvokeAsync() =>
			InvokeAsync(() =>
			{
				_ticks++;
				StateHasChanged();
			});

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", "direct");
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, TickDirectly));
			builder.CloseElement();
			builder.OpenElement(3, "button");
			builder.AddAttribute(4, "id", "while-queued");
			builder.AddAttribute(5, "onclick", EventCallback.Factory.Create(this, TickFromBackgroundWhileARenderIsQueued));
			builder.CloseElement();
			builder.AddContent(6, _ticks);
		}

		private void TickDirectly()
		{
			_ticks++;
			StateHasChanged();
		}

		/// <summary>
		/// Inside a handler the render is queued, so Blazor's StateHasChanged returns early on any thread without
		/// throwing: the background call is lost without a word. Waiting here only blocks the handler, not the call.
		/// </summary>
		private void TickFromBackgroundWhileARenderIsQueued()
		{
			StateHasChanged();
			RunOnAnotherThread(TickWithoutInvokeAsync);
		}
	}
}
