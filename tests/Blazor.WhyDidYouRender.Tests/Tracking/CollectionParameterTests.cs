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
	public void A_change_the_component_already_rendered_is_not_a_change_when_the_parent_renders()
	{
		List<string> tags = ["a"];
		using var editor = new TrackedEditor(tags);
		AssertChange(editor.Change(() => tags.Add("b")), isSetByTheComponent: true);

		AssertNothingChanged(editor.Pass(tags));
	}

	[Fact]
	public void A_parent_that_takes_back_a_rendered_change_is_what_changed_it()
	{
		using var editor = new TrackedEditor(["a"]);
		editor.Change(() => editor.Instance.Tags = ["a", "b"]);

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

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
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

		public RenderEvent Change(Action change)
		{
			change();
			_cut.InvokeAsync(Instance.Refresh);
			return Last();
		}

		public RenderEvent Pass(List<string> tags)
		{
			_cut.Render(p => p.Add(c => c.Tags, tags));
			return Last();
		}

		public RenderEvent Last()
		{
			Assert.Empty(Tracking.Failures);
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

		public void Refresh() => StateHasChanged();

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
