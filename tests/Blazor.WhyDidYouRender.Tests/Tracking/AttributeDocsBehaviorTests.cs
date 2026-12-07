using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// What docs/configuration.md, docs/getting-started.md and the XML docs say the settings and attributes do to a render's
/// verdict. If one of these has to change, change the sentence it's about too.
/// </summary>
public class AttributeDocsBehaviorTests
{
	[Theory]
	[InlineData(false, null)]
	[InlineData(true, nameof(AsksForStateTracking))]
	public async Task StateTrackingOptions_cannot_turn_on_what_the_app_turned_off(bool enableStateTracking, string? excluded)
	{
		var config = new WhyDidYouRenderConfig { EnableStateTracking = enableStateTracking };
		if (excluded is not null)
			config.ExcludeFromStateTracking = [excluded];

		var (render, _) = await RenderAgain<AsksForStateTracking>(config, component => component.Count++);

		Assert.Empty(render.StateChanges);
		AssertCannotSeeInside(render, "Count");
	}

	[Fact]
	public async Task An_ignored_parameter_the_component_sets_itself_does_not_count_as_a_change()
	{
		var (render, markup) = await RenderAgain<IgnoresItsParameters>(new(), component => component.Token = "new");

		Assert.Equal("new", markup);
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
	}

	[Fact]
	public void What_the_parent_passes_to_an_ignored_parameter_is_still_compared_and_printed()
	{
		List<string> items = ["a"];
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<IgnoresItsParameters>(p => p.Add(c => c.Token, "old"));

		cut.Render(p => p.Add(c => c.Token, "new"));
		AssertRow(RenderVerdict.Necessary, "Token", "\"old\"", "\"new\"", null);

		cut.Render(p => p.Add(c => c.Token, "new"));
		AssertRow(RenderVerdict.Avoidable, "Token", "\"new\"", "\"new\"", "unchanged");

		cut.Render(p => p.Add(c => c.Items, items));
		cut.Render(p => p.Add(c => c.Items, items));
		AssertRow(RenderVerdict.Undetermined, "Items", "(List<String>)", "(List<String>)", "can't compare");

		void AssertRow(RenderVerdict verdict, string name, string previous, string current, string? note)
		{
			var render = tracking.LastFor<IgnoresItsParameters>();
			Assert.Equal(verdict, render.Verdict);
			var rows = RenderEventFormatter.Format(render, tracking.Options).Changes;
			Assert.Contains(new ChangeView("parameter", name, previous, current, note), rows);
		}
	}

	[Fact]
	public async Task A_list_changed_in_place_is_cannot_tell_unless_its_parameter_is_ignored()
	{
		var (ignored, markup) = await RenderAgain<IgnoresItsParameters>(new(), component => component.Items.Add("b"));
		var (unmarked, _) = await RenderAgain<HasAMutableParameter>(new(), component => component.Items.Add("b"));

		Assert.Equal("b", markup);
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (ignored.Verdict, ignored.Reason));
		AssertCannotSeeInside(unmarked, "Items");
	}

	[Fact]
	public async Task Structs_and_tuples_are_compared_by_value_and_other_objects_by_reference()
	{
		var (render, _) = await RenderAgain<HoldsValues>(
			new(),
			c => (c.Struct, c.Tuple, c.TupleByReference, c.Record) = (new(1), (1, "a"), (1, "a"), new("Oslo"))
		);

		Assert.Equal(["Record"], render.StateChanges.Select(change => change.Name));
	}

	[Fact]
	public async Task With_detection_off_that_is_the_reason_even_if_there_is_another()
	{
		var (render, _) = await RenderAgain<HasAMutableParameter>(new() { DetectAvoidableRenders = false }, _ => { });

		Assert.Equal((RenderVerdict.Undetermined, RenderReason.DetectionDisabled), (render.Verdict, render.Reason));
		Assert.Equal(["Items"], render.UnobservedFields);
	}

	[Fact]
	public void With_parameter_tracking_off_a_parents_render_that_shows_a_changed_field_is_still_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackParameterChanges = false });
		using var _ = bunit;
		var cut = bunit.Render<AsksForStateTracking>();

		cut.Instance.Count++;
		cut.Render();

		var render = tracking.LastFor<AsksForStateTracking>();
		Assert.True(render.Triggers.ParametersSet);
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
	}

	[Theory]
	[InlineData(true, "_classes")]
	[InlineData(false, "_classes, _density")]
	public void A_librarys_own_fields_make_a_render_cannot_tell_compared_or_not(bool areCompared, string unobserved)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackInheritedFields = areCompared });
		using var _ = bunit;

		bunit.Render<HostedGrid>().Render();

		AssertCannotSeeInside(tracking.LastFor<HostedGrid>(), unobserved.Split(", "));
	}

	/// <summary>Renders a component, changes it, has it ask for another render, and returns that one and what it shows.</summary>
	private static async Task<(RenderEvent Render, string Markup)> RenderAgain<TComponent>(
		WhyDidYouRenderConfig config,
		Action<TComponent> change
	)
		where TComponent : Refreshable
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TrackingOptions.From(config, isBrowser: false));
		using var _ = bunit;
		var cut = bunit.Render<TComponent>();

		await cut.InvokeAsync(() =>
		{
			change(cut.Instance);
			cut.Instance.Refresh();
		});

		Assert.Equal(2, tracking.EventsFor<TComponent>().Count);
		Assert.Empty(tracking.Failures);
		return (tracking.LastFor<TComponent>(), cut.Markup);
	}

	private static void AssertCannotSeeInside(RenderEvent render, params string[] fields)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(fields, render.UnobservedFields);
	}

	private abstract class Refreshable : TrackedComponentBase
	{
		public void Refresh() => StateHasChanged();
	}

	[StateTrackingOptions(EnableStateTracking = true)]
	private sealed class AsksForStateTracking : Refreshable
	{
		public int Count { get; set; }
	}

	private sealed class IgnoresItsParameters : Refreshable
	{
		[Parameter, IgnoreState]
		public string? Token { get; set; }

		[Parameter, IgnoreState]
		public List<string> Items { get; set; } = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Token + string.Concat(Items));
	}

	private sealed class HasAMutableParameter : Refreshable
	{
		[Parameter]
		public List<string> Items { get; set; } = [];
	}

	/// <summary>Stands in for a component library's base class, whose fields nobody else can mark.</summary>
	private abstract class LibraryComponentBase : ComponentBase
	{
		private readonly List<string> _classes = ["grid"];
		private int _density = 1;

		protected override void OnInitialized() => _classes.Add($"density-{_density++}");
	}

	private sealed class HostedGrid : LibraryComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedGrid() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}
	}

	private readonly struct Size(int width)
	{
		public int Width { get; } = width;
	}

	private sealed record Address(string City);

	private sealed class HoldsValues : Refreshable
	{
		public Size Struct { get; set; } = new(1);

		public (int, string) Tuple { get; set; } = (1, "a");

		[TrackState(MaxComparisonDepth = 0)]
		public (int, string) TupleByReference { get; set; } = (1, "a");

		public Address Record { get; set; } = new("Oslo");
	}
}
