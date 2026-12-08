using System.Collections;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using static Blazor.WhyDidYouRender.Tracking.RenderVerdict;
using AttributeDictionary = System.Collections.Generic.Dictionary<string, object>;
using AttributePair = System.Collections.Generic.KeyValuePair<string, object>;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Attributes captured with <c>CaptureUnmatchedValues</c>. The parent and the component can both change them, and the
/// tracker sees that they differ from the last render, never who did it.
/// </summary>
public sealed class CapturedAttributesTests : IDisposable
{
	private static readonly TrackingOptions _withoutParameters = TestTrackingOptions.Default with { TrackParameterChanges = false };

	/// <summary>What a component can make of the <c>title="a" lang="en"</c> it was passed.</summary>
	private static readonly Dictionary<string, Func<AttributeDictionary, IEnumerable<AttributePair>?>> _ways = new()
	{
		["replaced"] = _ => new AttributeDictionary { ["title"] = "own", ["lang"] = "en" },
		["edited"] = attributes => With(attributes, "title", "own"),
		["a lambda added"] = attributes => With(attributes, "onclick", () => attributes.Count),
		["a mutable object added"] = attributes => With(attributes, "data-items", new List<string>()),
		["an array in another order"] = attributes => attributes.OrderBy(a => a.Key).ToArray(),
		["null"] = _ => null,
		["empty"] = _ => new AttributeDictionary(),
		["more than its pairs"] = attributes => new Themed(attributes),
		["lazy"] = attributes => attributes.Where(_ => throw new InvalidOperationException("It's never enumerated.")),
	};

	private readonly BunitContext _bunit;
	private readonly RecordingTrackingContext _tracking;

	public CapturedAttributesTests() => (_bunit, _tracking) = RecordingTrackingContext.Create();

	public static TheoryData<string> Ways => [.. _ways.Keys];

	public void Dispose() => _bunit.Dispose();

