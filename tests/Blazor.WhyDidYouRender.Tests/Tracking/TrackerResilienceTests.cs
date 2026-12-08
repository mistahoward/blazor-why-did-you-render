using System.Collections;
using System.Collections.ObjectModel;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>What the tracker says, and doesn't break, when something it depends on fails.</summary>
public class TrackerResilienceTests
{
	[Fact]
	public async Task A_collection_that_changes_while_it_is_copied_makes_the_render_cannot_tell_and_names_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ItemList>();

		cut.Instance.Source.AddDuringNextCopy = 3;
		await cut.InvokeAsync(cut.Instance.Refresh);

		AssertCannotSee(nameof(ItemList.Items), tracking.LastFor<ItemList>());
	}

	[Fact]
	public async Task The_render_after_a_failed_copy_has_nothing_to_compare_with_and_the_one_after_that_does()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ItemList>();
		cut.Instance.Source.AddDuringNextCopy = 3;
		await cut.InvokeAsync(cut.Instance.Refresh);

		// Back to what the first render had. The second one showed the 3, so this render is needed.
		cut.Instance.Source.Remove(3);
		await cut.InvokeAsync(cut.Instance.Refresh);
		AssertCannotSee(nameof(ItemList.Items), tracking.LastFor<ItemList>());

		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<ItemList>().Verdict);
		Assert.Empty(tracking.LastFor<ItemList>().UnobservedFields);
	}

	[Fact]
	public async Task A_change_the_failed_copy_missed_is_not_blamed_on_the_next_render()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ItemList>();
		cut.Instance.Source.AddDuringNextCopy = 3;
		await cut.InvokeAsync(cut.Instance.Refresh);

		await cut.InvokeAsync(cut.Instance.Refresh);

		AssertCannotSee(nameof(ItemList.Items), tracking.LastFor<ItemList>());
	}

	[Fact]
	public async Task A_property_that_throws_on_the_first_render_is_not_a_change_on_the_second()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LateTitle>();

		cut.Instance.IsReady = true;
		await cut.InvokeAsync(cut.Instance.Refresh);
		AssertCannotSee(nameof(LateTitle.Title), tracking.LastFor<LateTitle>());

		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<LateTitle>().Verdict);
	}

	[Fact]
	public async Task A_property_that_always_throws_keeps_every_render_from_being_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LateTitle>();

		for (var i = 0; i < 2; i++)
		{
			await cut.InvokeAsync(cut.Instance.Refresh);
			AssertCannotSee(nameof(LateTitle.Title), tracking.LastFor<LateTitle>());
		}
	}

	[Fact]
	public void Every_member_that_could_not_be_read_is_named()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		bunit.Render<TwoBrokenGetters>();

		Assert.Equal(["First", "Second"], tracking.LastFor<TwoBrokenGetters>().UnobservedFields);
	}

	[Fact]
	public async Task A_member_whose_Equals_throws_makes_only_that_render_cannot_tell_and_names_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceTag<Plain>>();

		for (var amount = 1; amount <= 2; amount++)
		{
			cut.Instance.Price = new Money(amount);
			await cut.InvokeAsync(cut.Instance.Refresh);
			AssertCannotSee(nameof(PriceTag<Plain>.Price), tracking.LastFor<PriceTag<Plain>>());
		}

		// Both values were read, so the next render has the last one's to compare with.
		cut.Instance.Price = new Money(2);
		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<PriceTag<Plain>>().Verdict);
		AssertReportedOnce<PriceTag<Plain>>(tracking);
	}

	[Fact]
	public async Task A_change_beside_a_member_whose_Equals_throws_is_still_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceTag<Beside>>();

		(cut.Instance.Price, cut.Instance.Title) = (new Money(1), "new");
		await cut.InvokeAsync(cut.Instance.Refresh);

		var render = tracking.LastFor<PriceTag<Beside>>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(nameof(PriceTag<Beside>.Title), Assert.Single(render.StateChanges).Name);
	}

	[Fact]
	public void A_parameter_whose_Equals_throws_against_the_last_renders_value_is_cannot_tell()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceLabel>(p => p.Add(c => c.Price, new Money(0)));

		// The parent's new instance equals what the component set, and only the last render's value makes Equals throw.
		cut.Instance.Price = new Money(1);
		cut.Render(p => p.Add(c => c.Price, new Money(1)));
		AssertCannotSee(nameof(PriceLabel.Price), tracking.LastFor<PriceLabel>());

		cut.Render(p => p.Add(c => c.Price, new Money(1)));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<PriceLabel>().Verdict);
		AssertReportedOnce<PriceLabel>(tracking);
	}

	[Fact]
	public void A_parameter_whose_Equals_throws_makes_only_that_render_cannot_tell_and_names_it() =>
		AssertOnlyThatRenderIsCannotTell<Plain>(nameof(PriceCard<Plain>.Price), (p, price) => p.Add(c => c.Price, price));

	[Fact]
	public void A_TrackState_parameter_whose_Equals_throws_is_compared_twice_and_reported_once() =>
		AssertOnlyThatRenderIsCannotTell<Tracked>(nameof(PriceCard<Tracked>.TrackedPrice), (p, price) => p.Add(c => c.TrackedPrice, price));

	[Fact]
	public void A_collection_parameter_holding_an_item_whose_Equals_throws_is_cannot_tell() =>
		AssertOnlyThatRenderIsCannotTell<Listed>(nameof(PriceCard<Listed>.Prices), (p, price) => p.Add(c => c.Prices, [price]));

	[Fact]
	public void A_captured_attribute_whose_Equals_throws_is_cannot_tell() =>
		AssertOnlyThatRenderIsCannotTell<Captured>(
			nameof(PriceCard<Captured>.Attributes),
			(p, price) => p.AddUnmatched("data-price", price)
		);

	private static void AssertOnlyThatRenderIsCannotTell<TTest>(
		string parameter,
		Action<ComponentParameterCollectionBuilder<PriceCard<TTest>>, Money> pass
	)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceCard<TTest>>(p => pass(p, new Money(0)));

		for (var amount = 1; amount <= 2; amount++)
		{
			cut.Render(p => pass(p, new Money(amount)));
			AssertCannotCompare(parameter, tracking.LastFor<PriceCard<TTest>>());
		}

		// Both values were read, so the next one has the last to compare with.
		cut.Render(p => pass(p, new Money(2)));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<PriceCard<TTest>>().Verdict);
		AssertReportedOnce<PriceCard<TTest>>(tracking);
	}

	[Fact]
	public void A_change_beside_a_parameter_or_attribute_whose_Equals_throws_is_still_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceCard<Beside>>(p => Pass(p, new Money(0), "old", "same"));

		cut.Render(p => Pass(p, new Money(1), "new", "same"));
		AssertOnlyChanged(nameof(PriceCard<Beside>.Title));

		cut.Render(p => Pass(p, new Money(2), "new", "other"));
		AssertOnlyChanged(nameof(PriceCard<Beside>.Attributes));

		static void Pass(ComponentParameterCollectionBuilder<PriceCard<Beside>> parameters, Money price, string title, string cssClass) =>
			parameters.Add(c => c.Price, price).Add(c => c.Title, title).AddUnmatched("data-price", price).AddUnmatched("class", cssClass);

		void AssertOnlyChanged(string name)
		{
			var render = tracking.LastFor<PriceCard<Beside>>();
			Assert.Equal(RenderVerdict.Necessary, render.Verdict);
			Assert.Equal(name, Assert.Single(render.Triggers.Parameters, p => p.Kind == ParameterChangeKind.Changed).Name);
		}
	}

	[Fact]
	public void A_collection_parameter_that_changes_mid_copy_is_cannot_tell_until_there_is_a_copy_to_compare_with()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		ItemsChangedMidCopy source = [1, 2];
		var items = source.AsReadOnly();
		var cut = bunit.Render<ItemLabel>(p => p.Add(c => c.Items, items));

		source.AddDuringNextCopy = 3;
		for (var i = 0; i < 2; i++)
		{
			cut.Render(p => p.Add(c => c.Items, items));
			AssertCannotCompare(nameof(ItemLabel.Items), tracking.LastFor<ItemLabel>());
		}

		cut.Render(p => p.Add(c => c.Items, items));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<ItemLabel>().Verdict);
		Assert.Single(tracking.Failures);
	}

	[Fact]
	public void A_parameter_whose_getter_throws_makes_only_that_render_cannot_tell()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LateLabel>(p => p.Add(c => c.Title, "a"));

		cut.Instance.IsReady = false;
		cut.Render(p => p.Add(c => c.Title, "a"));
		AssertCannotCompare(nameof(LateLabel.Title), tracking.LastFor<LateLabel>());

		cut.Instance.IsReady = true;
		cut.Render(p => p.Add(c => c.Title, "a"));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<LateLabel>().Verdict);
		Assert.Single(tracking.Failures);
	}

	[Fact]
	public void A_component_created_with_new_and_never_injected_renders_untracked()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		Assert.Equal("True", bunit.Render<HostOfANewComponent>().Markup);

		Assert.Empty(tracking.EventsFor<LateTitle>());
	}

	private static void AssertCannotSee(string name, RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal([name], render.UnobservedFields);
		Assert.Empty(render.StateChanges);
	}

	private static void AssertCannotCompare(string parameter, RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal(parameter, Assert.Single(render.Triggers.Parameters, p => p.Kind == ParameterChangeKind.CannotCompare).Name);
		Assert.Empty(render.StateChanges);
	}

	private static void AssertReportedOnce<TComponent>(RecordingTrackingContext tracking)
	{
		var failure = Assert.Single(tracking.Failures);
		Assert.Equal((TrackingFailure.State, typeof(TComponent)), (failure.Failure, failure.ComponentType));
		Assert.IsType<NotSupportedException>(failure.Exception);
	}

	/// <summary>Immutable, with an <c>Equals</c> that throws instead of saying no.</summary>
	private sealed class Money(int amount) : IEquatable<Money>
	{
		private readonly int _amount = amount;

		public bool Equals(Money? other) => other?._amount == _amount ? true : throw new NotSupportedException("different amounts");

		public override bool Equals(object? obj) => Equals(obj as Money);

		public override int GetHashCode() => _amount;
	}

	/// <summary>A failure is reported once per component type, so each test uses its own.</summary>
	private sealed class PriceTag<TTest> : TrackedComponentBase
	{
		[TrackState]
		public Money Price { get; set; } = new(0);

		public string Title { get; set; } = "";

		public void Refresh() => StateHasChanged();
	}

	private sealed class PriceLabel : TrackedComponentBase
	{
		[Parameter]
		public Money? Price { get; set; }
	}

	/// <summary>A failure is reported once per component type, so each test that counts them uses its own.</summary>
	private sealed class PriceCard<TTest> : TrackedComponentBase
	{
		[Parameter]
		public Money? Price { get; set; }

		[Parameter, TrackState]
		public Money? TrackedPrice { get; set; }

		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<Money>? Prices { get; set; }

		[Parameter]
		public string? Title { get; set; }

		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }
	}

	private sealed class Plain;

	private sealed class Tracked;

	private sealed class Listed;

	private sealed class Captured;

	private sealed class Beside;

	private sealed class ItemLabel : TrackedComponentBase
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public ReadOnlyCollection<int>? Items { get; set; }
	}

	private class Label : TrackedComponentBase
	{
		[Parameter]
		public virtual string? Title { get; set; }
	}

	private sealed class LateLabel : Label
	{
		[IgnoreState]
		public bool IsReady { get; set; } = true;

		public override string? Title
		{
			get => IsReady ? base.Title : throw new InvalidOperationException("not ready");
			set => base.Title = value;
		}
	}

	/// <summary>Draws a component it created itself, so Blazor never injects that component's services.</summary>
	private sealed class HostOfANewComponent : IComponent
	{
		private readonly IComponent _component = new LateTitle { IsReady = true };

		public void Attach(RenderHandle renderHandle) => _component.Attach(renderHandle);

		public Task SetParametersAsync(ParameterView parameters) => _component.SetParametersAsync(parameters);
	}

	private sealed class ItemList : TrackedComponentBase
	{
		public ItemList() => Items = Source.AsReadOnly();

		[IgnoreState]
		public ItemsChangedMidCopy Source { get; } = [1, 2];

		[TrackState(TrackCollectionContents = true)]
		public ReadOnlyCollection<int> Items { get; }

		public void Refresh() => StateHasChanged();
	}

	/// <summary>
	/// Adds an item while it's being copied, as another thread would. The components only hold a read-only view of it: a
	/// copy never shows everything about a collection with a member of its own.
	/// </summary>
	private sealed class ItemsChangedMidCopy : List<int>, IEnumerable<int>
	{
		public int? AddDuringNextCopy { get; set; }

		IEnumerator<int> IEnumerable<int>.GetEnumerator()
		{
			foreach (var item in this)
			{
				if (AddDuringNextCopy is { } added)
				{
					AddDuringNextCopy = null;
					Add(added);
				}

				yield return item;
			}
		}

		IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<int>)this).GetEnumerator();
	}

	private sealed class TwoBrokenGetters : TrackedComponentBase
	{
		[TrackState]
		public int First => throw new InvalidOperationException();

		[TrackState]
		public int Second => throw new InvalidOperationException();
	}

	private sealed class LateTitle : TrackedComponentBase
	{
		[IgnoreState]
		public bool IsReady { get; set; }

		[TrackState]
		public string Title => IsReady ? "ready" : throw new InvalidOperationException("not ready");

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, IsReady);
	}
}
