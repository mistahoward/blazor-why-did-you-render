using System.Linq.Expressions;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>What the tracker decides to compare, seen through the verdicts of real components.</summary>
public class CatalogVerdictTests
{
	[Fact]
	public void A_layout_whose_page_changed_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedLayout>(p => p.Add(l => l.Body, "Orders"));

		cut.Render(p => p.Add(l => l.Body, "Customers"));

		Assert.Contains("Customers", cut.Markup);
		var render = tracking.LastFor<HostedLayout>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal("Body", Assert.Single(render.Triggers.Parameters).Name);
	}

	[Fact]
	public async Task An_error_boundary_that_changes_its_exception_in_place_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedBoundary>(p => p.AddChildContent<Thrower>());

		await cut.InvokeAsync(() => cut.Instance.AddNote("seen by support"));

		Assert.Contains("seen by support", cut.Markup);
		var render = tracking.LastFor<HostedBoundary>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["CurrentException"], render.UnobservedFields);

		// Catching it was a change the tracker does see.
		var caught = tracking.EventsFor<HostedBoundary>()[^2];
		Assert.Equal(RenderVerdict.Necessary, caught.Verdict);
		Assert.Equal("CurrentException", Assert.Single(caught.StateChanges).Name);
	}

	[Fact]
	public async Task A_component_that_changes_the_service_it_owns_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddScoped<Cart>();
		var cut = bunit.Render<HostedCartOwner>();

		await cut.InvokeAsync(() => cut.Instance.AddToCart());

		Assert.Equal("1", cut.Markup);
		var render = tracking.LastFor<HostedCartOwner>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Service"], render.UnobservedServices);
		Assert.Empty(render.UnobservedFields);
	}

	[Fact]
	public void A_parameter_the_component_reads_itself_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ParentOfReader>();

		cut.Render();

		var render = tracking.LastFor<ParameterReader>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		var parameter = Assert.Single(render.Triggers.Parameters);
		Assert.Equal(("Words", false, ParameterChangeKind.CannotCompare), (parameter.Name, parameter.IsCascading, parameter.Kind));
	}

	[Fact]
	public void A_plain_value_captured_from_a_primary_constructor_is_compared_like_a_field()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<CapturedValues>();

		cut.Find("#change").Click();

		var render = tracking.LastFor<CapturedValues>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(["count", "label"], render.StateChanges.Select(c => c.Name).Order());

		cut.Find("#nothing").Click();

		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<CapturedValues>().Verdict);
	}

	[Fact]
	public void TrackState_on_a_hand_written_parameters_field_compares_it_by_value()
	{
		// What the docs advise: the new but equal instance isn't a change, and the component's own change still shows.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PriceTag>(p => p.Add(t => t.Price, new Price(5)));

		cut.Render(p => p.Add(t => t.Price, new Price(5)));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<PriceTag>().Verdict);

		cut.Find("#raise").Click();
		var raised = tracking.LastFor<PriceTag>();
		Assert.Equal(RenderVerdict.Necessary, raised.Verdict);
		Assert.Equal("_price", Assert.Single(raised.StateChanges).Name);
	}

	[Fact]
	public void A_hand_written_parameters_mutable_field_changed_in_place_is_never_called_avoidable()
	{
		AssertCannotTellAfterAdding<UnmarkedItems>();
		AssertCannotTellAfterAdding<TrackedItems>();

		static void AssertCannotTellAfterAdding<TItems>()
			where TItems : ItemsBase
		{
			var (bunit, tracking) = RecordingTrackingContext.Create();
			using var _ = bunit;
			var cut = bunit.Render<TItems>();

			cut.Find("#add").Click();

			Assert.Contains("1 items", cut.Markup);
			var render = tracking.LastFor<TItems>();
			Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
			Assert.Equal(["_items"], render.UnobservedFields);
		}
	}

	private abstract class ItemsBase : TrackedComponentBase
	{
		public abstract List<string> Items { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => Items.Add("x"));
			builder.AddContent(10, $"{Items.Count} items");
		}
	}

	private sealed class UnmarkedItems : ItemsBase
	{
		private List<string> _items = [];

		[Parameter]
		public override List<string> Items
		{
			get => _items;
			set => _items = value;
		}
	}

	private sealed class TrackedItems : ItemsBase
	{
		[TrackState]
		private List<string> _items = [];

		[Parameter]
		public override List<string> Items
		{
			get => _items;
			set => _items = value;
		}
	}

	private sealed record Price(int Amount);

	private sealed class PriceTag : TrackedComponentBase
	{
		[TrackState]
		private Price _price = new(0);

		[Parameter]
		public Price Price
		{
			get => _price;
			set => _price = value;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "raise", () => _price = new(_price.Amount + 1));
			builder.AddContent(10, _price.Amount);
		}
	}

	[Fact]
	public void A_bound_inputs_expression_does_not_stop_an_avoidable_verdict()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var name = "Ada";
		var cut = bunit.Render<NameInput>(p => p.Bind(i => i.Value, name, value => name = value, () => name));

		cut.Find("#nothing").Click();

		Assert.NotNull(cut.Instance.ValueExpression);
		var render = tracking.LastFor<NameInput>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
		Assert.Empty(render.UnobservedFields);
	}

	private sealed class NameInput : TrackedComponentBase
	{
		[Parameter]
		public string Value { get; set; } = "";

		[Parameter]
		public EventCallback<string> ValueChanged { get; set; }

		[Parameter]
		public Expression<Func<string>>? ValueExpression { get; set; }

		/// <summary>What a validation message takes: any kind of expression is left out, not just a typed one.</summary>
		[Parameter]
		public LambdaExpression? For { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => { });
			builder.AddContent(10, Value);
		}
	}

	private sealed class CapturedValues(int count, string label) : TrackedComponentBase
	{
		public CapturedValues()
			: this(1, "one") { }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "change", () => (count, label) = (2, "two"));
			Button(builder, this, 10, "nothing", () => { });
			builder.AddContent(20, $"{count} {label}");
		}
	}

	private static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
	}

	private sealed class HostedLayout : LayoutComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedLayout() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Body);
	}

	private sealed class Thrower : ComponentBase
	{
		protected override void OnInitialized() => throw new InvalidOperationException("no orders");
	}

	private sealed class HostedBoundary : ErrorBoundaryBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedBoundary() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void AddNote(string note)
		{
			CurrentException!.Data["note"] = note;
			_tracker.BeforeStateHasChanged();
			StateHasChanged();
		}

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override Task OnErrorAsync(Exception exception) => Task.CompletedTask;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			if (CurrentException is null)
				builder.AddContent(0, ChildContent);
			else
				builder.AddContent(1, $"{CurrentException.Message} {CurrentException.Data["note"]}");
		}
	}

	private sealed class Cart
	{
		public int Count { get; set; }
	}

	private sealed class HostedCartOwner : OwningComponentBase<Cart>
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedCartOwner() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void AddToCart()
		{
			Service.Count++;
			_tracker.BeforeStateHasChanged();
			StateHasChanged();
		}

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Service.Count);
	}

	private sealed class ParentOfReader : ComponentBase
	{
		private readonly string[] _words = ["hello", "there"];

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<ParameterReader>(0);
			builder.AddComponentParameter(1, "Words", _words);
			builder.CloseComponent();
		}
	}

	/// <summary>Has no [Parameter] property: it takes its words out of the ParameterView.</summary>
	private sealed class ParameterReader : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;
		private string? _text;

		public ParameterReader() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			_text = string.Join(" ", parameters.GetValueOrDefault<string[]>("Words") ?? []);
			return base.SetParametersAsync(ParameterView.Empty);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _text);
	}
}
