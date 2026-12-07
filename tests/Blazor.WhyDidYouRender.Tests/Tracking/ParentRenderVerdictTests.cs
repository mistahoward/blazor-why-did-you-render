using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// A parent's render can be what shows a change the tracker can't see, so a child holding something unseen is never
/// told that render was avoidable, however equal its parameters are.
/// </summary>
public class ParentRenderVerdictTests
{
	[Fact]
	public void A_parent_render_that_shows_a_change_in_the_childs_service_is_never_called_avoidable()
	{
		var render = ClickInShop<CartBadge>("#add", expectedText: "1");

		Assert.Equal(2, render.Triggers.Parameters.Count);
		Assert.All(render.Triggers.Parameters, p => Assert.Equal(ParameterChangeKind.Unchanged, p.Kind));
		AssertCannotSeeInside(render, "Cart");
		Assert.DoesNotContain("ShouldRender", RenderEventFormatter.Format(render, TestTrackingOptions.Default).Tip);
	}

	[Fact]
	public void A_parent_render_that_shows_a_change_inside_a_mutable_field_is_never_called_avoidable() =>
		AssertCannotSeeInside(ChangeThenRenderFromTheParent<MutableFieldChild>(), "_model");

	[Fact]
	public void A_parent_render_that_shows_a_change_in_a_readonly_list_is_never_called_avoidable() =>
		AssertCannotSeeInside(ChangeThenRenderFromTheParent<ReadonlyListChild>(), "_items");

	[Fact]
	public void A_parent_render_that_shows_a_change_past_the_copied_items_is_never_called_avoidable() =>
		AssertCannotSeeInside(ChangeThenRenderFromTheParent<LongListChild>(), "_lines");

	[Fact]
	public void With_state_tracking_off_a_parent_render_is_not_avoidable_when_a_field_could_have_changed() =>
		AssertCannotSeeInside(
			ChangeThenRenderFromTheParent<CountingChild>(TestTrackingOptions.Default with { EnableStateTracking = false }),
			"_count"
		);

	[Fact]
	public void A_child_with_nothing_unseen_is_still_avoidable() => AssertAvoidable(ChangeThenRenderFromTheParent<PlainChild>());

	[Fact]
	public void A_child_whose_only_service_is_a_logger_is_still_avoidable() =>
		AssertAvoidable(ChangeThenRenderFromTheParent<LoggingChild>());

	[Fact]
	public void A_child_whose_service_is_marked_IgnoreState_is_still_avoidable() =>
		AssertAvoidable(ChangeThenRenderFromTheParent<IgnoringChild>());

	[Fact]
	public void What_the_parameters_say_comes_before_what_is_unseen()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ReadonlyListChild>(p => p.Add(c => c.Title, "a"));

