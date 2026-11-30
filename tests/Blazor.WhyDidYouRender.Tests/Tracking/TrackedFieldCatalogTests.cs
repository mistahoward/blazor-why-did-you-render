using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class TrackedFieldCatalogTests
{
	[Fact]
	public void Finds_private_fields_and_auto_properties_under_their_property_names()
	{
		var catalog = TrackedFieldCatalog.For(typeof(StatefulComponent));

		var names = catalog.Members.Select(m => m.DisplayName).ToList();
		Assert.Contains("_count", names);
		Assert.Contains("Title", names);
	}

	[Fact]
	public void Leaves_parameters_injected_services_and_compiler_generated_fields_out_of_state()
	{
		var names = TrackedFieldCatalog.For(typeof(StatefulComponent)).Members.Select(m => m.DisplayName).ToList();

		Assert.DoesNotContain("Value", names);
		Assert.DoesNotContain("Theme", names);
		Assert.DoesNotContain("Navigation", names);
		Assert.DoesNotContain(names, n => n.StartsWith('<'));
	}

	[Fact]
	public void Walks_base_types_and_finds_their_private_fields()
	{
		// Issue #10: state in an intermediate base class was invisible to v3.
		var members = TrackedFieldCatalog.For(typeof(DerivedComponent)).Members;

		var inherited = Assert.Single(members, m => m.DisplayName == "_baseCounter");
		Assert.Equal(1, inherited.InheritanceDepth);
		Assert.Equal(typeof(IntermediateBase), inherited.DeclaringType);
	}

	[Fact]
	public void Stops_at_ComponentBase()
	{
		var members = TrackedFieldCatalog.For(typeof(DerivedComponent)).Members;

		Assert.DoesNotContain(members, m => m.DeclaringType == typeof(ComponentBase));
	}

	[Fact]
	public void Prefixes_a_base_type_field_that_shares_a_name_with_one_in_the_derived_type()
	{
		var names = TrackedFieldCatalog.For(typeof(ShadowingComponent)).Members.Select(m => m.DisplayName).ToList();

		Assert.Contains("_shared", names);
		Assert.Contains("ShadowedBase._shared", names);
	}

	[Fact]
	public void Finds_parameters_and_cascading_parameters_case_insensitively()
	{
		var catalog = TrackedFieldCatalog.For(typeof(StatefulComponent));

		Assert.True(catalog.TryGetParameter("value", out var value));
		Assert.False(value.IsCascading);
		Assert.True(catalog.TryGetParameter("THEME", out var theme));
		Assert.True(theme.IsCascading);
		Assert.Null(catalog.UnmatchedValuesParameter);
	}

	[Fact]
	public void Finds_the_parameter_that_captures_unmatched_values()
	{
		var catalog = TrackedFieldCatalog.For(typeof(SplattingComponent));

		Assert.Equal(nameof(SplattingComponent.Attributes), catalog.UnmatchedValuesParameter?.Name);
	}

	[Fact]
	public void Names_generic_components_with_their_arguments()
	{
		Assert.Equal("GenericComponent<String>", TrackedFieldCatalog.For(typeof(GenericComponent<string>)).FriendlyName);
	}

	[Fact]
	public void Plan_tracks_simple_types_by_value_and_everything_else_by_reference()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions());

		Assert.Equal(ComparisonMode.Value, ModeOf(plan, "_count"));
		Assert.Equal(ComparisonMode.Reference, ModeOf(plan, "_items"));
	}

	[Fact]
	public void Plan_skips_readonly_fields_unless_they_are_explicitly_tracked()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions());
		var names = plan.Members.Select(m => m.DisplayName).ToList();

		Assert.DoesNotContain("_neverReassigned", names);
		Assert.Equal(ComparisonMode.Collection, ModeOf(plan, "_tags"));
	}

	[Fact]
	public void Plan_honors_IgnoreState_and_TrackState_modes()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions());

		Assert.DoesNotContain(plan.Members, m => m.DisplayName == "_ignored");
		Assert.Equal(ComparisonMode.Value, ModeOf(plan, "_model"));
		Assert.Equal(ComparisonMode.Reference, ModeOf(plan, "_byReference"));
	}

	[Fact]
	public void Plan_tracks_a_computed_property_marked_TrackState_through_its_getter()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions());

		var member = Assert.Single(plan.Members, m => m.DisplayName == nameof(StatefulComponent.Summary));
		Assert.Null(member.Field);
		Assert.Equal("0 items", member.Read(new StatefulComponent()));
	}

	[Fact]
	public void Plan_keeps_only_explicitly_tracked_members_when_auto_tracking_is_off()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions { AutoTrackFields = false });

		Assert.All(plan.Members, m => Assert.NotNull(m.Track));
		Assert.NotEmpty(plan.Members);
	}

	[Fact]
	public void Plan_is_empty_when_state_tracking_is_off_or_the_component_opts_out()
	{
		Assert.True(
			TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions { EnableStateTracking = false }).IsEmpty
		);
		Assert.True(TrackedFieldCatalog.For(typeof(OptedOutComponent)).GetPlan(new TrackingOptions()).IsEmpty);
		Assert.True(TrackedFieldCatalog.For(typeof(OptionsOffComponent)).GetPlan(new TrackingOptions()).IsEmpty);
	}

	[Fact]
	public void Plan_is_empty_for_components_the_state_filter_excludes()
	{
		var options = new TrackingOptions
		{
			StateTrackedComponents = new ComponentFilter(null, [nameof(StatefulComponent)], namePatternsMatchFullNames: true),
		};

		Assert.True(TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(options).IsEmpty);
	}

	[Fact]
	public void Plan_skips_inherited_fields_when_told_to()
	{
		var plan = TrackedFieldCatalog.For(typeof(DerivedComponent)).GetPlan(new TrackingOptions { TrackInheritedFields = false });

		Assert.DoesNotContain(plan.Members, m => m.InheritanceDepth > 0);
	}

	[Fact]
	public void Plan_caps_tracked_members_and_keeps_explicit_ones_first()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions { MaxTrackedFieldsPerComponent = 4 });

		Assert.Equal(4, plan.Members.Length);
		Assert.All(plan.Members.Take(4), m => Assert.NotNull(m.Track));
	}

	[Fact]
	public void Plan_lists_mutable_members_it_can_only_compare_by_reference_as_unobserved()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions());

		// Mutable and compared by reference (or [TrackState] by value, which can't see changes in place).
		Assert.Contains("_items", plan.UnobservedFields);
		Assert.Contains("_neverReassigned", plan.UnobservedFields);
		// Seen completely: simple values, collection copies, and immutable records.
		Assert.DoesNotContain("_count", plan.UnobservedFields);
		Assert.DoesNotContain("_tags", plan.UnobservedFields);
		Assert.DoesNotContain("_model", plan.UnobservedFields);
		Assert.DoesNotContain("_ignored", plan.UnobservedFields);
	}

	[Fact]
	public void Plan_counts_members_left_out_by_options_as_unobserved()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(new TrackingOptions { AutoTrackFields = false });

		Assert.Contains("_count", plan.UnobservedFields);
	}

	[Fact]
	public void A_plan_for_a_component_with_no_state_is_empty_and_fully_observed()
	{
		var plan = TrackedFieldCatalog.For(typeof(FailureReportingComponent)).GetPlan(new TrackingOptions());

		Assert.True(plan.IsEmpty);
		Assert.Empty(plan.UnobservedFields);
	}

	[Fact]
	public void Plan_is_cached_per_options_snapshot()
	{
		var catalog = TrackedFieldCatalog.For(typeof(StatefulComponent));
		var options = new TrackingOptions();

		Assert.Same(catalog.GetPlan(options), catalog.GetPlan(options));
		Assert.NotSame(catalog.GetPlan(options), catalog.GetPlan(new TrackingOptions()));
	}

	[Fact]
	public void Each_failure_kind_is_reported_once_per_type()
	{
		var catalog = TrackedFieldCatalog.For(typeof(FailureReportingComponent));

		Assert.True(catalog.TryMarkFailureReported(TrackingFailure.State));
		Assert.False(catalog.TryMarkFailureReported(TrackingFailure.State));
		Assert.True(catalog.TryMarkFailureReported(TrackingFailure.Render));
	}

	private static ComparisonMode ModeOf(FieldPlan plan, string displayName) =>
		plan.Modes[Array.FindIndex(plan.Members, m => m.DisplayName == displayName)];

	private sealed class StatefulComponent : ComponentBase
	{
		[TrackState(TrackCollectionContents = true)]
		private readonly List<string> _tags = [];

		[TrackState]
		private Point _model = new(0, 0);

		[TrackState(MaxComparisonDepth = 0)]
		private Point _byReference = new(0, 0);

		private readonly object _neverReassigned = new();

		[IgnoreState]
		private int _ignored = 1;

		private int _count = 1;
		private List<string> _items = [];

		[Parameter]
		public int Value { get; set; }

		[CascadingParameter]
		public string? Theme { get; set; }

		[Inject]
		private NavigationManager Navigation { get; set; } = default!;

		public string Title { get; set; } = "";

		[TrackState]
		public string Summary => $"{_tags.Count} items";

		public int Touch() =>
			_count + _ignored + _items.Count + _model.X + _byReference.X + _neverReassigned.GetHashCode() + Navigation.GetHashCode();
	}

	private sealed record Point(int X, int Y);

	private abstract class IntermediateBase : ComponentBase
	{
		private int _baseCounter = 1;

		protected int BaseCounter => _baseCounter;
	}

	private sealed class DerivedComponent : IntermediateBase
	{
		private int _own = 1;

		public int Touch() => _own + BaseCounter;
	}

	private abstract class ShadowedBase : ComponentBase
	{
		private int _shared = 1;

		protected int BaseShared => _shared;
	}

	private sealed class ShadowingComponent : ShadowedBase
	{
		private int _shared = 1;

		public int Touch() => _shared + BaseShared;
	}

	private sealed class SplattingComponent : ComponentBase
	{
		[Parameter(CaptureUnmatchedValues = true)]
		public IReadOnlyDictionary<string, object>? Attributes { get; set; }
	}

	private sealed class GenericComponent<T> : ComponentBase
	{
		private T? _value = default;

		public T? Touch() => _value;
	}

	[IgnoreStateTracking]
	private sealed class OptedOutComponent : ComponentBase
	{
		private int _count = 1;

		public int Touch() => _count;
	}

	[StateTrackingOptions(EnableStateTracking = false)]
	private sealed class OptionsOffComponent : ComponentBase
	{
		private int _count = 1;

		public int Touch() => _count;
	}

	private sealed class FailureReportingComponent : ComponentBase;
}

/// <summary>Hot Reload replaces the process-wide catalog, so this runs on its own, never alongside tracker tests.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public class TrackedFieldCatalogHotReloadTests
{
	[Fact]
	public void Hot_reload_replaces_catalogs_and_moves_the_generation_on()
	{
		var before = TrackedFieldCatalog.For(typeof(HotReloadedComponent));
		var generation = TrackedFieldCatalog.Generation;

		TrackedFieldCatalog.ClearCache(null);

		Assert.NotSame(before, TrackedFieldCatalog.For(typeof(HotReloadedComponent)));
		Assert.True(TrackedFieldCatalog.Generation > generation);
	}

	private sealed class HotReloadedComponent : ComponentBase;
}
