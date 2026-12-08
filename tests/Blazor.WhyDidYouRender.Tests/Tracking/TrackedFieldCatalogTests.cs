using System.Reflection;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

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
	public void Tells_parameters_and_injected_services_from_state_and_leaves_compiler_generated_fields_out()
	{
		var members = TrackedFieldCatalog.For(typeof(StatefulComponent)).Members;

		Assert.Equal(MemberKind.Parameter, Assert.Single(members, m => m.DisplayName == "Value").Kind);
		Assert.Equal(MemberKind.Parameter, Assert.Single(members, m => m.DisplayName == "Theme").Kind);
		Assert.Equal(MemberKind.InjectedService, Assert.Single(members, m => m.DisplayName == "Navigation").Kind);
		Assert.Equal(MemberKind.State, Assert.Single(members, m => m.DisplayName == "Title").Kind);
		Assert.DoesNotContain(members, m => m.DisplayName.StartsWith('<'));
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
	public void Counts_the_service_an_OwningComponentBase_owns_and_none_of_its_plumbing()
	{
		var catalog = TrackedFieldCatalog.For(typeof(CartOwner));
		var plan = catalog.GetPlan(TestTrackingOptions.Default);

		Assert.Equal(["Service"], catalog.Members.Select(m => m.DisplayName));
		Assert.Equal(["Service"], plan.UnobservedServices);
		Assert.Empty(plan.UnobservedFields);
	}

	[Fact]
	public void Compares_an_error_boundarys_parameters_and_exception_and_none_of_its_plumbing()
	{
		var catalog = TrackedFieldCatalog.For(typeof(Boundary));
		var plan = catalog.GetPlan(TestTrackingOptions.Default);

		Assert.Equal(["ChildContent", "ErrorContent", "MaximumErrorCount"], catalog.Parameters.Select(p => p.Name).Order());
		Assert.Equal(
			["ChildContent", "CurrentException", "ErrorContent", "MaximumErrorCount"],
			plan.Members.Select(m => m.DisplayName).Order()
		);
		Assert.Equal(ComparisonMode.Reference, ModeOf(plan, "CurrentException"));
		// An exception is mutable, so comparing it by reference misses changes inside it.
		Assert.Equal(["CurrentException"], plan.UnobservedFields);
		Assert.Empty(plan.UnobservedServices);
	}

	[Fact]
	public void Blazors_own_bases_compute_no_other_property_a_component_could_show()
	{
		// The catalog finds auto-properties on these by itself. If a Blazor release adds a computed one, decide here.
		const BindingFlags declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		var bases = typeof(ComponentBase).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ComponentBase)));
		var computed = bases.SelectMany(t =>
			t.GetProperties(declared)
				.Where(p => p.GetMethod is { IsPrivate: false } && t.GetField($"<{p.Name}>k__BackingField", declared) is null)
				.Select(p => p.Name)
		);

		Assert.Equal(["ScopedServices", "Service"], computed.Order());
	}

	[Fact]
	public void Prefixes_a_base_type_field_that_shares_a_name_with_one_in_the_derived_type()
	{
		var names = TrackedFieldCatalog.For(typeof(ShadowingComponent)).Members.Select(m => m.DisplayName).ToList();

		Assert.Contains("_shared", names);
		Assert.Contains("ShadowedBase._shared", names);
	}

	[Fact]
	public async Task Prefixes_a_generic_base_types_field_with_the_types_arguments()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<People>();

		await cut.InvokeAsync(() => cut.Instance.Select(new Person("Ann")));

		Assert.Equal("ListBase<Person>._selected", Assert.Single(tracking.LastFor<People>().StateChanges).Name);
	}

	[Fact]
	public void Fields_of_two_base_types_with_the_same_name_get_names_of_their_own()
	{
		var names = TrackedFieldCatalog.For(typeof(Card)).Members.Select(m => m.DisplayName);

		Assert.Equal(["_open", "CardBase._open", "CardBase._open (2)"], names);
	}

	[Fact]
	public async Task Ignoring_one_of_two_members_with_the_same_type_and_name_still_reports_the_other()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Shelf>();

		await cut.InvokeAsync(() => cut.Instance.Restock("books"));

		var change = Assert.Single(tracking.LastFor<Shelf>().StateChanges);
		Assert.Equal(("ShelfBase.Items", "books"), (change.Name, change.Current));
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
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default);

		Assert.Equal(ComparisonMode.Value, ModeOf(plan, "_count"));
		Assert.Equal(ComparisonMode.Reference, ModeOf(plan, "_items"));
	}

	[Fact]
	public void Plan_skips_readonly_fields_unless_they_are_explicitly_tracked()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default);
		var names = plan.Members.Select(m => m.DisplayName).ToList();

		Assert.DoesNotContain("_neverReassigned", names);
		Assert.Equal(ComparisonMode.Collection, ModeOf(plan, "_tags"));
	}

	[Fact]
	public void Plan_honors_IgnoreState_and_TrackState_modes()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default);

		Assert.DoesNotContain(plan.Members, m => m.DisplayName == "_ignored");
		Assert.Equal(ComparisonMode.Value, ModeOf(plan, "_model"));
		Assert.Equal(ComparisonMode.Reference, ModeOf(plan, "_byReference"));
	}

	[Fact]
	public void Plan_tracks_a_computed_property_marked_TrackState_through_its_getter()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default);

		var member = Assert.Single(plan.Members, m => m.DisplayName == nameof(StatefulComponent.Summary));
		Assert.Null(member.Field);
		Assert.Equal("0 items", member.Read(new StatefulComponent()));
	}

	[Fact]
	public void Plan_keeps_only_explicitly_tracked_members_when_auto_tracking_is_off()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default with { AutoTrackFields = false });

		var state = plan.Members.Where(m => m.Kind == MemberKind.State).ToList();
		Assert.All(state, m => Assert.NotNull(m.Track));
		Assert.NotEmpty(state);
	}

	[Fact]
	public void Plan_tracks_no_state_when_state_tracking_is_off_or_the_component_opts_out()
	{
		var plan = TrackedFieldCatalog
			.For(typeof(StatefulComponent))
			.GetPlan(TestTrackingOptions.Default with { EnableStateTracking = false });
		Assert.DoesNotContain(plan.Members, m => m.Kind == MemberKind.State);
		Assert.Contains("_count", plan.UnobservedFields);
		Assert.Empty(TrackedFieldCatalog.For(typeof(OptedOutComponent)).GetPlan(TestTrackingOptions.Default).Members);
		Assert.Empty(TrackedFieldCatalog.For(typeof(OptionsOffComponent)).GetPlan(TestTrackingOptions.Default).Members);
	}

	[Fact]
	public void Plan_tracks_no_state_for_components_the_state_filter_excludes()
	{
		var options = TestTrackingOptions.Default with
		{
			StateTrackedComponents = new ComponentFilter(null, [nameof(StatefulComponent)], namePatternsMatchFullNames: true),
		};

		Assert.DoesNotContain(TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(options).Members, m => m.Kind == MemberKind.State);
	}

	[Fact]
	public void Plan_skips_inherited_fields_when_told_to()
	{
		var plan = TrackedFieldCatalog
			.For(typeof(DerivedComponent))
			.GetPlan(TestTrackingOptions.Default with { TrackInheritedFields = false });

		Assert.DoesNotContain(plan.Members, m => m.InheritanceDepth > 0);
	}

	[Fact]
	public void Plan_caps_tracked_members_and_keeps_explicit_ones_first()
	{
		var plan = TrackedFieldCatalog
			.For(typeof(StatefulComponent))
			.GetPlan(TestTrackingOptions.Default with { MaxTrackedFieldsPerComponent = 4 });

		var state = plan.Members.Where(m => m.Kind == MemberKind.State).ToList();
		Assert.Equal(4, state.Count);
		Assert.All(state, m => Assert.NotNull(m.Track));
		// Parameters aren't state, so the cap leaves them alone.
		Assert.Contains(plan.Members, m => m.Kind == MemberKind.Parameter);
	}

	[Fact]
	public void Plan_lists_mutable_members_it_can_only_compare_by_reference_as_unobserved()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default);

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
	public void Plan_watches_parameters_and_lists_the_ones_it_cannot_see_inside()
	{
		var plan = TrackedFieldCatalog.For(typeof(ParameterAndServiceComponent)).GetPlan(TestTrackingOptions.Default);

		var watched = plan.Members.Where(m => m.Kind == MemberKind.Parameter).Select(m => m.DisplayName);
		Assert.Equal(["Basket", "ChildContent", "Label", "OnSave", "Position"], watched.Order());
		// A mutable object can change in place. Strings and immutable records can't. Handlers and fragments are only
		// unseen at a render that has a new one that can't be compared.
		Assert.Equal(["Basket"], plan.UnobservedFields);
	}

	[Fact]
	public void Plan_lists_injected_services_it_cannot_see_inside_but_not_ones_that_never_hold_render_state()
	{
		var plan = TrackedFieldCatalog.For(typeof(ParameterAndServiceComponent)).GetPlan(TestTrackingOptions.Default);

		// Configuration can reload, and Services hands out any service. Not IgnoredCart ([IgnoreState]), Logger, JS, Http or Session.
		Assert.Equal(["Cart", "Configuration", "Services"], plan.UnobservedServices.Order());
		Assert.DoesNotContain(plan.Members, m => m.Kind == MemberKind.InjectedService);
	}

	[Fact]
	public void Plan_lists_every_parameter_as_unobserved_when_parameter_tracking_is_off()
	{
		var plan = TrackedFieldCatalog
			.For(typeof(ParameterAndServiceComponent))
			.GetPlan(TestTrackingOptions.Default with { TrackParameterChanges = false });

		Assert.Equal(
			["ChildContent", "OnSave"],
			plan.Members.Where(m => m.Kind == MemberKind.Parameter).Select(m => m.DisplayName).Order()
		);
		Assert.Equal(["Basket", "Label", "Position"], plan.UnobservedFields.Order());
	}

	[Fact]
	public void Finds_services_captured_from_a_primary_constructor()
	{
		// Not logger (stateless) or ignored ([IgnoreState]).
		var plan = TrackedFieldCatalog
			.For(typeof(ConstructorInjectedComponent))
			.GetPlan(TestTrackingOptions.Default with { MaxTrackedFieldsPerComponent = 1 });

		Assert.Equal(["cart"], plan.UnobservedServices);
		// Services don't use up the cap, so _count is still compared.
		Assert.Equal(["_count"], plan.Members.Select(m => m.DisplayName));
		Assert.Empty(plan.UnobservedFields);
	}

	[Fact]
	public void Finds_services_a_base_class_captures_from_its_own_primary_constructor()
	{
		var plan = TrackedFieldCatalog.For(typeof(DerivedInjectedComponent)).GetPlan(TestTrackingOptions.Default);

		// The base class marks its own "basket". The derived class's [IgnoreState] covers only what it captures itself.
		Assert.Equal(["CapturingBase.cart"], plan.UnobservedServices);
		Assert.Empty(plan.UnobservedFields);
		Assert.Empty(plan.Members);
	}

	[Fact]
	public void IgnoreState_counts_only_when_every_constructor_marks_the_parameter()
	{
		var plan = TrackedFieldCatalog.For(typeof(TwoConstructorsComponent)).GetPlan(TestTrackingOptions.Default);

		// Nothing says which constructor is the primary one, so a mark on just one of them isn't trusted.
		Assert.Equal(["onlyPrimary", "onlySecond"], plan.UnobservedServices.Order());
	}

	[Fact]
	public void Plan_counts_members_left_out_by_options_as_unobserved()
	{
		var plan = TrackedFieldCatalog.For(typeof(StatefulComponent)).GetPlan(TestTrackingOptions.Default with { AutoTrackFields = false });

		Assert.Contains("_count", plan.UnobservedFields);
	}

	[Fact]
	public void A_plan_for_a_component_with_no_state_is_empty_and_fully_observed()
	{
		var plan = TrackedFieldCatalog.For(typeof(FailureReportingComponent)).GetPlan(TestTrackingOptions.Default);

		Assert.Empty(plan.Members);
		Assert.Empty(plan.UnobservedFields);
	}

	[Fact]
	public void Plan_is_cached_per_options_snapshot()
	{
		var catalog = TrackedFieldCatalog.For(typeof(StatefulComponent));
		var options = TestTrackingOptions.Default;

		Assert.Same(catalog.GetPlan(options), catalog.GetPlan(options));
		Assert.NotSame(catalog.GetPlan(options), catalog.GetPlan(TestTrackingOptions.Default with { }));
	}

	[Fact]
	public void Each_failure_kind_is_reported_once_per_type()
	{
		var component = typeof(FailureReportingComponent);

		Assert.True(TrackedFieldCatalog.TryMarkFailureReported(component, TrackingFailure.State));
		Assert.False(TrackedFieldCatalog.TryMarkFailureReported(component, TrackingFailure.State));
		Assert.True(TrackedFieldCatalog.TryMarkFailureReported(component, TrackingFailure.Render));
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

	internal sealed class Cart
	{
		public int Count { get; set; }
	}

	private sealed class ParameterAndServiceComponent : ComponentBase
	{
		[Parameter]
		public string Label { get; set; } = "";

		[Parameter]
		public Point Position { get; set; } = new(0, 0);

		[Parameter]
		public Cart Basket { get; set; } = default!;

		[Parameter, IgnoreState]
		public Cart IgnoredBasket { get; set; } = default!;

		[Parameter]
		public EventCallback OnSave { get; set; }

		[Parameter]
		public RenderFragment? ChildContent { get; set; }

		[Inject]
		private Cart Cart { get; set; } = default!;

		[Inject, IgnoreState]
		private Cart IgnoredCart { get; set; } = default!;

		[Inject]
		private ILogger<ParameterAndServiceComponent> Logger { get; set; } = default!;

		[Inject]
		private IJSRuntime JS { get; set; } = default!;

		[Inject]
		private HttpClient Http { get; set; } = default!;

		[Inject]
		private IServiceProvider Services { get; set; } = default!;

		[Inject]
		private IConfiguration Configuration { get; set; } = default!;

		[Inject]
		private IRenderTrackingSession Session { get; set; } = default!;

		public int Touch() =>
			Configuration.GetHashCode()
			+ Session.GetHashCode()
			+ Cart.Count
			+ IgnoredCart.Count
			+ Logger.GetHashCode()
			+ JS.GetHashCode()
			+ Http.GetHashCode()
			+ Services.GetHashCode();
	}

	private sealed class ConstructorInjectedComponent(Cart cart, [IgnoreState] Cart ignored, ILogger<ConstructorInjectedComponent> logger)
		: ComponentBase
	{
		private int _count = 1;

		public int Touch() => _count + cart.Count + ignored.Count + logger.GetHashCode();
	}

	private abstract class CapturingBase(Cart cart, [IgnoreState] Cart basket) : ComponentBase
	{
		protected int BaseCount => cart.Count + basket.Count;
	}

	private sealed class DerivedInjectedComponent([IgnoreState] Cart cart) : CapturingBase(new Cart(), new Cart())
	{
		public int Touch() => cart.Count + BaseCount;
	}

	private sealed class TwoConstructorsComponent([IgnoreState] Cart both, [IgnoreState] Cart onlyPrimary, Cart onlySecond) : ComponentBase
	{
		public TwoConstructorsComponent([IgnoreState] Cart both, Cart onlyPrimary, [IgnoreState] Cart onlySecond, int count)
			: this(both, onlyPrimary, onlySecond) => both.Count = count;

		public int Touch() => both.Count + onlyPrimary.Count + onlySecond.Count;
	}

	private sealed class CartOwner : OwningComponentBase<Cart>;

	private sealed class Boundary : ErrorBoundaryBase
	{
		protected override Task OnErrorAsync(Exception exception) => Task.CompletedTask;
	}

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

	private sealed record Person(string Name);

	private abstract class ListBase<T> : TrackedComponentBase
	{
		private T? _selected;

		public void Select(T item)
		{
			_selected = item;
			StateHasChanged();
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _selected?.ToString());
	}

	private sealed class People : ListBase<Person>
	{
		private int _selected = 1;

		public int Touch() => _selected;
	}

	private static class Library
	{
		public abstract class CardBase : ComponentBase
		{
			private bool _open = true;

			public bool IsLibraryOpen => _open;
		}

		public abstract class ShelfBase : TrackedComponentBase
		{
			[Parameter, IgnoreState, TrackState(TrackCollectionContents = true)]
			public List<string>? Items { get; set; }
		}
	}

	private abstract class ShelfBase : Library.ShelfBase
	{
		private new string Items = "";

		public void Restock(string items)
		{
			Items = items;
			base.Items = [Items];
			StateHasChanged();
		}
	}

	private sealed class Shelf : ShelfBase;

	private abstract class CardBase : Library.CardBase
	{
		private bool _open = true;

		public bool IsBaseOpen => _open;
	}

	private sealed class Card : CardBase
	{
		private bool _open = true;

		public bool IsOpen => _open;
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
