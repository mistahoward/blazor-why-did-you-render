using System.Collections;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// A <c>[TrackState(TrackCollectionContents = true)]</c> parameter is compared with its items at the last render,
/// whoever changed them since.
/// </summary>
public class CollectionParameterTests
{
	[Fact]
	public async Task A_change_the_component_already_rendered_is_not_a_change_when_the_parent_renders()
	{
		List<string> tags = ["a"];
		using var editor = new TrackedEditor(tags);
		AssertChange(await editor.Change(() => tags.Add("b")), isSetByTheComponent: true);

		AssertNothingChanged(editor.Pass(tags));
	}

	[Fact]
	public async Task A_parent_that_takes_back_a_rendered_change_is_what_changed_it()
	{
		using var editor = new TrackedEditor(["a"]);
		await editor.Change(() => editor.Instance.Tags = ["a", "b"]);

		AssertChange(editor.Pass(["a"]), isSetByTheComponent: false);
		Assert.Equal("a", editor.Markup);
	}

	[Fact]
	public void Items_passed_and_taken_back_before_a_render_are_not_a_change()
	{
		using var editor = new TrackedEditor(["a"]);
		editor.Instance.SkipsRenders = true;
		editor.Pass(["a", "b"]);
		editor.Instance.SkipsRenders = false;

		AssertNothingChanged(editor.Pass(["a"]));
	}

	[Fact]
	public void A_change_the_component_has_not_rendered_yet_still_counts()
	{
		List<string> tags = ["a"];
		using var editor = new TrackedEditor(tags);
		tags.Add("b");

		AssertChange(editor.Pass(tags), isSetByTheComponent: false);
		Assert.Equal("a, b", editor.Markup);
	}

	[Fact]
	public void A_change_the_parent_takes_back_before_it_is_rendered_is_not_one()
	{
		using var editor = new TrackedEditor(["a"]);
		editor.Instance.Tags = ["a", "b"];

		AssertNothingChanged(editor.Pass(["a"]));
	}

	[Fact]
	public void A_list_the_component_replaces_though_the_parent_passed_the_same_items_is_set_by_the_component()
	{
		using var editor = new TrackedEditor(["a"]);
		editor.Instance.WhenParametersAreSet = () => editor.Instance.Tags = [.. editor.Instance.Tags, "b"];

		AssertChange(editor.Pass(["a"]), isSetByTheComponent: true);
		AssertNothingChanged(editor.Pass(["a"]));
	}

	[Fact]
	public void Other_items_the_component_then_sorts_are_still_the_parents_change()
	{
		using var editor = new TrackedEditor(["b"]);
		editor.Instance.WhenParametersAreSet = () => editor.Instance.Tags = [.. editor.Instance.Tags.Order()];

		AssertChange(editor.Pass(["b", "a"]), isSetByTheComponent: false);
		Assert.Equal("a, b", editor.Markup);
		AssertNothingChanged(editor.Pass(["b", "a"]));
	}

	[Fact]
	public void A_replaced_list_that_cannot_be_read_cannot_be_compared()
	{
		using var editor = new TrackedEditor(["a"]) { ExpectedFailures = 1 };
		editor.Instance.WhenParametersAreSet = () => editor.Instance.Tags = ["b"];
		var unreadable = new WatchedList(() => throw new InvalidOperationException());

		Assert.Equal(RenderReason.ParameterCannotBeCompared, editor.Pass(unreadable).Reason);
	}

	[Fact]
	public void A_first_render_says_whether_the_parent_passed_other_items()
	{
		using var editor = new TrackedEditor(["a"]);
		AssertFirstRender(editor.Last(), ParameterChangeKind.Changed);

		editor.Tracking.Options = TestTrackingOptions.Default with { MaxChangesListed = 5 };
		AssertFirstRender(editor.Pass(["a"]), ParameterChangeKind.Unchanged);

		editor.Tracking.Options = TestTrackingOptions.Default with { Enabled = false };
		editor.Pass(["a", "b"]);
		editor.Tracking.Options = TestTrackingOptions.Default;
		AssertFirstRender(editor.Pass(["a", "b"]), ParameterChangeKind.Changed);

		static void AssertFirstRender(RenderEvent render, ParameterChangeKind expected) =>
			Assert.Equal((RenderVerdict.FirstRender, expected), (render.Verdict, Assert.Single(render.Triggers.Parameters).Kind));
	}

