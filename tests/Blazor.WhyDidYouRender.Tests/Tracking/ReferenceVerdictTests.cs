using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Implementation;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary><c>@ref</c> targets and JavaScript references, which are set once there's a first render to refer to.</summary>
public class ReferenceVerdictTests
{
	[Fact]
	public void An_element_reference_is_cannot_tell_each_time_Blazor_sets_it_and_judged_after_that()
	{
		using var page = new Page<WithElement>();

		AssertOnlyTheNextRenderIsCannotTell();

		var first = page.Component.Input.Id;
		page.Component.Key++;
		AssertChanged(nameof(WithElement.Key), page.Refresh());
		Assert.NotEqual(first, page.Component.Input.Id);
		AssertOnlyTheNextRenderIsCannotTell();

		void AssertOnlyTheNextRenderIsCannotTell()
		{
			Assert.NotNull(page.Component.Input.Id);
			AssertCannotSee(nameof(WithElement.Input), page.Refresh());
			Assert.Equal(RenderVerdict.Avoidable, page.Refresh().Verdict);
		}
	}

	[Fact]
	public void The_render_that_passes_an_element_reference_to_a_child_is_not_avoidable()
	{
		// <button @ref="_button" /> <Popover Anchor="_button" />, rendered again because the first had no element to pass.
		using var page = new Page<WithElement>();
		Assert.Null(page.Child<Receiver<ElementReference>>().Value.Id);

		AssertCannotSee(nameof(WithElement.Input), page.Refresh());

		Assert.Equal(page.Component.Input.Id, page.Child<Receiver<ElementReference>>().Value.Id);
	}

	[Fact]
	public void A_TrackState_reference_is_compared_like_any_other_value()
	{
		using var page = new Page<WithTrackedReferences>();

		page.Component.Input = new ElementReference("input");
		AssertChanged(nameof(WithTrackedReferences.Input), page.Refresh());

		page.Component.Module = new FakeModule();
		AssertChanged(nameof(WithTrackedReferences.Module), page.Refresh());

		Assert.Equal(RenderVerdict.Avoidable, page.Refresh().Verdict);
	}

	[Fact]
	public void An_asynchronous_JavaScript_object_is_cannot_tell_when_it_arrives_and_judged_after_that()
	{
		// In WebAssembly the object is in-process, but a component can't call it while rendering through this interface.
		using var page = new Page<Holder<IJSObjectReference>>();

		// disabled="@(_module is null)" shows whether it's there, so this render can be a needed one.
		page.Component.Held = new FakeModule();
		AssertCannotSee("Held", page.Refresh());

		Assert.Equal(RenderVerdict.Avoidable, page.Refresh().Verdict);
	}

	[Fact]
	public void An_in_process_JavaScript_object_is_no_change_when_it_arrives_but_never_avoidable_either()
	{
		// The component can show @_module.Invoke<int>("getWidth").
		AssertNeverAvoidable<IJSInProcessObjectReference>(new FakeModule());
		AssertNeverAvoidable<JSInProcessObjectReference>(new FakeModule());

		// And @_map.Zoom, off a class of the app's own.
		AssertNeverAvoidable(new Map());
	}

	[Fact]
	public void A_components_own_DotNetObjectReference_is_judged_like_a_JavaScript_object()
	{
		using var page = new Page<CalledFromJavaScript>();
		page.Component.Self = DotNetObjectReference.Create(page.Component);

		AssertCannotSee(nameof(CalledFromJavaScript.Self), page.Refresh());
		Assert.Equal(RenderVerdict.Avoidable, page.Refresh().Verdict);

		// Value throws from now on.
		page.Component.Self.Dispose();
		AssertCannotSee(nameof(CalledFromJavaScript.Self), page.Refresh());
	}

	[Fact]
	public void A_DotNetObjectReference_to_anything_else_is_never_avoidable()
	{
		// The component can show what it finds in Value, which can be another component of its own type.
		AssertNeverAvoidable(DotNetObjectReference.Create(new List<int>()));

		using var page = new Page<CalledFromJavaScript>();
		page.Component.Self = DotNetObjectReference.Create(new CalledFromJavaScript());
		AssertCannotSee(nameof(CalledFromJavaScript.Self), page.Refresh());
		AssertCannotSee(nameof(CalledFromJavaScript.Self), page.Refresh());
	}

	[Fact]
	public void A_component_reference_is_no_change_when_it_is_first_set_but_never_avoidable_either()
	{
		// The component can show what it reads off the child.
		using var page = new Page<WithChild>();

		Assert.NotNull(page.Component.Child);
		AssertCannotSee(nameof(WithChild.Child), page.Refresh());
		page.Component.Child.Count++;
		AssertCannotSee(nameof(WithChild.Child), page.Refresh());

		// Another child, as a tab control picks its active tab.
		page.Component.Child = new Counter();
		AssertChanged(nameof(WithChild.Child), page.Refresh());
	}

	[Fact]
	public void The_same_element_or_JavaScript_object_passed_again_is_unchanged()
	{
		var unchanged = (ParameterChangeKind.Unchanged, RenderVerdict.Avoidable);
		var module = new FakeModule();

		Assert.Equal(unchanged, Pass(new ElementReference("anchor"), new ElementReference("anchor")));
		Assert.Equal(unchanged, Pass<IJSObjectReference>(module, module));
	}

