using System.Linq.Expressions;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using static Blazor.WhyDidYouRender.Tracking.RenderVerdict;
using AttributeDictionary = System.Collections.Generic.Dictionary<string, object>;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A component that replaces its own parameter never gets "avoidable" for showing it, whatever kind it is.</summary>
public class OwnParameterChangeTests
{
	/// <summary>
	/// One line for each kind: what the parent passes, what the component replaces it with, and the verdict when the parent
	/// then passes the first again.
	/// </summary>
	private static readonly Dictionary<string, Func<Task>> _kinds = new()
	{
		["simple value"] = For<Plain<string>, string>("a", "own", Necessary),
		["record"] = For<Plain<Size>, Size>(new(1), new(2), Necessary),
		["mutable object"] = For<Plain<StringWriter>, StringWriter>(new(), new(), Necessary),
		["ordinary collection"] = For<Plain<List<int>>, List<int>>([1], [2], Necessary),
		["[TrackState] record"] = For<Tracked<Size>, Size>(new(1), new(2), Necessary),
		["TrackCollectionContents"] = For<TrackedItems, List<int>>([1], [2], Necessary),
		// Nothing says who changed those, so they're unseen instead of set by the component.
		["captured attributes"] = For<Captured, AttributeDictionary>(
			new() { ["title"] = "a" },
			new() { ["title"] = "own" },
			Undetermined,
			AssertAttributesAreUnseen
		),
		["cascading parameter"] = For<Cascading<Size>, Size>(new(1), new(2), Necessary),
		["overridden record"] = For<Overriding<Size>, Size>(new(1), new(2), Necessary),
		["Action"] = For<Plain<Action>, Action>(() => { }, () => _ = 1, Undetermined),
		["Func"] = For<Plain<Func<int>>, Func<int>>(() => 1, () => 2, Undetermined),
		["[TrackState] Func"] = For<Tracked<Func<int>>, Func<int>>(() => 1, () => 2, Undetermined),
		["RenderFragment"] = For<Plain<RenderFragment>, RenderFragment>(_ => { }, _ => { }, Undetermined),
		["overridden RenderFragment"] = For<Overriding<RenderFragment>, RenderFragment>(_ => { }, _ => { }, Undetermined),
		["RenderFragment<T>"] = For<Plain<RenderFragment<int>>, RenderFragment<int>>(_ => _ => { }, _ => _ => { }, Undetermined),
		["EventCallback"] = For<Plain<EventCallback>, EventCallback>(new(null, () => { }), new(null, () => { }), Undetermined),
		["EventCallback<T>"] = For<Plain<EventCallback<int>>, EventCallback<int>>(new(null, () => { }), default, Undetermined),
		["Expression"] = For<Plain<Expression<Func<int>>>, Expression<Func<int>>>(() => 1, () => 2, Undetermined),
	};

	public static TheoryData<string> Kinds => [.. _kinds.Keys];

	[Theory]
	[MemberData(nameof(Kinds))]
	public Task A_parameter_the_component_replaces_is_never_avoidable(string kind) => _kinds[kind]();

	/// <summary>One line for each: what the component assigns whenever its parameters are set, when the parent passes nothing.</summary>
	private static readonly Dictionary<string, Action> _assignedEveryTime = new()
	{
		["RenderFragment method"] = Every<RenderFragment>(c => c.Draw, Undetermined),
		["RenderFragment<T> method"] = Every<RenderFragment<int>>(c => c.DrawItem, Undetermined),
		["RenderFragment lambda C# caches"] = Every<RenderFragment>(_ => _ => { }, Avoidable),
		["EventCallback method"] = Every<EventCallback>(c => new(null, c.Save), Avoidable),
		["Action method"] = Every<Action>(c => c.Save, Avoidable),
		["Func method"] = Every<Func<int>>(c => c.GetHashCode, Avoidable),
		["RenderFragment lambda that captures"] = Every<RenderFragment>(c => _ => c.Save(), Necessary),
		["Func lambda that captures"] = Every<Func<int>>(c => () => c.GetHashCode(), Necessary),
	};

	public static TheoryData<string> AssignedEveryTime => [.. _assignedEveryTime.Keys];

