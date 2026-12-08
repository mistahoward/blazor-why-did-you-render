using System.Collections.Immutable;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A type can look immutable while the object at hand is of a class that derives from it and changes in place.</summary>
public class SubclassVerdictTests
{
	[Theory]
	[InlineData(nameof(Canvas.Field))]
	[InlineData(nameof(Canvas.ReadOnly))]
	[InlineData(nameof(Canvas.ByValue))]
	[InlineData(nameof(Canvas.WithContentsOption))]
	[InlineData(nameof(Canvas.Parameter))]
	[InlineData(nameof(Canvas.Items))]
	public async Task A_member_declared_as_a_plain_record_that_holds_a_mutable_one_is_cannot_tell(string member)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var shape = new MutableShape("label") { Text = "old" };
		Shape For(string name) => name == member ? shape : new Shape("plain");
		bunit.ComponentFactories.Add(new Canvas(For));
		var cut = bunit.Render<Canvas>(p => p.Add(c => c.Parameter, For(nameof(Canvas.Parameter))));

		shape.Text = "new";
		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Contains("label new", cut.Markup);
		var render = tracking.LastFor<Canvas>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal([member], render.UnobservedFields);
	}

	[Fact]
	public async Task A_service_declared_as_a_plain_class_that_is_a_mutable_one_is_cannot_tell()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var theme = new SwitchableTheme { Current = "light" };
		bunit.Services.AddSingleton<Theme>(theme);
		var cut = bunit.Render<Themed>();

		theme.Current = "dark";
		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Equal("dark", cut.Markup);
		var render = tracking.LastFor<Themed>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal([nameof(Themed.Theme)], render.UnobservedServices);
		Assert.Empty(render.UnobservedFields);
	}

	[Fact]
	public void An_owned_service_that_could_be_a_mutable_one_is_cannot_tell_and_is_not_created_to_find_out()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var created = 0;
		bunit.Services.AddScoped<Theme>(_ =>
		{
			created++;
			return new SwitchableTheme();
		});
		var cut = bunit.Render<OwnerOfATheme>();

		cut.Render();

		Assert.Equal(["Service"], tracking.LastFor<OwnerOfATheme>().UnobservedServices);
		Assert.Equal(0, created);
	}

	[Fact]
	public async Task A_plain_record_inside_something_else_could_be_a_mutable_one()
	{
		await AssertCannotTell(new Drawing(new Shape("a")));
		await AssertCannotTell((1, new Shape("a")));
		await AssertCannotTell(ImmutableList.Create(new Shape("a")));
		await AssertCannotTell(new Link("a", null));
	}

	[Fact]
	public void A_tracked_dictionary_of_plain_records_could_hold_a_mutable_one() =>
		Assert.False(ValueComparer.CollectionCopyShowsEveryChange(typeof(Dictionary<int, Shape>)));

	[Fact]
	public async Task A_plain_record_or_an_immutable_one_derived_from_it_is_still_avoidable()
	{
		await AssertAvoidable(new Shape("a"));
		await AssertAvoidable<Shape>(new Circle("a", 1));
		await AssertAvoidable(new SealedDrawing(new("a")));
		await AssertAvoidable(ImmutableList.Create(new SealedShape("a")));
		await AssertAvoidable(new SelfReferring(null));
	}

	[Fact]
	public async Task A_tracked_list_of_plain_records_is_still_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.ComponentFactories.Add(new Canvas(name => name.Length > 5 ? new Circle(name, 1) : new Shape(name)));
		var cut = bunit.Render<Canvas>();

		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Canvas>().Verdict);
	}

	[Fact]
	public async Task A_service_declared_and_registered_as_a_plain_class_is_still_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddSingleton<Theme>();
		var cut = bunit.Render<Themed>();

		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Themed>().Verdict);
	}

	private static async Task AssertAvoidable<T>(T value)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Receiver<T>>(p => p.Add(c => c.Value, value));

		cut.Render(p => p.Add(c => c.Value, value));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Receiver<T>>().Verdict);

		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Receiver<T>>().Verdict);
	}

	private static async Task AssertCannotTell<T>(T value)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Receiver<T>>(p => p.Add(c => c.Value, value));

		cut.Render(p => p.Add(c => c.Value, value));
		Assert.Equal(RenderReason.ParameterCannotBeCompared, tracking.LastFor<Receiver<T>>().Reason);

		await cut.InvokeAsync(cut.Instance.Refresh);
		Assert.Equal(RenderReason.UnobservedState, tracking.LastFor<Receiver<T>>().Reason);
	}

	private record Shape(string Name)
	{
		public virtual string Describe() => Name;
	}

	private sealed record MutableShape(string Name) : Shape(Name)
	{
		public string Text { get; set; } = "";

		public override string Describe() => $"{Name} {Text}";
	}

	private record Circle(string Name, int Radius) : Shape(Name);

	private sealed record SealedShape(string Name);

	private sealed record SealedDrawing(SealedShape Main);

	/// <summary>A delegate only takes or returns a plain record, and this one comes back to the type that holds it.</summary>
	private sealed record SelfReferring(Func<Shape, SelfReferring>? Follow);

	private sealed record Drawing(Shape Main);

	/// <summary>The next one can be of a class that derives from this.</summary>
	private record Link(string Name, Link? Next);

	private class Theme
	{
		public virtual string Name => "plain";
	}

	private sealed class SwitchableTheme : Theme
	{
		public string Current { get; set; } = "";

		public override string Name => Current;
	}

	/// <summary>Every way to hold a shape.</summary>
	private sealed class Canvas : TrackedComponentBase
	{
		public readonly Shape ReadOnly;

		public Shape Field;

		[TrackState]
		public Shape ByValue;

		[TrackState(TrackCollectionContents = true)]
		public Shape WithContentsOption;

		[TrackState(TrackCollectionContents = true)]
		public List<Shape> Items;

		public Canvas(Func<string, Shape> shapeFor)
		{
			ReadOnly = shapeFor(nameof(ReadOnly));
			Field = shapeFor(nameof(Field));
			ByValue = shapeFor(nameof(ByValue));
			WithContentsOption = shapeFor(nameof(WithContentsOption));
			Items = [new("first"), shapeFor(nameof(Items))];
		}

		[Parameter]
		public Shape? Parameter { get; set; }

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			foreach (var shape in (Shape?[])[ReadOnly, Field, ByValue, WithContentsOption, Parameter, .. Items])
				builder.AddContent(0, $"{shape?.Describe()},");
		}
	}

	private sealed class Themed : TrackedComponentBase
	{
		[Inject]
		public Theme Theme { get; set; } = default!;

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Theme.Name);
	}

	/// <summary>Hosts its tracker, because <c>OwningComponentBase</c> is already its base.</summary>
	private sealed class OwnerOfATheme : OwningComponentBase<Theme>
	{
		private readonly ComponentRenderTracker _tracker;

		public OwnerOfATheme() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		public IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}
	}

	private sealed class Receiver<T> : TrackedComponentBase
	{
		[Parameter]
		public T? Value { get; set; }

		public void Refresh() => StateHasChanged();
	}
}