	[Fact]
	public void An_in_process_JavaScript_object_passed_again_cannot_be_compared_even_inside_another_value()
	{
		var chart = new Chart(new FakeModule());
		Assert.Equal((ParameterChangeKind.CannotCompare, RenderVerdict.Undetermined), Pass(chart.Module, chart.Module));
		Assert.Equal((ParameterChangeKind.CannotCompare, RenderVerdict.Undetermined), Pass(chart, chart));
		Assert.False(ValueComparer.CollectionCopyShowsEveryChange(typeof(List<IJSInProcessObjectReference>)));
	}

	[Fact]
	public void A_DotNetObjectReference_parameter_of_the_components_own_type_is_never_avoidable()
	{
		using var page = new Page<TreeNode>();
		page.Component.Parent = DotNetObjectReference.Create(page.Component);
		page.Refresh();
		AssertCannotSee(nameof(TreeNode.Parent), page.Refresh());
	}

	private static void AssertNeverAvoidable<T>(T reference)
		where T : class
	{
		using var page = new Page<Holder<T>>();
		page.Component.Held = reference;

		AssertCannotSee("Held", page.Refresh());
		AssertCannotSee("Held", page.Refresh());
	}

	private static (ParameterChangeKind Kind, RenderVerdict Verdict) Pass<T>(T first, T second)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Receiver<T>>(p => p.Add(c => c.Value, first));

		cut.Render(p => p.Add(c => c.Value, second));

		var render = tracking.LastFor<Receiver<T>>();
		return (Assert.Single(render.Triggers.Parameters).Kind, render.Verdict);
	}

	private static void AssertCannotSee(string name, RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal([name], render.UnobservedFields);
		Assert.Empty(render.StateChanges);
	}

	private static void AssertChanged(string name, RenderEvent render)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(name, Assert.Single(render.StateChanges).Name);
	}

	/// <summary>A component after its first render.</summary>
	private sealed class Page<TComponent> : IDisposable
		where TComponent : Refreshable
	{
		private readonly BunitContext _bunit;
		private readonly RecordingTrackingContext _tracking;
		private readonly IRenderedComponent<TComponent> _cut;

		public Page()
		{
			(_bunit, _tracking) = RecordingTrackingContext.Create();
			_cut = _bunit.Render<TComponent>();
		}

		public TComponent Component => _cut.Instance;

		public TChild Child<TChild>()
			where TChild : IComponent => _cut.FindComponent<TChild>().Instance;

		public RenderEvent Refresh()
		{
			var rendersBefore = _tracking.EventsFor<TComponent>().Count;
			// Waited for, not awaited, so its many callers can use the result inline. An exception in there still fails the test.
			_cut.InvokeAsync(_cut.Instance.Refresh).GetAwaiter().GetResult();
			Assert.Equal(rendersBefore + 1, _tracking.EventsFor<TComponent>().Count);
			Assert.Empty(_tracking.Failures);
			return _tracking.LastFor<TComponent>();
		}

		public void Dispose() => _bunit.Dispose();
	}

	private abstract class Refreshable : TrackedComponentBase
	{
		public void Refresh() => StateHasChanged();
	}

	private sealed class WithElement : Refreshable
	{
		public ElementReference Input { get; set; }

		public int Key { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "input");
			builder.SetKey(Key);
			builder.AddElementReferenceCapture(1, element => Input = element);
			builder.CloseElement();
			builder.OpenComponent<Receiver<ElementReference>>(2);
			builder.AddComponentParameter(3, nameof(Receiver<ElementReference>.Value), Input);
			builder.CloseComponent();
		}
	}

	private sealed class WithTrackedReferences : Refreshable
	{
		[TrackState]
		public ElementReference Input { get; set; }

		[TrackState]
		public IJSObjectReference? Module { get; set; }
	}

	private sealed class CalledFromJavaScript : Refreshable
	{
		public DotNetObjectReference<CalledFromJavaScript>? Self { get; set; }
	}

	private sealed record Chart(IJSInProcessObjectReference Module);

	private sealed class TreeNode : Refreshable
	{
		[Parameter]
		public DotNetObjectReference<TreeNode>? Parent { get; set; }
	}

	private sealed class Holder<T> : Refreshable
		where T : class
	{
		public T? Held { get; set; }
	}

	private sealed class WithChild : Refreshable
	{
		public Counter? Child { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<Counter>(0);
			builder.AddComponentReferenceCapture(1, child => Child = (Counter)child);
			builder.CloseComponent();
			builder.AddContent(2, Child?.Count);
		}
	}

	private sealed class Counter : ComponentBase
	{
		public int Count { get; set; }
	}

	private sealed class Receiver<T> : TrackedComponentBase
	{
		[Parameter]
		public T? Value { get; set; }
	}

	private sealed class Map() : JSObjectReference(null!, 1)
	{
		public int Zoom { get; set; }
	}

	private sealed class FakeModule() : JSInProcessObjectReference(null!, 1);
}