	[Theory]
	[MemberData(nameof(Ways))]
	public async Task What_the_component_makes_of_them_is_unseen_and_so_is_the_parent_passing_the_old_ones(string way)
	{
		var cut = Render<Splatting>();
		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = _ways[way]((AttributeDictionary)c.Attributes!)));
		AssertUnseen(Pass(cut));
		Assert.Empty(_tracking.Failures);
	}

	[Theory]
	[MemberData(nameof(Ways))]
	public async Task IgnoreState_leaves_out_only_the_components_own_renders(string way)
	{
		var cut = Render<Ignoring>();
		var own = await RenderAfterAsync(cut, c => c.Attributes = _ways[way]((AttributeDictionary)c.Attributes!));
		Assert.Equal(Avoidable, own.Verdict);
		AssertUnseen(Pass(cut));
	}

	[Fact]
	public async Task None_and_an_empty_set_are_not_the_same()
	{
		var cut = _bunit.Render<Splatting>();

		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = new AttributeDictionary()));
		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = null));
	}

	[Fact]
	public async Task What_they_hold_besides_their_pairs_is_unseen_when_it_changes_in_place()
	{
		var themed = new Themed([]);
		var cut = Render<Splatting>();
		await RenderAfterAsync(cut, c => c.Attributes = themed);

		AssertUnseen(await RenderAfterAsync(cut, _ => themed.Theme = "dark"));
	}

	[Fact]
	public async Task A_copy_that_fails_leaves_that_render_and_the_next_one_unseen()
	{
		var cut = Render<Splatting>();

		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = new Broken()));
		Assert.Equal(TrackingFailure.State, Assert.Single(_tracking.Failures).Failure);
		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = new AttributeDictionary()));
		Assert.Equal(Avoidable, (await RenderAfterAsync(cut, _ => { })).Verdict);
	}

	[Fact]
	public void The_same_attributes_from_the_parent_in_another_order_are_unseen()
	{
		var cut = Render<Splatting>();

		cut.Render(p => p.AddUnmatched("lang", "en").AddUnmatched("title", "a"));

		AssertUnseen(_tracking.LastFor<Splatting>());
	}

	[Fact]
	public void A_new_lambda_the_component_adds_whenever_its_parameters_are_set_is_not_the_parents()
	{
		AssertUnseen(Pass(Render<Splatting>(AddLambda)));
		AssertUnseen(Pass(Render<Ignoring>(AddLambda)));

		static void AddLambda(Wrapper wrapper) => With((AttributeDictionary)wrapper.Attributes!, "onclick", () => wrapper.Count);
	}

	[Fact]
	public async Task A_change_in_something_else_is_still_necessary()
	{
		var render = await RenderAfterAsync(Render<Splatting>(), c => (c.Count, c.Attributes) = (1, null));

		Assert.Equal((Necessary, "Count"), (render.Verdict, Assert.Single(render.StateChanges).Name));
		Assert.Equal(["Attributes"], render.UnobservedFields);
	}

	[Fact]
	public async Task A_render_tells_unseen_attributes_from_other_unseen_members()
	{
		var cut = Render<WithAList>();

		var unseen = await RenderAfterAsync(cut, c => c.Attributes = null);
		Assert.Equal(["Items", "Attributes"], unseen.UnobservedFields);
		Assert.Equal("Attributes", unseen.UnseenCapturedAttributes);

		var seen = await RenderAfterAsync(cut, _ => { });
		Assert.Equal(["Items"], seen.UnobservedFields);
		Assert.Null(seen.UnseenCapturedAttributes);
	}

	[Fact]
	public async Task A_property_that_captures_nothing_is_not_captured_attributes_whatever_its_name()
	{
		var render = await RenderAfterAsync(_bunit.Render<CapturesNothing>(), _ => { });

		Assert.Equal(["Attributes"], render.UnobservedFields);
		Assert.Null(render.UnseenCapturedAttributes);
	}

	[Fact]
	public async Task Any_attributes_are_unseen_when_parameters_are_not_compared()
	{
		_tracking.Options = _withoutParameters;
		var cut = Render<Splatting>();

		AssertUnseen(await RenderAfterAsync(cut, _ => { }));
		AssertUnseen(await RenderAfterAsync(cut, c => c.Attributes = null));
		Assert.Equal(Avoidable, (await RenderAfterAsync(cut, _ => { })).Verdict);
	}

	[Theory]
	[InlineData(false, true, "a")]
	[InlineData(false, true, "b")]
	[InlineData(true, false, "a")]
	[InlineData(true, false, "b")]
	[InlineData(true, true, "a")]
	[InlineData(true, true, "b")]
	public async Task What_the_parent_passed_under_other_settings_is_not_compared(bool isOn, bool comparesParameters, string next)
	{
		var cut = Render<Splatting>();
		_tracking.Options = TestTrackingOptions.Default with { Enabled = isOn, TrackParameterChanges = comparesParameters };
		Pass(cut, "b");
		_tracking.Options = TestTrackingOptions.Default;
		Assert.Equal(FirstRender, (await RenderAfterAsync(cut, _ => { })).Verdict);

		var render = Pass(cut, next);

		Assert.Equal((Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal(Avoidable, Pass(cut, next).Verdict);
	}

	/// <summary>What a component can do the same way each time. None of it changes what it shows.</summary>
	[Theory]
	[InlineData("nothing")]
	[InlineData("adds a class")]
	[InlineData("merges a class")]
	public async Task Attributes_the_component_handles_the_same_way_every_time_keep_their_verdicts(string way)
	{
		var handlers = new List<int>();
		var cut = _bunit.Render<Splatting>(PassAll);

		cut.Render(PassAll);
		AssertAvoidable(_tracking.LastFor<Splatting>(), RenderReason.ParametersUnchanged);
		AssertAvoidable(await RenderAfterAsync(cut, _ => { }), RenderReason.NoTrackedStateChanged);
		await cut.Find("button").ClickAsync(new());
		AssertAvoidable(_tracking.LastFor<Splatting>(), RenderReason.NoTrackedStateChanged);
		cut.Render(PassAll);
		AssertAvoidable(_tracking.LastFor<Splatting>(), RenderReason.ParametersUnchanged);

		void PassAll(ComponentParameterCollectionBuilder<Splatting> parameters) =>
			parameters
				.Add(
					c => c.WhenSet,
					way switch
					{
						"adds a class" => AddClass,
						"merges a class" => MergeClass,
						_ => null,
					}
				)
				.AddUnmatched("class", "a")
				.AddUnmatched("data-size", new Size(1))
				.AddUnmatched("onfocus", EventCallback.Factory.Create(handlers, handlers.Clear));
	}

	[Fact]
	public async Task Attributes_filled_in_when_there_are_none_keep_their_verdicts()
	{
		var cut = _bunit.Render<Splatting>(p => p.Add(c => c.WhenSet, c => c.Attributes ??= new AttributeDictionary()));

		cut.Render();
		AssertAvoidable(_tracking.LastFor<Splatting>(), RenderReason.ParametersUnchanged);
		AssertAvoidable(await RenderAfterAsync(cut, _ => { }), RenderReason.NoTrackedStateChanged);
	}

	[Fact]
	public async Task The_parent_catching_up_with_what_the_component_shows_is_the_parents_change()
	{
		var cut = Render<Splatting>();
		await RenderAfterAsync(cut, c => With((AttributeDictionary)c.Attributes!, "title", "b"));

		AssertTheParentsChange(Pass(cut, "b"));
	}

	[Fact]
	public void What_the_parent_changes_is_necessary_whatever_the_component_makes_of_it()
	{
		var render = Pass(Render<Splatting>(TurnTitleIntoClass), "b");
		AssertTheParentsChange(render);
		Assert.Empty(render.UnobservedFields);
		AssertTheParentsChange(Pass(Render<Ignoring>(TurnTitleIntoClass), "b"));
		AssertTheParentsChange(Pass(Render<Splatting>(WrapTitle), "b"));
		AssertTheParentsChange(Pass(Render<KeepsItsOwn>(), "b"));
		AssertTheParentsChange(Pass(Render<KeepsItsOwnOverAParameter>(), "b"));

		static void TurnTitleIntoClass(Wrapper wrapper) =>
			wrapper.Attributes = new AttributeDictionary { ["class"] = $"btn-{((AttributeDictionary)wrapper.Attributes!)["title"]}" };

		static void WrapTitle(Wrapper wrapper)
		{
			var passed = ((AttributeDictionary)wrapper.Attributes!)["title"];
			With((AttributeDictionary)wrapper.Attributes, "title", () => passed);
		}
	}

	private static void AddClass(Wrapper wrapper) => With((AttributeDictionary)wrapper.Attributes!, "class", "card");

	private static void MergeClass(Wrapper wrapper) =>
		wrapper.Attributes = new AttributeDictionary((AttributeDictionary)wrapper.Attributes!)
		{
			["class"] = $"card {((AttributeDictionary)wrapper.Attributes!)["class"]}",
		};

	private static void AssertAvoidable(RenderEvent render, RenderReason reason)
	{
		Assert.Equal((Avoidable, reason), (render.Verdict, render.Reason));
		Assert.Null(render.UnseenCapturedAttributes);
	}

	private static void AssertTheParentsChange(RenderEvent render)
	{
		Assert.Equal(Necessary, render.Verdict);
		Assert.Equal("Attributes", Assert.Single(render.Triggers.Parameters, p => p.Kind == ParameterChangeKind.Changed).Name);
		Assert.Empty(render.StateChanges);
	}

	private static AttributeDictionary With(AttributeDictionary attributes, string name, object value)
	{
		attributes[name] = value;
		return attributes;
	}

	private static void AssertUnseen(RenderEvent render)
	{
		Assert.Equal((Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Attributes"], render.UnobservedFields);
		Assert.Equal("Attributes", render.UnseenCapturedAttributes);
		Assert.Empty(render.StateChanges);
		Assert.All(render.Triggers.Parameters, p => Assert.Equal(ParameterChangeKind.Unchanged, p.Kind));
	}

	private IRenderedComponent<T> Render<T>(Action<Wrapper>? whenSet = null)
		where T : Wrapper => _bunit.Render<T>(p => p.Add(c => c.WhenSet, whenSet).AddUnmatched("title", "a").AddUnmatched("lang", "en"));

	private RenderEvent Pass<T>(IRenderedComponent<T> cut, string title = "a")
		where T : Wrapper
	{
		cut.Render(p => p.AddUnmatched("title", title).AddUnmatched("lang", "en"));
		return _tracking.LastFor<T>();
	}

	private async Task<RenderEvent> RenderAfterAsync<T>(IRenderedComponent<T> cut, Action<T> change)
		where T : Wrapper
	{
		await cut.InvokeAsync(() =>
		{
			change(cut.Instance);
			cut.Instance.Redraw();
		});
		return _tracking.LastFor<T>();
	}

	private sealed class Themed(AttributeDictionary attributes) : AttributeDictionary(attributes)
	{
		public string Theme { get; set; } = "light";
	}

	private sealed class Broken : IReadOnlyCollection<AttributePair>
	{
		public int Count => 1;

		public IEnumerator<AttributePair> GetEnumerator() => throw new InvalidOperationException("It can't be copied.");

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	private sealed record Size(int Width);

	private abstract class Wrapper : TrackedComponentBase
	{
		[Parameter]
		public Action<Wrapper>? WhenSet { get; set; }

		public abstract IEnumerable<AttributePair>? Attributes { get; set; }

		public int Count { get; set; }

		public void Redraw() => StateHasChanged();

		protected override void OnParametersSet() => WhenSet?.Invoke(this);

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => { }));
			builder.CloseElement();
		}
	}

	private class Splatting : Wrapper
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public override IEnumerable<AttributePair>? Attributes { get; set; }
	}

	private sealed class WithAList : Splatting
	{
		public List<int> Items { get; set; } = [];
	}

	private sealed class CapturesNothing : NotAParameter;

	private sealed class Ignoring : Wrapper
	{
		[Parameter(CaptureUnmatchedValues = true), IgnoreState]
		public override IEnumerable<AttributePair>? Attributes { get; set; }
	}

#pragma warning disable BL0007 // Parameters that don't keep what they're passed are what these test.
	private abstract class NotAParameter : Wrapper
	{
		public override IEnumerable<AttributePair>? Attributes { get; set; }
	}

	private sealed class KeepsItsOwn : NotAParameter
	{
		[Parameter(CaptureUnmatchedValues = true), IgnoreState]
		public override IEnumerable<AttributePair>? Attributes
		{
			get => [];
			set { }
		}
	}

	private sealed class KeepsItsOwnOverAParameter : Splatting
	{
		[Parameter(CaptureUnmatchedValues = true), IgnoreState]
		public override IEnumerable<AttributePair>? Attributes
		{
			get => [];
			set { }
		}
	}
#pragma warning restore BL0007
}
