using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// TrackedComponentBase re-implements ComponentBase's event handling and parameter entry point. A
/// tracked component must behave exactly like an untracked one: these run the same component both ways.
/// </summary>
public class TrackedComponentBaseParityTests
{
	public static TheoryData<bool> TrackedOrNot => [true, false];

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public void A_sync_handler_renders_once(bool isTracked)
	{
		if (isTracked)
			SyncHandlerRendersOnce<TrackedProbe>();
		else
			SyncHandlerRendersOnce<UntrackedProbe>();
	}

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public Task An_async_handler_renders_before_and_after_its_await(bool isTracked) =>
		isTracked ? AsyncHandlerRendersTwiceAsync<TrackedProbe>() : AsyncHandlerRendersTwiceAsync<UntrackedProbe>();

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public Task A_cancelled_async_handler_does_not_render_again(bool isTracked) =>
		isTracked ? CancelledHandlerRendersOnceAsync<TrackedProbe>() : CancelledHandlerRendersOnceAsync<UntrackedProbe>();

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public void A_throwing_handler_throws_to_the_renderer(bool isTracked)
	{
		if (isTracked)
			ThrowingHandlerThrows<TrackedProbe>();
		else
			ThrowingHandlerThrows<UntrackedProbe>();
	}

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public void ShouldRender_false_still_stops_renders(bool isTracked)
	{
		if (isTracked)
			ShouldRenderFalseStopsRenders<TrackedProbe>();
		else
			ShouldRenderFalseStopsRenders<UntrackedProbe>();
	}

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public void An_error_boundary_still_catches_a_handlers_exception(bool isTracked)
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var probeType = isTracked ? typeof(TrackedProbe) : typeof(UntrackedProbe);
		RenderFragment childContent = builder =>
		{
			builder.OpenComponent(0, probeType);
			builder.CloseComponent();
		};
		RenderFragment<Exception> errorContent = exception => builder => builder.AddContent(0, $"caught: {exception.Message}");

		var cut = bunit.Render<ErrorBoundary>(parameters =>
			parameters.Add(b => b.ChildContent, childContent).Add(b => b.ErrorContent, errorContent)
		);
		cut.Find("#throw").Click();