		cut.Render(p => p.Add(c => c.Title, "b").Add(c => c.ChildContent, builder => builder.AddContent(0, "x")));
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<ReadonlyListChild>().Verdict);

		cut.Render(p => p.Add(c => c.Title, "b").Add(c => c.ChildContent, builder => builder.AddContent(0, "y")));
		var render = tracking.LastFor<ReadonlyListChild>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
	}

	[Fact]
	public void During_an_async_lifecycle_method_what_is_unseen_is_named_first()
	{
		// The same order as for the component's own renders: the names are something the reader can act on.
		AssertCannotSeeInside(ChangeThenRenderFromTheParent<LoadingListChild>(), "_items");

		var seen = ChangeThenRenderFromTheParent<LoadingChild>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.LifecycleContinuation), (seen.Verdict, seen.Reason));
	}

	[Fact]
	public void A_hosted_trackers_event_merged_with_a_parent_render_is_not_avoidable_when_something_is_unseen() =>
		AssertCannotSeeInside(ClickInShop<HostedListChild>("#child", expectedText: "1"), "_items");

	[Fact]
	public void A_hosted_trackers_event_merged_with_a_parent_render_is_avoidable_when_everything_is_seen() =>
		// Whatever the event did, nothing the child holds changed, so there was nothing new to show.
		AssertAvoidable(ClickInShop<HostedChild>("#child", expectedText: "0"));

	private static RenderEvent ChangeThenRenderFromTheParent<TChild>(TrackingOptions? options = null)
		where TChild : TitledChild
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(options);
		using var _ = bunit;
		bunit.Services.AddLogging();
		bunit.Services.AddSingleton(new Cart());
		var cut = bunit.Render<TChild>(p => p.Add(c => c.Title, "a"));

		cut.Instance.ChangeUnseen();
		cut.Render(p => p.Add(c => c.Title, "a"));

		return tracking.LastFor<TChild>();
	}

	/// <summary>Clicks a button in the shop or its child, and returns the one render the child gets from its parent.</summary>
	private static RenderEvent ClickInShop<TChild>(string button, string expectedText)
		where TChild : IComponent
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddSingleton(new Cart());
		var cut = bunit.Render<Shop<TChild>>();

		cut.Find(button).Click();

		Assert.Equal(expectedText, cut.Find("#child").TextContent);
		Assert.Equal(2, tracking.EventsFor<TChild>().Count);
		var render = tracking.LastFor<TChild>();
		Assert.True(render.Triggers.ParametersSet);
		return render;
	}

	private static void AssertCannotSeeInside(RenderEvent render, string name)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal($"it can't see inside {name}", RenderEventFormatter.Format(render, TestTrackingOptions.Default).Headline);
	}

	private static void AssertAvoidable(RenderEvent render) =>
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));

	internal sealed class Cart
	{
		public int Count { get; set; }
	}

	/// <summary>.NET 10 doesn't re-render a child for an equal EventCallback alone. It does for any object, even an immutable one.</summary>
	internal sealed record Theme(string Name);

	private sealed class Shop<TChild> : ComponentBase
		where TChild : IComponent
	{
		private readonly Theme _theme = new("dark");

		[Inject]
		private Cart Cart { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, "add", EventCallback.Factory.Create(this, () => Cart.Count++), "Add");
			builder.OpenComponent<TChild>(10);
			builder.AddComponentParameter(11, "OnClick", EventCallback.Factory.Create(this, OpenCart));
			builder.AddComponentParameter(12, "Theme", _theme);
			builder.CloseComponent();
		}

		private void OpenCart() { }
	}

	private sealed class CartBadge : TrackedComponentBase
	{
		[Inject]
		private Cart Cart { get; set; } = default!;

		[Parameter]
		public EventCallback OnClick { get; set; }

		[Parameter]
		public Theme? Theme { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => Button(builder, "child", OnClick, Cart.Count);
	}

	private abstract class TitledChild : TrackedComponentBase
	{
		[Parameter]
		public string Title { get; set; } = "";

		public virtual void ChangeUnseen() { }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Title);
	}

	private sealed class PlainChild : TitledChild;

	private sealed class LoggingChild : TitledChild
	{
		[Inject]
		private ILogger<LoggingChild> Logger { get; set; } = default!;
	}

	private sealed class IgnoringChild : TitledChild
	{
		[Inject, IgnoreState]
		private Cart Cart { get; set; } = default!;
	}

	private sealed class CountingChild : TitledChild
	{
		private int _count;

		public override void ChangeUnseen() => _count++;
	}

	private sealed class MutableFieldChild : TitledChild
	{
		private Cart _model = new();

		public override void ChangeUnseen() => _model.Count++;
	}

	private sealed class ReadonlyListChild : TitledChild
	{
		private readonly List<string> _items = [];

		[Parameter]
		public RenderFragment? ChildContent { get; set; }

		public override void ChangeUnseen() => _items.Add("milk");
	}

	private sealed class LongListChild : TitledChild
	{
		[TrackState(TrackCollectionContents = true)]
		private readonly List<string> _lines = [.. Enumerable.Repeat("line", ValueComparer.MaxCollectionItems + 1)];

		public override void ChangeUnseen() => _lines[^1] = "edited";
	}

	private class LoadingChild : TitledChild
	{
		protected override Task OnParametersSetAsync() => Task.Delay(Timeout.Infinite);
	}

	private sealed class LoadingListChild : LoadingChild
	{
		private readonly List<string> _items = [];

		public override void ChangeUnseen() => _items.Add("milk");
	}

	private class HostedChild : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedChild() => _tracker = ComponentRenderTracker.Attach(this);

		[Parameter]
		public EventCallback OnClick { get; set; }

		[Parameter]
		public Theme? Theme { get; set; }

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		protected virtual int ItemCount => 0;

		protected virtual void ChangeUnseen() { }

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) =>
			Button(builder, "child", EventCallback.Factory.Create(this, ClickAsync), ItemCount);

		private Task ClickAsync()
		{
			ChangeUnseen();
			return OnClick.InvokeAsync();
		}
	}

	private sealed class HostedListChild : HostedChild
	{
		private readonly List<string> _items = [];

		protected override int ItemCount => _items.Count;

		protected override void ChangeUnseen() => _items.Add("milk");
	}

	private static void Button(RenderTreeBuilder builder, string id, EventCallback onClick, object content)
	{
		builder.OpenElement(0, "button");
		builder.AddAttribute(1, "id", id);
		builder.AddAttribute(2, "onclick", onClick);
		builder.AddContent(3, content);
		builder.CloseElement();
	}
}
