using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Parameters that look the same as last time and may not be, in the two cases the other tests don't reach: child content
/// that's an equal delegate, and a list with a change past the items that get copied.
/// </summary>
public class CorePromiseTests
{
	[Fact]
	public async Task Child_content_that_is_the_same_method_on_the_same_parent_still_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<CountingParent>();

		await cut.InvokeAsync(cut.Instance.Increment);

		Assert.Equal("1", cut.Markup);
		var render = tracking.LastFor<Card>();
		var content = Assert.Single(render.Triggers.Parameters);
		// Equal delegates, so this is the case only a reference comparison gets right.
		Assert.Equal(content.Previous, content.Current);
		Assert.Equal(ParameterChangeKind.CannotCompare, content.Kind);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
	}

	[Fact]
	public void A_collection_parameter_too_long_to_copy_whole_cannot_be_compared_when_it_looks_unchanged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var lines = Enumerable.Range(0, ValueComparer.MaxCollectionItems + 1).Select(i => $"line {i}").ToList();
		var cut = bunit.Render<LastLine>(p => p.Add(c => c.Lines, lines));

		lines[^1] = "edited";
		cut.Render(p => p.Add(c => c.Lines, lines));

		Assert.Equal("edited", cut.Markup);
		var render = tracking.LastFor<LastLine>();
		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(render.Triggers.Parameters).Kind);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
	}

	/// <summary>The lambda uses only the parent itself, so each render makes a new delegate for one method on one target.</summary>
	private sealed class CountingParent : TrackedComponentBase
	{
		private int _count;

		public void Increment()
		{
			_count++;
			StateHasChanged();
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<Card>(0);
			builder.AddComponentParameter(1, nameof(Card.ChildContent), (RenderFragment)(content => content.AddContent(0, _count)));
			builder.CloseComponent();
		}
	}

	private sealed class Card : TrackedComponentBase
	{
		[Parameter]
		public RenderFragment? ChildContent { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, ChildContent);
	}

	private sealed class LastLine : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<string> Lines { get; set; } = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Lines[^1]);
	}
}