		Assert.Equal("caught: handler failed", cut.Markup);
	}

	[Theory]
	[MemberData(nameof(TrackedOrNot))]
	public Task InvokeAsync_returns_completes_and_throws_like_ComponentBases(bool isTracked) =>
		isTracked ? InvokeAsyncMatchesComponentBaseAsync<TrackedProbe>() : InvokeAsyncMatchesComponentBaseAsync<UntrackedProbe>();

	private static async Task InvokeAsyncMatchesComponentBaseAsync<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var probe = bunit.Render<TProbe>().Instance;

		var ran = false;
		await probe.Invoke(() => ran = true);
		var syncFailure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
			probe.Invoke(() => throw new InvalidOperationException("sync"))
		);
		var asyncWork = new TaskCompletionSource();
		var pending = probe.InvokeAsyncWork(() => asyncWork.Task);
		var wasPendingBeforeTheWorkFinished = !pending.IsCompleted;
		asyncWork.SetException(new InvalidOperationException("async"));
		var asyncFailure = await Assert.ThrowsAsync<InvalidOperationException>(() => pending);

		Assert.True(ran);
		Assert.Equal("sync", syncFailure.Message);
		Assert.True(wasPendingBeforeTheWorkFinished);
		Assert.Equal("async", asyncFailure.Message);
	}

	[Fact]
	public async Task InvokeAsync_with_null_fails_the_way_ComponentBases_does()
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var tracked = bunit.Render<TrackedProbe>();
		var untracked = bunit.Render<UntrackedProbe>();

		string[] Outcomes(IProbe probe) => [Outcome(() => probe.Invoke(null!)), Outcome(() => probe.InvokeAsyncWork(null!))];

		var expectedOffThread = Outcomes(untracked.Instance);
		var expectedOnThread = await untracked.InvokeAsync(() => Outcomes(untracked.Instance));

		Assert.Equal(expectedOffThread, Outcomes(tracked.Instance));
		Assert.Equal(expectedOnThread, await tracked.InvokeAsync(() => Outcomes(tracked.Instance)));
	}

	/// <summary>How a call failed: thrown before it returned, or through the task it returned.</summary>
	private static string Outcome(Func<Task> call)
	{
		Task task;
		try
		{
			task = call();
		}
		catch (Exception exception)
		{
			return $"threw {Describe(exception)}";
		}

		try
		{
			task.GetAwaiter().GetResult();
			return "succeeded";
		}
		catch (Exception exception)
		{
			return $"faulted with {Describe(exception)}";
		}
	}

	private static string Describe(Exception exception) =>
		exception is ArgumentException argument ? $"{exception.GetType().Name} ({argument.ParamName})" : exception.GetType().Name;

	private static void SyncHandlerRendersOnce<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TProbe>();

		cut.Find("#sync").Click();

		Assert.Equal(2, cut.Instance.Renders);
		Assert.Equal("1", cut.Find("#value").TextContent);
	}

	private static async Task AsyncHandlerRendersTwiceAsync<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TProbe>();

		var click = cut.Find("#async").ClickAsync(new MouseEventArgs());
		Assert.Equal(2, cut.Instance.Renders);

		await cut.InvokeAsync(cut.Instance.CompleteAsyncWork);
		await click;

		Assert.Equal(3, cut.Instance.Renders);
		Assert.Equal("1", cut.Find("#value").TextContent);
	}

	private static async Task CancelledHandlerRendersOnceAsync<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TProbe>();

		var click = cut.Find("#async").ClickAsync(new MouseEventArgs());
		await cut.InvokeAsync(cut.Instance.CancelAsyncWork);
		await click;

		Assert.Equal(2, cut.Instance.Renders);
	}

	private static void ThrowingHandlerThrows<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TProbe>();

		var exception = Assert.Throws<InvalidOperationException>(() => cut.Find("#throw").Click());
		Assert.Equal("handler failed", exception.Message);
	}

	private static void ShouldRenderFalseStopsRenders<TProbe>()
		where TProbe : ComponentBase, IProbe
	{
		var (bunit, _) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TProbe>();
		cut.Instance.AllowRenders = false;

		cut.Find("#sync").Click();

		Assert.Equal(1, cut.Instance.Renders);
	}

	[Fact]
	public void Overriding_SetParametersAsync_with_ParameterView_Empty_is_still_diffed()
	{
		// Microsoft's documented optimization assigns parameters itself and hands base an empty view.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		var cut = bunit.Render<SelfAssigningComponent>(parameters => parameters.Add(c => c.Count, 1));
		cut.Render(parameters => parameters.Add(c => c.Count, 2));

		Assert.Equal("2", cut.Markup);
		var change = Assert.Single(tracking.LastFor<SelfAssigningComponent>().Triggers.Parameters);
		Assert.Equal((1, 2), (change.Previous, change.Current));
		Assert.Equal(ParameterChangeKind.Changed, change.Kind);
	}

	internal interface IProbe
	{
		int Renders { get; }

		bool AllowRenders { get; set; }

		void CompleteAsyncWork();

		void CancelAsyncWork();

		Task Invoke(Action workItem);

		Task InvokeAsyncWork(Func<Task> workItem);
	}

	/// <summary>The same probe twice: once on ComponentBase, once on TrackedComponentBase.</summary>
	private abstract class ProbeLogic
	{
		private TaskCompletionSource? _asyncWork;

		public int Value { get; private set; }

		public void Sync() => Value++;

		public async Task AsyncAsync()
		{
			_asyncWork = new TaskCompletionSource();
			await _asyncWork.Task;
			Value++;
		}

		public void Complete() => _asyncWork!.SetResult();

		public void Cancel() => _asyncWork!.SetCanceled();

		public static void Throw() => throw new InvalidOperationException("handler failed");

		public void Build(RenderTreeBuilder builder, object receiver, Action sync, Func<Task> asyncHandler)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", "sync");
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(receiver, sync));
			builder.CloseElement();
			builder.OpenElement(3, "button");
			builder.AddAttribute(4, "id", "async");
			builder.AddAttribute(5, "onclick", EventCallback.Factory.Create(receiver, asyncHandler));
			builder.CloseElement();
			builder.OpenElement(6, "button");
			builder.AddAttribute(7, "id", "throw");
			builder.AddAttribute(8, "onclick", EventCallback.Factory.Create(receiver, Throw));
			builder.CloseElement();
			builder.OpenElement(9, "span");
			builder.AddAttribute(10, "id", "value");
			builder.AddContent(11, Value);
			builder.CloseElement();
		}
	}

	private sealed class Logic : ProbeLogic;

	private sealed class TrackedProbe : TrackedComponentBase, IProbe
	{
		private readonly Logic _logic = new();

		public int Renders { get; private set; }

		public bool AllowRenders { get; set; } = true;

		public void CompleteAsyncWork() => _logic.Complete();

		public void CancelAsyncWork() => _logic.Cancel();

		public Task Invoke(Action workItem) => InvokeAsync(workItem);

		public Task InvokeAsyncWork(Func<Task> workItem) => InvokeAsync(workItem);

		protected override bool ShouldRender() => AllowRenders;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Renders++;
			_logic.Build(builder, this, _logic.Sync, _logic.AsyncAsync);
		}
	}

	private sealed class UntrackedProbe : ComponentBase, IProbe
	{
		private readonly Logic _logic = new();

		public int Renders { get; private set; }

		public bool AllowRenders { get; set; } = true;

		public void CompleteAsyncWork() => _logic.Complete();

		public void CancelAsyncWork() => _logic.Cancel();

		public Task Invoke(Action workItem) => InvokeAsync(workItem);

		public Task InvokeAsyncWork(Func<Task> workItem) => InvokeAsync(workItem);

		protected override bool ShouldRender() => AllowRenders;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Renders++;
			_logic.Build(builder, this, _logic.Sync, _logic.AsyncAsync);
		}
	}

	private sealed class SelfAssigningComponent : TrackedComponentBase
	{
		[Parameter]
		public int Count { get; set; }

		public override Task SetParametersAsync(ParameterView parameters)
		{
			parameters.SetParameterProperties(this);
			return base.SetParametersAsync(ParameterView.Empty);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Count);
	}
}