	[Theory]
	[MemberData(nameof(AssignedEveryTime))]
	public void Code_the_component_assigns_whenever_its_parameters_are_set_is_compared_by_its_method(string code) =>
		_assignedEveryTime[code]();

	private static Action Every<T>(Func<Plain<T>, T> make, RenderVerdict verdict) =>
		() =>
		{
			var (bunit, tracking) = RecordingTrackingContext.Create();
			using var _ = bunit;
			var cut = bunit.Render<Plain<T>>();
			cut.Instance.WhenParametersAreSet = () => cut.Instance.Value = make(cut.Instance);
			cut.Render();

			cut.Render();

			var render = tracking.LastFor<Plain<T>>();
			Assert.Equal((3, verdict), (render.RenderNumber, render.Verdict));
			Assert.Equal(verdict == Necessary ? [("Value", true)] : [], render.StateChanges.Select(c => (c.Name, c.IsParameter)));
			Assert.Equal(verdict == Undetermined ? ["Value"] : [], render.UnobservedFields);
			Assert.Empty(render.Triggers.Parameters);
		};

	/// <summary>What <c>docs/how-it-works.md</c> suggests instead of assigning the method every time.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Default_content_kept_in_a_field_or_set_only_when_there_is_none_is_unchanged(bool isKept)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<WithDefault>(p => p.Add(c => c.IsKept, isKept));

		cut.Render();

