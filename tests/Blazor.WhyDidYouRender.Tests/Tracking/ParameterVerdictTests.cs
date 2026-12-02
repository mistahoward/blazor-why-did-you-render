using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Renders driven by a parent passing parameters, and the verdict each one gets.</summary>
public class ParameterVerdictTests
{
	[Fact]
	public void The_first_render_is_the_baseline()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		var render = Assert.Single(tracking.EventsFor<SettingsChild>());
		Assert.Equal(RenderVerdict.FirstRender, render.Verdict);
		Assert.Equal(1, render.RenderNumber);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void A_new_but_equal_record_is_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		cut.Render(p => p.Add(c => c.Settings, new Settings(1)));

		var render = tracking.LastFor<SettingsChild>();
		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		Assert.Equal(RenderReason.ParametersUnchanged, render.Reason);
		Assert.Equal(ParameterChangeKind.EqualValue, Assert.Single(render.Triggers.Parameters).Kind);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void A_changed_value_is_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		cut.Render(p => p.Add(c => c.Settings, new Settings(2)));

		var render = tracking.LastFor<SettingsChild>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		var change = Assert.Single(render.Triggers.Parameters);
		Assert.Equal((ParameterChangeKind.Changed, new Settings(1), new Settings(2)), (change.Kind, change.Previous, change.Current));
	}

	[Fact]
	public void The_same_mutable_instance_cannot_be_compared()
	{
		// The parent may have changed it in place; neither Blazor nor the tracker can tell.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var shared = new MutableSettings();
		var cut = bunit.Render<MutableChild>(p => p.Add(c => c.Settings, shared));

		shared.Level = 5;
		cut.Render(p => p.Add(c => c.Settings, shared));

		var render = tracking.LastFor<MutableChild>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.ParameterCannotBeCompared, render.Reason);
		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void The_same_immutable_instance_is_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var settings = new Settings(1);
		var cut = bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, settings));

		cut.Render(p => p.Add(c => c.Settings, settings));

		var render = tracking.LastFor<SettingsChild>();
		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		Assert.Equal(ParameterChangeKind.Unchanged, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void A_new_RenderFragment_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<FragmentChild>(p => p.Add(c => c.ChildContent, "a"));

		cut.Render(p => p.Add(c => c.ChildContent, "a"));

		var render = tracking.LastFor<FragmentChild>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void The_same_event_handler_is_unchanged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var handler = new Handlers();
		var cut = bunit.Render<CallbackChild>(p => p.Add(c => c.OnSave, handler.Save));

		cut.Render(p => p.Add(c => c.OnSave, handler.Save));

		var render = tracking.LastFor<CallbackChild>();
		Assert.Equal(ParameterChangeKind.Unchanged, Assert.Single(render.Triggers.Parameters).Kind);
		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
	}

	[Fact]
	public void A_new_lambda_handler_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var saved = 0;
		var cut = bunit.Render<CallbackChild>(p => p.Add(c => c.OnSave, () => saved++));

		cut.Render(p => p.Add(c => c.OnSave, () => saved += 2));

		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(tracking.LastFor<CallbackChild>().Triggers.Parameters).Kind);
	}

	[Fact]
	public void A_cascading_value_change_is_necessary_and_marked_cascading()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		RenderFragment content = builder =>
		{
			builder.OpenComponent<CascadeChild>(0);
			builder.CloseComponent();
		};
		var cut = bunit.Render<CascadingValue<string>>(p => p.Add(c => c.Value, "light").Add(c => c.ChildContent, content));

		cut.Render(p => p.Add(c => c.Value, "dark").Add(c => c.ChildContent, content));

		var render = tracking.LastFor<CascadeChild>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		var change = Assert.Single(render.Triggers.Parameters);
		Assert.True(change.IsCascading);
		Assert.Equal(("light", "dark"), (change.Previous, change.Current));
	}

	[Fact]
	public void Unmatched_attributes_are_compared_by_content()
	{
		// Blazor builds a new dictionary every time, so comparing the dictionary itself would always say "changed".
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "a"));

		cut.Render(p => p.AddUnmatched("class", "a"));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<SplattingChild>().Verdict);

		cut.Render(p => p.AddUnmatched("class", "b"));
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<SplattingChild>().Verdict);
	}

	[Fact]
	public void Collection_tracked_parameters_see_changes_made_in_place()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string> { "a" };
		var cut = bunit.Render<ListChild>(p => p.Add(c => c.Items, items));

		cut.Render(p => p.Add(c => c.Items, items));
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<ListChild>().Verdict);

		items.Add("b");
		cut.Render(p => p.Add(c => c.Items, items));
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<ListChild>().Verdict);
	}

	[Fact]
	public void With_parameter_tracking_off_a_render_parameters_asked_for_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(new TrackingOptions { TrackParameterChanges = false });
		using var _ = bunit;
		var cut = bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		cut.Render(p => p.Add(c => c.Settings, new Settings(2)));

		var render = tracking.LastFor<SettingsChild>();
		Assert.True(render.Triggers.ParametersSet);
		Assert.Empty(render.Triggers.Parameters);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParametersNotTracked), (render.Verdict, render.Reason));
	}

	internal sealed record Settings(int Level);

	internal sealed class MutableSettings
	{
		public int Level { get; set; }
	}

	private sealed class Handlers
	{
		public int Saves { get; private set; }

		public void Save() => Saves++;
	}

	private sealed class SettingsChild : TrackedComponentBase
	{
		[Parameter]
		public Settings Settings { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Settings.Level);
	}

	private sealed class MutableChild : TrackedComponentBase
	{
		[Parameter]
		public MutableSettings Settings { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Settings.Level);
	}

	private sealed class FragmentChild : TrackedComponentBase
	{
		[Parameter]
		public RenderFragment? ChildContent { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, ChildContent);
	}

	private sealed class CallbackChild : TrackedComponentBase
	{
		[Parameter]
		public EventCallback OnSave { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "child");
	}

	private sealed class CascadeChild : TrackedComponentBase
	{
		[CascadingParameter]
		public string? Theme { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Theme);
	}

	private sealed class SplattingChild : TrackedComponentBase
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "div");
			builder.AddMultipleAttributes(1, Attributes);
			builder.CloseElement();
		}
	}

	private sealed class ListChild : TrackedComponentBase
	{
		[Parameter]
		[Blazor.WhyDidYouRender.Attributes.TrackState(TrackCollectionContents = true)]
		public List<string> Items { get; set; } = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Items.Count);
	}
}