	[Fact]
	public async Task IgnoreState_leaves_out_the_components_own_changes_and_not_what_the_parent_passes()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Sorted>(p => p.Add(c => c.Items, ["b"]));
		cut.Render(p => p.Add(c => c.Items, ["b", "a"]));
		AssertChange(tracking.LastFor<Sorted>(), isSetByTheComponent: false);
		cut.Render(p => p.Add(c => c.Items, ["b", "a"]));
		AssertNothingChanged(tracking.LastFor<Sorted>());

		cut.Instance.Items.Add("c");
		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Sorted>().Verdict);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public void Other_items_passed_to_a_hand_written_property_are_only_the_parents_change(bool tracksState, bool copies)
	{
		var options = TestTrackingOptions.Default with { EnableStateTracking = tracksState };
		var (bunit, tracking) = RecordingTrackingContext.Create(options);
		using var _ = bunit;
		bunit.ComponentFactories.Add(new HandWritten(copies));
		var cut = bunit.Render<HandWritten>(p => p.Add(c => c.Items, ["a"]));

		cut.Render(p => p.Add(c => c.Items, ["a", "b"]));

		var render = tracking.LastFor<HandWritten>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
		Assert.DoesNotContain(render.StateChanges, change => change.Name == nameof(HandWritten.Items));
	}

	[Fact]
	public void The_items_are_copied_once_per_render()
	{
		var copies = 0;
		var tags = new WatchedList(() => copies++);
		using var editor = new TrackedEditor(tags);

		editor.Pass(tags);

		Assert.Equal((2, 2), (editor.Last().RenderNumber, copies));
	}

	private static void AssertNothingChanged(RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));
		Assert.All(render.Triggers.Parameters, p => Assert.Equal(ParameterChangeKind.Unchanged, p.Kind));
	}

	private static void AssertChange(RenderEvent render, bool isSetByTheComponent)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(isSetByTheComponent ? [true] : [], render.StateChanges.Select(change => change.IsParameter));
		Assert.Equal(!isSetByTheComponent, render.Triggers.Parameters.Any(p => p.Kind == ParameterChangeKind.Changed));
	}

	private sealed class TrackedEditor : IDisposable
	{
		private readonly BunitContext _bunit;
		private readonly IRenderedComponent<TagEditor> _cut;

		public TrackedEditor(List<string> tags)
		{
			(_bunit, Tracking) = RecordingTrackingContext.Create();
			_cut = _bunit.Render<TagEditor>(p => p.Add(c => c.Tags, tags));
		}

		public RecordingTrackingContext Tracking { get; }

		public TagEditor Instance => _cut.Instance;

		public string Markup => _cut.Markup;

		public int ExpectedFailures { get; init; }

		public async Task<RenderEvent> Change(Action change)
		{
			change();
			await _cut.InvokeAsync(Instance.Refresh);
			return Last();
		}

		public RenderEvent Pass(List<string> tags)
		{
			_cut.Render(p => p.Add(c => c.Tags, tags));
			return Last();
		}

		public RenderEvent Last()
		{
			Assert.Equal(ExpectedFailures, Tracking.Failures.Count);
			return Tracking.LastFor<TagEditor>();
		}

		public void Dispose() => _bunit.Dispose();
	}

	private sealed class TagEditor : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<string> Tags { get; set; } = [];

		[IgnoreState]
		public bool SkipsRenders { get; set; }

		[IgnoreState]
		public Action? WhenParametersAreSet { get; set; }

		public void Refresh() => StateHasChanged();

		protected override void OnParametersSet() => WhenParametersAreSet?.Invoke();

		protected override bool ShouldRender() => !SkipsRenders;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, string.Join(", ", Tags));
	}

	private sealed class HandWritten(bool copies) : TrackedComponentBase
	{
		private List<string> _items = [];

		[Parameter, TrackState(TrackCollectionContents = true)]
#pragma warning disable BL0007 // A setter that copies is what this tests: apps can have one, whatever the analyzer says.
		public List<string> Items
#pragma warning restore BL0007
		{
			get => _items;
			set => _items = copies ? [.. value] : value;
		}
	}

	private sealed class Sorted : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true), IgnoreState]
		public List<string> Items { get; set; } = [];

		public void Refresh() => StateHasChanged();

		protected override void OnParametersSet() => Items = [.. Items.Order()];
	}

	/// <summary>Says when something goes through its items, as the tracker does to copy them.</summary>
	private sealed class WatchedList(Action onRead) : List<string>, IEnumerable<string>
	{
		IEnumerator<string> IEnumerable<string>.GetEnumerator()
		{
			onRead();
			return GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<string>)this).GetEnumerator();
	}
}