		Assert.Equal([FirstRender, Avoidable], tracking.EventsFor<WithDefault>().Select(e => e.Verdict));
	}

	[Fact]
	public void A_handler_the_component_sets_and_the_parent_passes_back_is_set_by_the_component()
	{
		using var child = new Child<Plain<Action>, Action>(() => { });
		var handlers = new List<int>();
		child.Instance.Current = handlers.Clear;

		AssertIsItsOwnChange(child.Pass(handlers.Clear));
	}

	/// <summary>One line for each kind when parameters aren't compared, with the verdict while the component leaves it alone.</summary>
	private static readonly Dictionary<string, Func<Task>> _notCompared = new()
	{
		["simple value"] = WhenNotCompared("a", "own", Undetermined),
		["record"] = WhenNotCompared<Size>(new(1), new(2), Undetermined),
		["Func"] = WhenNotCompared<Func<int>>(() => 1, () => 2, Avoidable),
		["EventCallback"] = WhenNotCompared<EventCallback>(new(null, () => { }), new(null, () => { }), Avoidable),
		["RenderFragment"] = WhenNotCompared<RenderFragment>(_ => { }, _ => { }, Avoidable),
		["Expression"] = WhenNotCompared<Expression<Func<int>>>(() => 1, () => 2, Avoidable),
	};

	public static TheoryData<string> NotCompared => [.. _notCompared.Keys];

	[Theory]
	[MemberData(nameof(NotCompared))]
	public Task A_parameter_the_component_replaces_is_unseen_when_parameters_are_not_compared(string kind) => _notCompared[kind]();

	private static Func<Task> WhenNotCompared<T>(T passed, T own, RenderVerdict untouched) =>
		async () =>
		{
			var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackParameterChanges = false });
			using var _ = bunit;
			var cut = bunit.Render<OneParameter<T>>(p => p.Add(c => c.Value, passed));

			await cut.InvokeAsync(() => cut.Instance.Set(passed));
			Assert.Equal(untouched, tracking.LastFor<OneParameter<T>>().Verdict);

			await cut.InvokeAsync(() => cut.Instance.Set(own));
			var render = tracking.LastFor<OneParameter<T>>();
			Assert.Equal((Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
			Assert.Equal(["Value"], render.UnobservedFields);
		};

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Content_and_captured_attributes_replaced_together_are_each_judged_their_own_way(bool comparesParameters)
	{
		var options = TestTrackingOptions.Default with { TrackParameterChanges = comparesParameters };
		var (bunit, tracking) = RecordingTrackingContext.Create(options);
		using var _ = bunit;
		var cut = bunit.Render<WithAttributes>(p => p.Add(c => c.Value, _ => { }).AddUnmatched("title", "a"));

		await cut.InvokeAsync(() =>
		{
			cut.Instance.Attributes = null;
			cut.Instance.Set(_ => { });
		});

		var render = tracking.LastFor<WithAttributes>();
		Assert.Equal((comparesParameters ? Necessary : Undetermined, "Attributes"), (render.Verdict, render.UnseenCapturedAttributes));
		Assert.Equal(comparesParameters ? ["Attributes"] : ["Value", "Attributes"], render.UnobservedFields);
		Assert.Equal(comparesParameters ? ["Value"] : [], render.StateChanges.Select(c => c.Name));
	}

	[Fact]
	public async Task Handlers_and_content_the_component_never_touches_keep_their_verdicts()
	{
		var saved = new List<int>();
		using var handler = new Child<Plain<EventCallback>, EventCallback>(new(null, saved.Clear));
		RenderFragment content = _ => { };
		using var fragment = new Child<Plain<RenderFragment>, RenderFragment>(content);
		using var bound = new Child<Plain<Expression<Func<int>>>, Expression<Func<int>>>(() => saved.Count);

		// Blazor makes a new delegate for the same method every time.
		Assert.Equal(Avoidable, handler.Pass(new(null, saved.Clear)).Verdict);
		Assert.Equal(Avoidable, fragment.Pass(content).Verdict);
		AssertCannotBeCompared(fragment.Pass(_ => { }));
		AssertCannotBeCompared(bound.Pass(() => saved.Count));
		Assert.Equal(Avoidable, (await handler.HandleEventAsync(() => Task.CompletedTask)).Verdict);
		Assert.Equal(Avoidable, (await fragment.HandleEventAsync(() => Task.CompletedTask)).Verdict);
		Assert.Equal(Avoidable, (await bound.HandleEventAsync(() => Task.CompletedTask)).Verdict);
	}

	[Fact]
	public async Task IgnoreState_leaves_out_content_the_component_replaces_but_not_what_the_parent_passes()
	{
		RenderFragment content = _ => { };
		using var child = new Child<Ignored<RenderFragment>, RenderFragment>(content);

		var own = await child.HandleEventAsync(() => Task.FromResult(child.Instance.Current = _ => { }));

		Assert.Equal(Avoidable, own.Verdict);
		AssertCannotBeCompared(child.Pass(content));
	}

	private static void AssertCannotBeCompared(RenderEvent render)
	{
		Assert.Equal((Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Empty(render.StateChanges);
	}

	private static Func<Task> For<THolder, T>(T passed, T own, RenderVerdict whenPassedAgain, Action<RenderEvent>? assertOwn = null)
		where THolder : Holder<T> =>
		async () =>
		{
			assertOwn ??= AssertIsItsOwnChange;
			using var child = new Child<THolder, T>(passed);
			assertOwn(await child.HandleEventAsync(() => Task.FromResult(child.Instance.Current = own)));
			Assert.Equal(whenPassedAgain, child.Pass(passed).Verdict);

			var afterAnAwait = await child.HandleEventAsync(async () =>
			{
				await Task.Yield();
				child.Instance.Current = own;
			});
			assertOwn(afterAnAwait);
			child.Pass(passed);

			child.Instance.WhenParametersAreSet = () => child.Instance.Current = own;
			Assert.NotEqual(Avoidable, child.Pass(passed).Verdict);
		};

	private static void AssertAttributesAreUnseen(RenderEvent render)
	{
		Assert.Equal((Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal("Attributes", render.UnseenCapturedAttributes);
		Assert.Empty(render.StateChanges);
	}

	private static void AssertIsItsOwnChange(RenderEvent render)
	{
		Assert.Equal(Necessary, render.Verdict);
		Assert.True(Assert.Single(render.StateChanges).IsParameter);
	}

	private sealed class Child<THolder, T> : IDisposable
		where THolder : Holder<T>
	{
		private readonly BunitContext _bunit;
		private readonly IRenderedComponent<Parent<THolder, T>> _parent;

		public Child(T passed)
		{
			(_bunit, Tracking) = RecordingTrackingContext.Create();
			_parent = _bunit.Render<Parent<THolder, T>>(p => p.Add(c => c.Passed, passed));
		}

		public RecordingTrackingContext Tracking { get; }

		public THolder Instance => _parent.FindComponent<THolder>().Instance;

		public async Task<RenderEvent> HandleEventAsync(Func<Task> handler)
		{
			await _parent.InvokeAsync(() => EventCallback.Factory.Create(Instance, handler).InvokeAsync());
			return LastRender();
		}

		public RenderEvent Pass(T passed)
		{
			var rendersBefore = Tracking.EventsFor<THolder>().Count;
			_parent.Render(p => p.Add(c => c.Passed, passed));
			Assert.True(Tracking.EventsFor<THolder>().Count > rendersBefore);
			return LastRender();
		}

		public void Dispose() => _bunit.Dispose();

		private RenderEvent LastRender()
		{
			Assert.Empty(Tracking.Failures);
			return Tracking.LastFor<THolder>();
		}
	}

	private sealed class Parent<THolder, T> : ComponentBase
		where THolder : Holder<T>
	{
		[Parameter]
		public T Passed { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<CascadingValue<T>>(0);
			builder.AddComponentParameter(1, "Value", Passed);
			builder.AddComponentParameter(2, "ChildContent", (RenderFragment)BuildHolder);
			builder.CloseComponent();
		}

		private void BuildHolder(RenderTreeBuilder builder)
		{
			builder.OpenComponent<THolder>(0);
			// A new but equal record, or Blazor wouldn't render the child again for the same string.
			builder.AddComponentParameter(1, "Size", new Size(1));
			if (Passed is AttributeDictionary attributes)
				builder.AddMultipleAttributes(2, attributes);
			else if (typeof(THolder) != typeof(Cascading<T>))
				builder.AddComponentParameter(3, "Value", Passed);
			builder.CloseComponent();
		}
	}

	private sealed record Size(int Width);

	private class OneParameter<T> : TrackedComponentBase
	{
		[Parameter]
		public T? Value { get; set; }

		public void Set(T value)
		{
			Value = value;
			StateHasChanged();
		}
	}

	private sealed class WithDefault : TrackedComponentBase
	{
		private RenderFragment? _default;

		[Parameter]
		public RenderFragment? ChildContent { get; set; }

		[Parameter]
		public bool IsKept { get; set; }

		protected override void OnParametersSet()
		{
			if (IsKept)
				ChildContent = _default ??= BuildDefault;
			else
				ChildContent ??= BuildDefault;
		}

		private void BuildDefault(RenderTreeBuilder builder) => builder.AddContent(0, "Nothing here yet");
	}

	private sealed class WithAttributes : OneParameter<RenderFragment>
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }
	}

	private abstract class Holder<T> : TrackedComponentBase
	{
		[Parameter]
		public Size? Size { get; set; }

		[IgnoreState]
		public Action? WhenParametersAreSet { get; set; }

		public abstract T? Current { get; set; }

		public void Draw(RenderTreeBuilder builder) => builder.AddContent(0, Size?.Width);

		public RenderFragment DrawItem(int item) => Draw;

		public void Save() => Size = null;

		protected override void OnParametersSet() => WhenParametersAreSet?.Invoke();
	}

	private class Plain<T> : Holder<T>
	{
		[Parameter]
		public virtual T? Value { get; set; }

		public override T? Current
		{
			get => Value;
			set => Value = value;
		}
	}

	private sealed class Overriding<T> : Plain<T>
	{
		public override T? Value { get; set; }
	}

	private sealed class Tracked<T> : Holder<T>
	{
		[Parameter, TrackState]
		public T? Value { get; set; }

		public override T? Current
		{
			get => Value;
			set => Value = value;
		}
	}

	private sealed class Ignored<T> : Holder<T>
	{
		[Parameter, IgnoreState]
		public T? Value { get; set; }

		public override T? Current
		{
			get => Value;
			set => Value = value;
		}
	}

	private sealed class Cascading<T> : Holder<T>
	{
		[CascadingParameter]
		public T? Value { get; set; }

		public override T? Current
		{
			get => Value;
			set => Value = value;
		}
	}

	private sealed class TrackedItems : Holder<List<int>>
	{
		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<int>? Value { get; set; }

		public override List<int>? Current
		{
			get => Value;
			set => Value = value;
		}
	}

	private sealed class Captured : Holder<AttributeDictionary>
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public AttributeDictionary? Attributes { get; set; }

		public override AttributeDictionary? Current
		{
			get => Attributes;
			set => Attributes = value;
		}
	}
}
