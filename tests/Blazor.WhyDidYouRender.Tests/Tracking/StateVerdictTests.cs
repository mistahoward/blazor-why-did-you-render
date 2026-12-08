using System.Collections.Immutable;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Renders a component asks for itself (events, StateHasChanged, async lifecycle) and their verdicts.</summary>
public class StateVerdictTests
{
	[Fact]
	public void A_handler_that_changes_state_is_necessary_and_named()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#increment").Click();

		var render = tracking.LastFor<Counter>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(["IncrementCount"], render.Triggers.Events);
		var change = Assert.Single(render.StateChanges);
		Assert.Equal(("_currentCount", (object)0, (object)1), (change.Name, change.Previous, change.Current));
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void A_handler_that_changes_nothing_is_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<Counter>();
		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		Assert.Equal(RenderReason.NoTrackedStateChanged, render.Reason);
		Assert.Equal(["DoNothing"], render.Triggers.Events);
	}

	[Fact]
	public async Task StateHasChanged_with_nothing_changed_is_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		await cut.InvokeAsync(cut.Instance.RequestRender);

		var render = tracking.LastFor<Counter>();
		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		Assert.Equal(1, render.Triggers.StateHasChangedCalls);
		Assert.Empty(render.Triggers.Events);
	}

	[Fact]
	public void Three_StateHasChanged_calls_in_one_handler_are_one_render()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#batched").Click();

		var renders = tracking.EventsFor<Counter>();
		Assert.Equal(2, renders.Count);
		Assert.Equal(3, renders[^1].Triggers.StateHasChangedCalls);
		Assert.Equal(["IncrementThreeTimesOver"], renders[^1].Triggers.Events);
		Assert.Equal(RenderVerdict.Necessary, renders[^1].Verdict);
	}

	[Fact]
	public void An_inline_lambda_handler_is_named_as_one()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#lambda").Click();

		Assert.Equal(["inline lambda"], tracking.LastFor<Counter>().Triggers.Events);
	}

	[Fact]
	public void A_change_inside_a_mutable_object_is_never_called_avoidable()
	{
		// v3 called this "unnecessary": the field still points at the same object, so it looked unchanged.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<FormComponent>();

		cut.Find("button").Click();

		var render = tracking.LastFor<FormComponent>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.UnobservedState, render.Reason);
		Assert.Contains("_model", render.UnobservedFields);
		Assert.Contains("_explicitModel", render.UnobservedFields);
	}

	[Fact]
	public void Collection_tracking_sees_an_item_added_in_place()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TodoList>();

		cut.Find("#add").Click();
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<TodoList>().Verdict);

		cut.Find("#nothing").Click();
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<TodoList>().Verdict);
	}

	[Fact]
	public void Replacing_an_immutable_record_is_seen()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<RecordHolder>();

		cut.Find("#replace").Click();
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<RecordHolder>().Verdict);

		cut.Find("#nothing").Click();
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<RecordHolder>().Verdict);
	}

	[Fact]
	public void Adding_to_an_immutable_collection_builder_is_never_called_avoidable()
	{
		// A builder sits in System.Collections.Immutable, but it changes in place like any list.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<BuilderHolder>();

		cut.Find("#add").Click();

		var render = tracking.LastFor<BuilderHolder>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_list", "_array", "_map"], render.UnobservedFields);
	}

	[Fact]
	public async Task Data_loaded_after_an_await_in_OnInitializedAsync_is_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LoadingComponent>();

		await cut.InvokeAsync(() => cut.Instance.FinishLoading(["sunny", "rain"]));

		var renders = tracking.EventsFor<LoadingComponent>();
		Assert.Equal(2, renders.Count);
		Assert.Equal(RenderVerdict.Necessary, renders[^1].Verdict);
		Assert.Equal("_forecasts", Assert.Single(renders[^1].StateChanges).Name);
	}

	[Fact]
	public async Task A_lifecycle_render_with_no_visible_change_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LoadingComponent>();

		await cut.InvokeAsync(() => cut.Instance.FinishLoading(null));

		var render = tracking.LastFor<LoadingComponent>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.LifecycleContinuation, render.Reason);
		Assert.True(render.Triggers.IsLifecycleContinuation);
	}

	[Fact]
	public void Avoidable_detection_can_be_turned_off()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { DetectAvoidableRenders = false });
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<Counter>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.DetectionDisabled, render.Reason);
	}

	[Fact]
	public void A_component_with_state_tracking_off_never_gets_an_avoidable_verdict_from_events()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { EnableStateTracking = false });
		using var _ = bunit;
		var cut = bunit.Render<Counter>();

		cut.Find("#increment").Click();

		var render = tracking.LastFor<Counter>();
		Assert.Empty(render.StateChanges);
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.UnobservedState, render.Reason);
	}

	[Fact]
	public void With_state_tracking_off_a_component_without_fields_can_still_have_avoidable_events()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { EnableStateTracking = false });
		using var _ = bunit;
		var cut = bunit.Render<Stateless>();

		cut.Find("#nothing").Click();

		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Stateless>().Verdict);
	}

	private sealed class Stateless : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => Button(builder, this, 0, "nothing", () => { });
	}

	internal sealed class Counter : TrackedComponentBase
	{
		private int _currentCount;

		public void RequestRender() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "increment", IncrementCount);
			Button(builder, this, 10, "nothing", DoNothing);
			Button(builder, this, 20, "batched", IncrementThreeTimesOver);
			Button(builder, this, 30, "lambda", () => _currentCount += 0);
			builder.AddContent(40, _currentCount);
		}

		private void IncrementCount() => _currentCount++;

		private void DoNothing() { }

		private void IncrementThreeTimesOver()
		{
			_currentCount++;
			StateHasChanged();
			StateHasChanged();
			StateHasChanged();
		}
	}

	internal sealed class FormModel
	{
		public string Name { get; set; } = "";
	}

	private sealed class FormComponent : TrackedComponentBase
	{
		private readonly FormModel _model = new();

		[TrackState]
		private FormModel _explicitModel = new();

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "rename", Rename);
			builder.AddContent(10, _model.Name + _explicitModel.Name);
		}

		private void Rename()
		{
			_model.Name = "renamed";
			_explicitModel.Name = "renamed";
		}
	}

	internal sealed class Todo
	{
		public bool Done { get; set; }
	}

	private sealed class TodoBoard : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private readonly List<Todo> _todos = [new()];

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "finish", () => _todos[0].Done = true);
			builder.AddContent(10, _todos.Count(t => t.Done));
		}
	}

	private sealed class LongList : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private readonly List<string> _lines = [.. Enumerable.Range(0, ValueComparer.MaxCollectionItems + 1).Select(i => $"line {i}")];

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "edit-last", () => _lines[^1] = "edited");
			Button(builder, this, 10, "add", () => _lines.Add("one more"));
			builder.AddContent(20, _lines[^1]);
		}
	}

	private sealed class TodoList : TrackedComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private readonly List<string> _items = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => _items.Add("milk"));
			Button(builder, this, 10, "nothing", () => { });
			builder.AddContent(20, _items.Count);
		}
	}

	[Fact]
	public void A_copied_list_of_mutable_items_changed_in_place_is_never_called_avoidable()
	{
		// The copy holds the same Todo objects, so a Todo changed in place looks the same as before.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TodoBoard>();

		cut.Find("#finish").Click();

		var render = tracking.LastFor<TodoBoard>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_todos"], render.UnobservedFields);
	}

	[Fact]
	public void A_list_too_long_to_copy_whole_is_never_called_avoidable_when_it_looks_unchanged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LongList>();

		cut.Find("#edit-last").Click();

		var render = tracking.LastFor<LongList>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_lines"], render.UnobservedFields);

		cut.Find("#add").Click();
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<LongList>().Verdict);
	}

	internal sealed record Forecast(string Summary, int Temperature);

	private sealed class RecordHolder : TrackedComponentBase
	{
		private Forecast _forecast = new("sunny", 20);

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "replace", () => _forecast = _forecast with { Temperature = 25 });
			Button(builder, this, 10, "nothing", () => { });
			builder.AddContent(20, _forecast.Temperature);
		}
	}

	private sealed class BuilderHolder : TrackedComponentBase
	{
		private readonly ImmutableList<int>.Builder _list = ImmutableList.CreateBuilder<int>();
		private readonly ImmutableArray<int>.Builder _array = ImmutableArray.CreateBuilder<int>();
		private readonly ImmutableDictionary<string, int>.Builder _map = ImmutableDictionary.CreateBuilder<string, int>();

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(
				builder,
				this,
				0,
				"add",
				() =>
				{
					_list.Add(1);
					_array.Add(1);
					_map["a"] = 1;
				}
			);
			builder.AddContent(10, _list.Count + _array.Count + _map.Count);
		}
	}

	private sealed class LoadingComponent : TrackedComponentBase
	{
		private readonly TaskCompletionSource<string[]?> _load = new();
		private string[]? _forecasts;

		public void FinishLoading(string[]? forecasts) => _load.SetResult(forecasts);

		protected override async Task OnInitializedAsync()
		{
			var loaded = await _load.Task;
			if (loaded is not null)
				_forecasts = loaded;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _forecasts?.Length ?? 0);
	}

	/// <summary>A button whose click goes through the component (its receiver), as Razor's @onclick does.</summary>
	private static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
	}
}
