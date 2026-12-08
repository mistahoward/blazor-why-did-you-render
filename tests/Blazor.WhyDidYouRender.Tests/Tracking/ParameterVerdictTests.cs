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
		var parent = new HandlerReceiver();
		var saved = new List<int>();
		var cut = bunit.Render<CallbackChild>(p => p.Add(c => c.OnSave, SaveItem(1)));

		cut.Render(p => p.Add(c => c.OnSave, SaveItem(1)));

		AssertCannotBeCompared(tracking.LastFor<CallbackChild>());

		// As Razor passes OnSave="() => Save(item)" from a loop: the same code every time, around a new capture of the item.
		EventCallback SaveItem(int item) => EventCallback.Factory.Create(parent, () => saved.Add(item));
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
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackParameterChanges = false });
		using var _ = bunit;
		var cut = bunit.Render<SettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		cut.Render(p => p.Add(c => c.Settings, new Settings(2)));

		var render = tracking.LastFor<SettingsChild>();
		Assert.True(render.Triggers.ParametersSet);
		Assert.Empty(render.Triggers.Parameters);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParametersNotTracked), (render.Verdict, render.Reason));
	}

	[Fact]
	public void An_event_that_changes_nothing_in_a_component_with_immutable_parameters_is_avoidable()
	{
		// The parameters are watched between renders, so the component can't have changed one unseen.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LabelOnly>(p => p.Add(c => c.Label, "Name"));

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<LabelOnly>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
		Assert.Empty(render.UnobservedFields);
	}

	[Fact]
	public void A_mutable_parameter_the_component_changes_in_place_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var settings = new MutableSettings();
		var cut = bunit.Render<Editor>(p => p.Add(c => c.Label, "Name").Add(c => c.Settings, settings));

		cut.Find("#raise").Click();

		Assert.Equal(1, settings.Level);
		var render = tracking.LastFor<Editor>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Settings"], render.UnobservedFields);
	}

	[Fact]
	public void A_parameter_the_component_assigns_itself_is_a_change_even_when_the_parent_passes_it_back()
	{
		// Two-way binding: the child sets Value, tells the parent, and the parent passes the same value back.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<BindingParent>();

		cut.Find("#type").Click();

		var render = tracking.LastFor<TextBox>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		var change = Assert.Single(render.StateChanges);
		Assert.Equal(("Value", (object)"a", (object)"b", true), (change.Name, change.Previous, change.Current, change.IsParameter));
		Assert.Equal(ParameterChangeKind.Unchanged, Assert.Single(render.Triggers.Parameters, p => p.Name == "Value").Kind);

		cut.Find("#nothing").Click();

		var next = tracking.LastFor<TextBox>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (next.Verdict, next.Reason));
		Assert.Empty(next.StateChanges);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void A_value_the_parent_changes_is_reported_once_as_a_parameter_change()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<LabelOnly>(p => p.Add(c => c.Label, "Name"));

		cut.Render(p => p.Add(c => c.Label, "Title"));

		var render = tracking.LastFor<LabelOnly>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
		Assert.Empty(render.StateChanges);
	}

	[Fact]
	public void With_parameter_tracking_off_an_event_in_a_component_with_parameters_is_never_called_avoidable()
	{
		// Nothing watches the parameters, so one the component assigned itself would go unseen.
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackParameterChanges = false });
		using var _ = bunit;
		var cut = bunit.Render<LabelOnly>(p => p.Add(c => c.Label, "Name"));

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<LabelOnly>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Label"], render.UnobservedFields);
	}

	[Fact]
	public void A_collection_tracked_parameter_of_mutable_items_cannot_be_compared()
	{
		// The parent changed an item in place; the copy holds the same item, so it looks unchanged.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<MutableSettings> { new() };
		var cut = bunit.Render<SettingsListChild>(p => p.Add(c => c.Items, items));

		items[0].Level = 5;
		cut.Render(p => p.Add(c => c.Items, items));

		var render = tracking.LastFor<SettingsListChild>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void A_new_equal_record_holding_a_list_the_parent_changed_cannot_be_compared()
	{
		// Record equality compares the list by reference, and it's the same list, so the new Page equals the old one.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string> { "a" };
		var cut = bunit.Render<PageChild>(p => p.Add(c => c.Page, new Page(items, 1)));

		items.Add("b");
		cut.Render(p => p.Add(c => c.Page, new Page(items, 1)));

		AssertCannotBeCompared(tracking.LastFor<PageChild>());
	}

	[Fact]
	public void A_new_entity_equal_by_id_whose_other_members_can_change_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<EntityChild>(p => p.Add(c => c.Entity, new Entity { Id = 1, Name = "Ada" }));

		cut.Render(p => p.Add(c => c.Entity, new Entity { Id = 1, Name = "Grace" }));

		AssertCannotBeCompared(tracking.LastFor<EntityChild>());
	}

	[Fact]
	public void An_equal_tuple_holding_a_list_the_parent_changed_cannot_be_compared()
	{
		// A tuple is a value type, but it holds the list by reference.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string> { "a" };
		var cut = bunit.Render<TupleChild>(p => p.Add(c => c.Data, (items, 1)));

		items.Add("b");
		cut.Render(p => p.Add(c => c.Data, (items, 1)));

		AssertCannotBeCompared(tracking.LastFor<TupleChild>());
	}

	[Fact]
	public void An_equal_tuple_holding_a_list_cannot_be_compared_in_reference_mode_either()
	{
		// MaxComparisonDepth = 0 still compares value types by value, and that can't see inside the list.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string> { "a" };
		var cut = bunit.Render<ReferenceTupleChild>(p => p.Add(c => c.Data, (items, 1)));

		items.Add("b");
		cut.Render(p => p.Add(c => c.Data, (items, 1)));

		AssertCannotBeCompared(tracking.LastFor<ReferenceTupleChild>());
	}

	[Fact]
	public void An_equal_tuple_of_simple_values_is_unchanged_and_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SimpleTupleChild>(p => p.Add(c => c.Data, ("a", 1)));

		cut.Render(p => p.Add(c => c.Data, ("a", 1)));

		var render = tracking.LastFor<SimpleTupleChild>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));
		Assert.Equal(ParameterChangeKind.Unchanged, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void An_unmatched_attribute_holding_the_same_mutable_object_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string> { "a" };
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "x").AddUnmatched("data-items", items));

		items.Add("b");
		cut.Render(p => p.AddUnmatched("class", "x").AddUnmatched("data-items", items));

		AssertCannotBeCompared(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void An_unmatched_attribute_holding_a_new_equal_mutable_object_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("data-entity", new Entity { Id = 1, Name = "Ada" }));

		cut.Render(p => p.AddUnmatched("data-entity", new Entity { Id = 1, Name = "Grace" }));

		AssertCannotBeCompared(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void A_changed_unmatched_attribute_is_necessary_even_beside_one_that_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string>();
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("data-items", items).AddUnmatched("class", "a"));

		cut.Render(p => p.AddUnmatched("data-items", items).AddUnmatched("class", "b"));

		var render = tracking.LastFor<SplattingChild>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void An_unmatched_attribute_holding_a_new_equal_immutable_record_is_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "a").AddUnmatched("data-settings", new Settings(1)));

		cut.Render(p => p.AddUnmatched("class", "a").AddUnmatched("data-settings", new Settings(1)));

		var render = tracking.LastFor<SplattingChild>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));
		var change = Assert.Single(render.Triggers.Parameters);
		Assert.Equal((ParameterChangeKind.EqualValue, false), (change.Kind, change.IsCascading));
	}

	[Fact]
	public void An_unmatched_handler_for_the_same_method_on_the_same_target_is_unchanged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var handlers = new Handlers();
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("onfocus", (Action)handlers.Save));

		cut.Render(p => p.AddUnmatched("onfocus", (Action)handlers.Save));

		AssertUnchangedAndAvoidable(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void An_unmatched_new_lambda_handler_cannot_be_compared()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var saved = 0;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("onfocus", (Action)(() => saved++)));

		cut.Render(p => p.AddUnmatched("onfocus", (Action)(() => saved += 2)));

		AssertCannotBeCompared(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void An_unmatched_EventCallback_for_the_same_method_and_receiver_is_unchanged()
	{
		// Blazor creates a new EventCallback, with a new delegate, on every parent render. Before .NET 10 its own
		// equality compares the delegate instances, so this only passes if the method and receiver are compared.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var receiver = new HandlerReceiver();
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("onclick", EventCallback.Factory.Create(receiver, receiver.Save)));

		cut.Render(p => p.AddUnmatched("onclick", EventCallback.Factory.Create(receiver, receiver.Save)));

		AssertUnchangedAndAvoidable(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void Adding_an_unmatched_attribute_is_a_change()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "a"));

		cut.Render(p => p.AddUnmatched("class", "a").AddUnmatched("title", "t"));

		AssertChanged(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void Removing_an_unmatched_attribute_is_a_change()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "a").AddUnmatched("title", "t"));

		cut.Render(p => p.AddUnmatched("class", "a"));

		AssertChanged(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void Swapping_one_unmatched_attribute_for_another_is_a_change()
	{
		// Same count, different names, so only the name lookup can see it.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("class", "a"));

		cut.Render(p => p.AddUnmatched("title", "a"));

		AssertChanged(tracking.LastFor<SplattingChild>());
	}

	[Fact]
	public void An_unmatched_attribute_that_cannot_be_compared_outranks_a_later_equal_record()
	{
		// The set keeps the strongest kind, whatever order the attributes come in.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var items = new List<string>();
		var cut = bunit.Render<SplattingChild>(p => p.AddUnmatched("data-items", items).AddUnmatched("data-settings", new Settings(1)));

		cut.Render(p => p.AddUnmatched("data-items", items).AddUnmatched("data-settings", new Settings(1)));

		AssertCannotBeCompared(tracking.LastFor<SplattingChild>());
	}

	private static void AssertUnchangedAndAvoidable(RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));
		Assert.Equal(ParameterChangeKind.Unchanged, Assert.Single(render.Triggers.Parameters).Kind);
	}

	private static void AssertChanged(RenderEvent render)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
	}

	private sealed class HandlerReceiver : IHandleEvent
	{
		public int Saves { get; private set; }

		public void Save() => Saves++;

		public Task HandleEventAsync(EventCallbackWorkItem item, object? arg) => item.InvokeAsync(arg);
	}

	[Fact]
	public void A_new_equal_record_is_a_change_in_reference_mode()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<ReferenceSettingsChild>(p => p.Add(c => c.Settings, new Settings(1)));

		cut.Render(p => p.Add(c => c.Settings, new Settings(1)));

		var render = tracking.LastFor<ReferenceSettingsChild>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
	}

	private static void AssertCannotBeCompared(RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal(ParameterChangeKind.CannotCompare, Assert.Single(render.Triggers.Parameters).Kind);
	}

	internal sealed record Settings(int Level);

	internal sealed record Page(List<string> Items, int Number);

	internal sealed class Entity : IEquatable<Entity>
	{
		public int Id { get; init; }

		public string Name { get; set; } = "";

		public bool Equals(Entity? other) => other is not null && other.Id == Id;

		public override bool Equals(object? obj) => Equals(obj as Entity);

		public override int GetHashCode() => Id;
	}

	private sealed class PageChild : TrackedComponentBase
	{
		[Parameter]
		public Page Page { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Page.Items.Count);
	}

	private sealed class EntityChild : TrackedComponentBase
	{
		[Parameter]
		public Entity Entity { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Entity.Name);
	}

	private sealed class TupleChild : TrackedComponentBase
	{
		[Parameter]
		public (List<string> Items, int Number) Data { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Data.Items?.Count);
	}

	private sealed class ReferenceTupleChild : TrackedComponentBase
	{
		[Parameter]
		[Blazor.WhyDidYouRender.Attributes.TrackState(MaxComparisonDepth = 0)]
		public (List<string> Items, int Number) Data { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Data.Items?.Count);
	}

	private sealed class ReferenceSettingsChild : TrackedComponentBase
	{
		[Parameter]
		[Blazor.WhyDidYouRender.Attributes.TrackState(MaxComparisonDepth = 0)]
		public Settings Settings { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Settings.Level);
	}

	private sealed class SimpleTupleChild : TrackedComponentBase
	{
		[Parameter]
		public (string Label, int Number) Data { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Data.Label);
	}

	internal sealed class MutableSettings
	{
		public int Level { get; set; }
	}

	private sealed class Handlers
	{
		public int Saves { get; private set; }

		public void Save() => Saves++;
	}

	private sealed class LabelOnly : TrackedComponentBase
	{
		[Parameter]
		public string Label { get; set; } = "";

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => { });
			builder.AddContent(10, Label);
		}
	}

	private sealed class Editor : TrackedComponentBase
	{
		[Parameter]
		public string Label { get; set; } = "";

		[Parameter]
		public MutableSettings Settings { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "raise", () => Settings.Level++);
			builder.AddContent(10, $"{Label}: {Settings.Level}");
		}
	}

	private sealed class BindingParent : TrackedComponentBase
	{
		private string _value = "a";

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<TextBox>(0);
			builder.AddComponentParameter(1, nameof(TextBox.Value), _value);
			builder.AddComponentParameter(2, nameof(TextBox.ValueChanged), EventCallback.Factory.Create<string>(this, v => _value = v));
			builder.CloseComponent();
		}
	}

	private sealed class TextBox : TrackedComponentBase
	{
		[Parameter]
		public string Value { get; set; } = "";

		[Parameter]
		public EventCallback<string> ValueChanged { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", "type");
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, TypeAsync));
			builder.CloseElement();
			Button(builder, this, 3, "nothing", () => { });
			builder.AddContent(10, Value);
		}

		private async Task TypeAsync()
		{
			Value = "b";
			await ValueChanged.InvokeAsync(Value);
		}
	}

	/// <summary>A button whose click goes through the component (its receiver), as Razor's @onclick does.</summary>
	private static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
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

	private sealed class SettingsListChild : TrackedComponentBase
	{
		[Parameter]
		[Blazor.WhyDidYouRender.Attributes.TrackState(TrackCollectionContents = true)]
		public List<MutableSettings> Items { get; set; } = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Items.Sum(i => i.Level));
	}

	private sealed class ListChild : TrackedComponentBase
	{
		[Parameter]
		[Blazor.WhyDidYouRender.Attributes.TrackState(TrackCollectionContents = true)]
		public List<string> Items { get; set; } = [];

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Items.Count);
	}
}
