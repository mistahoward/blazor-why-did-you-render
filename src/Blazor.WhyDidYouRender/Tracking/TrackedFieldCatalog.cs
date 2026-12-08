using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Attributes;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

[assembly: MetadataUpdateHandler(typeof(Blazor.WhyDidYouRender.Tracking.TrackedFieldCatalog))]

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>What a member of a component is to Blazor, which decides how the tracker watches it.</summary>
internal enum MemberKind
{
	/// <summary>A field or auto-property the component keeps for itself.</summary>
	State,

	/// <summary>A <c>[Parameter]</c> or cascading parameter, watched between renders for values the component assigns itself.</summary>
	Parameter,

	/// <summary>
	/// An <c>[Inject]</c> property, a service captured from a primary constructor, or the one an
	/// <c>OwningComponentBase&lt;TService&gt;</c> owns. The tracker can't see inside a service, so it's never compared.
	/// </summary>
	InjectedService,
}

/// <summary>
/// A field or property that can hold a component's state. <c>DisplayName</c> is the name output shows
/// (the property's name for an auto-property's backing field). <c>InheritanceDepth</c> is 0 for the
/// component's own type, 1 for its base type, and so on.
/// </summary>
internal sealed record TrackedMember(
	string DisplayName,
	FieldInfo? Field,
	PropertyInfo? Property,
	Type ValueType,
	Type DeclaringType,
	int InheritanceDepth,
	bool IsReadOnly,
	TrackStateAttribute? Track,
	IgnoreStateAttribute? Ignore,
	MemberKind Kind = MemberKind.State
)
{
	/// <summary>
	/// A <c>DotNetObjectReference</c> to the type that declares it, as a component makes to itself for JavaScript to call.
	/// Only its <c>Value</c> says whether it's to this component, so the tracker looks at every render. Null for any other
	/// member, and if Blazor has no such property, so the reference counts as one to something else.
	/// </summary>
	public PropertyInfo? ValueOfReferenceToItsOwnType { get; } =
		Kind == MemberKind.State
		&& TrackedFieldCatalog.IsDotNetObjectReference(ValueType)
		&& ValueType.GetGenericArguments()[0] == DeclaringType
			? TrackedFieldCatalog.ValueOfDotNetObjectReference(ValueType)
			: null;

	/// <summary>Whether what it holds can be of another class than it's declared as, so only the object itself says if it can change.</summary>
	public bool CanHoldASubclass { get; } = ValueComparer.CanBeDerivedFrom(ValueType);

	/// <summary>Whether this is the property itself, or the field behind it.</summary>
	public bool Holds(PropertyInfo property) =>
		DeclaringType == property.DeclaringType
		&& (Property?.Name == property.Name || Field?.Name == TrackedFieldCatalog.BackingFieldName(property.Name));

	/// <summary>
	/// Whether this is a parameter's property, one it overrides or is overridden by, or the field behind one of those. A
	/// property that hides another with <c>new</c> is another one, whatever its name.
	/// </summary>
	public bool IsSameParameterAs(PropertyInfo parameter)
	{
		var isNamedAfterIt =
			Property?.Name == parameter.Name
			|| Field?.Name == TrackedFieldCatalog.BackingFieldName(parameter.Name)
			|| IsNamedAsTheFieldBehind(parameter.Name);
		return isNamedAfterIt
			&& TrackedFieldCatalog.FindDeclaredProperty(DeclaringType, parameter.Name) is { } property
			&& TypeThatIntroduced(property) == TypeThatIntroduced(parameter);
	}

	/// <summary><c>_text</c> or <c>text</c> for <c>Text</c>, unless the compiler made a field for that property.</summary>
	private bool IsNamedAsTheFieldBehind(string property) =>
		Field is not null
		&& string.Equals(Field.Name.StartsWith('_') ? Field.Name[1..] : Field.Name, property, StringComparison.OrdinalIgnoreCase)
		&& DeclaringType.GetField(TrackedFieldCatalog.BackingFieldName(property), TrackedFieldCatalog.DeclaredInstanceMembers) is null;

	private static Type? TypeThatIntroduced(PropertyInfo property) =>
		(property.GetMethod ?? property.SetMethod)?.GetBaseDefinition().DeclaringType;

	/// <summary>
	/// Whether this is a parameter that's code to run: a handler, a render fragment, or the expression a bound input gets.
	/// Blazor makes new ones whenever the parent renders, so <see cref="ParameterDiff.ClassifyCodeSinceTheLastRender"/>
	/// compares them instead of going by reference.
	/// </summary>
	public bool HoldsCode { get; } = Kind == MemberKind.Parameter && TrackedFieldCatalog.IsCodeToRun(ValueType);

	public object? Read(object component) => Field is not null ? Field.GetValue(component) : Property!.GetValue(component);
}

/// <summary>A <c>[Parameter]</c> or cascading parameter the component receives.</summary>
internal sealed record ParameterMember(
	string Name,
	PropertyInfo Property,
	bool IsCascading,
	bool CapturesUnmatchedValues,
	TrackStateAttribute? Track,
	IgnoreStateAttribute? Ignore
)
{
	public object? Read(object component) => Property.GetValue(component);

	/// <summary>Whether <c>[TrackState(TrackCollectionContents = true)]</c> has the tracker compare copies of this value's items.</summary>
	public bool IsComparedByItsItems(object? value) =>
		TrackedFieldCatalog.ModeFor(Track) == ComparisonMode.Collection
		&& !CapturesUnmatchedValues
		&& (value is null || ValueComparer.IsSequence(value.GetType()));
}

/// <summary>The members one component type tracks under one set of options, in the order they're compared.</summary>
internal sealed class FieldPlan(
	TrackedMember[] members,
	ComparisonMode[] modes,
	string[] unobservedFields,
	string[] unobservedServices,
	TrackedMember[] trustedMembers
)
{
	public static FieldPlan Empty { get; } = new([], [], [], [], []);

	public TrackedMember[] Members { get; } = members;

	public ComparisonMode[] Modes { get; } = modes;

	/// <summary>
	/// Fields, properties and parameters that could change without the tracker seeing it: mutable objects it has no full
	/// copy of, and members the options leave out. While there are any, a render can't be called avoidable.
	/// <see cref="RenderEvent.UnobservedFields"/> adds the ones only that render's values give away.
	/// </summary>
	public string[] UnobservedFields { get; } = unobservedFields;

	/// <summary>Injected services that could hold what the component shows. They count like <see cref="UnobservedFields"/>.</summary>
	public string[] UnobservedServices { get; } = unobservedServices;

	/// <summary>
	/// Readonly fields and services that aren't compared, because the type they're declared as can't change. A class that
	/// derives from it can, so the tracker looks at what they hold.
	/// </summary>
	public TrackedMember[] TrustedMembers { get; } = trustedMembers;

	/// <summary>Why the declared type of a member that can't be seen into couldn't be inspected, if that's why.</summary>
	public Exception? LoadFailure { get; init; }

	/// <summary>
	/// Whether a parameter that was replaced is a change. If not, the options leave parameters out, and code that was
	/// replaced is only unseen, whoever did it.
	/// </summary>
	public bool ReportsParameters { get; init; }

	/// <summary>Members marked <c>[IgnoreState]</c> that are compared all the same, for what the parent passes.</summary>
	public string[] IgnoredNames { get; } = [.. members.Where(m => m.Ignore is not null).Select(m => m.DisplayName)];

	/// <summary>Whether any member is compared by its items. Only then can a parameter have copies to settle it by.</summary>
	public bool HasCollections { get; } = modes.Contains(ComparisonMode.Collection);
}

/// <summary>
/// What one component type's state and parameters are, worked out once by reflection and kept for the
/// type's lifetime. It doesn't depend on options: <see cref="GetPlan"/> applies them, and caches the
/// result per options snapshot. Hot Reload clears the catalog, and trackers reset when it changes.
/// </summary>
internal sealed class TrackedFieldCatalog
{
	internal const BindingFlags DeclaredInstanceMembers =
		BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private static ConditionalWeakTable<Type, TrackedFieldCatalog> _catalogs = new();
	private static ConditionalWeakTable<Type, StrongBox<int>> _reportedFailures = new();
	private static int _generation;

	private readonly ConditionalWeakTable<TrackingOptions, FieldPlan> _plansByOptions = new();
	private readonly Dictionary<string, ParameterMember> _parametersByName;

	private TrackedFieldCatalog(Type componentType)
	{
		ComponentType = componentType;
		FriendlyName = TypeNames.Of(componentType);
		IgnoresStateTracking = componentType.GetCustomAttribute<IgnoreStateTrackingAttribute>(inherit: true) is not null;
		StateOptions = componentType.GetCustomAttribute<StateTrackingOptionsAttribute>(inherit: true);

		var hierarchy = GetComponentHierarchy(componentType);
		Members = DiscoverMembers(hierarchy);
		var parameters = DiscoverParameters(hierarchy);
		_parametersByName = parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
		UnmatchedValuesParameter = parameters.FirstOrDefault(p => p.CapturesUnmatchedValues);
	}

	/// <summary>Goes up by one each time Hot Reload changes code, so trackers know to drop their baselines.</summary>
	public static int Generation => Volatile.Read(ref _generation);

	public Type ComponentType { get; }

	/// <summary>The type's name from <see cref="TypeNames"/>, kept because every render of the component reports it.</summary>
	public string FriendlyName { get; }

	public bool IgnoresStateTracking { get; }

	public StateTrackingOptionsAttribute? StateOptions { get; }

	/// <summary>Every member that could hold state, closest type first, before options are applied.</summary>
	public IReadOnlyList<TrackedMember> Members { get; }

	public IReadOnlyCollection<ParameterMember> Parameters => _parametersByName.Values;

	public ParameterMember? UnmatchedValuesParameter { get; }

	public static TrackedFieldCatalog For(Type componentType) =>
		_catalogs.GetValue(componentType, static type => new TrackedFieldCatalog(type));

	/// <summary>Called by .NET Hot Reload after it applies a code change.</summary>
	internal static void ClearCache(Type[]? updatedTypes)
	{
		_ = updatedTypes;

		// Catalogs last, and the generation after them: a new catalog asks ValueComparer what its members' types are like.
		ValueComparer.ClearCache();
		ParameterDiff.ClearCache();
		Interlocked.Exchange(ref _reportedFailures, new ConditionalWeakTable<Type, StrongBox<int>>());
		Interlocked.Exchange(ref _catalogs, new ConditionalWeakTable<Type, TrackedFieldCatalog>());
		Interlocked.Increment(ref _generation);
	}

	public bool TryGetParameter(string name, out ParameterMember parameter) => _parametersByName.TryGetValue(name, out parameter!);

	/// <summary>
	/// Returns true the first time a kind of failure is reported for a component type, and false after that. It doesn't
	/// need the type's catalog, so a type whose catalog can't be built is reported once too.
	/// </summary>
	public static bool TryMarkFailureReported(Type componentType, TrackingFailure failure)
	{
		var reported = _reportedFailures.GetValue(componentType, static _ => new StrongBox<int>());
		var previous = Interlocked.Or(ref reported.Value, (int)failure);
		return (previous & (int)failure) == 0;
	}

	/// <summary>The members this type tracks under these options, worked out once per options snapshot.</summary>
	public FieldPlan GetPlan(TrackingOptions options) => _plansByOptions.GetValue(options, BuildPlan);

	/// <summary>docs/how-it-works.md describes what's compared and what can't be seen. Change both together.</summary>
	private FieldPlan BuildPlan(TrackingOptions options)
	{
		// Compared for what the parent passes, so it's a parameter even if it has a hand-written get and set, which makes
		// it state otherwise, and even if it's marked [IgnoreState], which only leaves out the component's own changes.
		var collections = options.TrackParameterChanges ? Parameters.Where(p => p.IsComparedByItsItems(null)).ToList() : [];
		bool IsComparedByItsItems(TrackedMember member) => collections.Exists(c => member.Holds(c.Property));
		var members = Members.Select(m => IsComparedByItsItems(m) ? m with { Kind = MemberKind.Parameter } : m).ToList();

		var candidates = members.Where(m => m.Ignore is null && !NeverHoldsWhatItShows(m.ValueType)).ToList();
		var stateMembers = candidates.Where(m => m.Kind == MemberKind.State).ToList();
		var parameters = candidates.Where(m => m.Kind == MemberKind.Parameter && !IsUnmatchedValues(m)).ToList();
		var services = candidates.Where(m => m.Kind == MemberKind.InjectedService).ToLookup(CanBeTrusted);

		// A component can assign its own parameters, as two-way binding does, so they're compared between renders like state.
		// With that off, code is only unseen when it was replaced.
		var watchedParameters = options.TrackParameterChanges
			? parameters.Concat(members.Where(m => m.Ignore is not null && IsComparedByItsItems(m)))
			: parameters.Where(p => p.HoldsCode);
		var kept = TrackedState(options, stateMembers)
			.Concat(watchedParameters.Select(p => (Member: p, Mode: ModeFor(p.Track) ?? DefaultModeFor(p.ValueType))))
			.ToArray();

		// Only an immutable type, or a copy of a collection of them, shows every change; anything else can change in place.
		var fullyObserved = kept.Where(k => IsFullyObserved(k.Member, k.Mode)).Select(k => k.Member).ToHashSet();
		var others = stateMembers.Concat(parameters).Where(m => !fullyObserved.Contains(m)).ToLookup(IsImmutableAndNeverReassigned);
		var unobserved = others[false].Select(m => m.DisplayName).ToArray();
		var unobservedServices = services[false].Select(m => m.DisplayName).ToArray();
		var trusted = others[true].Concat(services[true]).Where(m => m.CanHoldASubclass).ToArray();
		var loadFailures = others[false].Concat(services[false]).Select(m => ValueComparer.LoadFailureOf(m.ValueType));

		return kept.Length == 0 && unobserved.Length == 0 && unobservedServices.Length == 0 && trusted.Length == 0
			? FieldPlan.Empty
			: new FieldPlan([.. kept.Select(k => k.Member)], [.. kept.Select(k => k.Mode)], unobserved, unobservedServices, trusted)
			{
				ReportsParameters = options.TrackParameterChanges,
				LoadFailure = loadFailures.FirstOrDefault(failure => failure is not null),
			};
	}

	/// <summary>
	/// Whether a service's declared type can't change. The tracker checks the service itself for a class that can, except
	/// one read through a property (<c>OwningComponentBase</c>'s), which looking would create.
	/// </summary>
	private static bool CanBeTrusted(TrackedMember service) =>
		ValueComparer.CannotChangeInPlace(service.ValueType) && (service.Field is not null || !service.CanHoldASubclass);

	private List<(TrackedMember Member, ComparisonMode Mode)> TrackedState(TrackingOptions options, List<TrackedMember> stateMembers)
	{
		var isStateTrackingOff =
			!options.EnableStateTracking
			|| IgnoresStateTracking
			|| StateOptions?.EnableStateTracking == false
			|| !options.StateTrackedComponents.Allows(ComponentType);
		if (isStateTrackingOff)
			return [];

		// [StateTrackingOptions] values win when the attribute is present: a bool attribute property can't say "not set".
		var autoTrackFields = StateOptions?.AutoTrackFields ?? options.AutoTrackFields;
		var trackInheritedFields = StateOptions?.TrackInheritedFields ?? options.TrackInheritedFields;
		var maxFields = StateOptions is { MaxFields: >= 0 } ? StateOptions.MaxFields : options.MaxTrackedFieldsPerComponent;

		var explicitlyTracked = new List<(TrackedMember Member, ComparisonMode Mode)>();
		var autoTracked = new List<(TrackedMember Member, ComparisonMode Mode)>();
		foreach (var member in stateMembers)
		{
			if (ModeFor(member.Track) is { } mode)
			{
				explicitlyTracked.Add((member, mode));
				continue;
			}

			var isInheritedAndExcluded = member.InheritanceDepth > 0 && !trackInheritedFields;
			if (!autoTrackFields || member.IsReadOnly || isInheritedAndExcluded)
				continue;

			autoTracked.Add((member, IsLateReference(member.ValueType) ? ComparisonMode.LateReference : DefaultModeFor(member.ValueType)));
		}

		return [.. explicitlyTracked.Concat(autoTracked.Take(Math.Max(0, maxFields - explicitlyTracked.Count)))];
	}

	/// <summary>Simple types compare by value. Anything else is tracked by reference: a new instance is a change.</summary>
	private static ComparisonMode DefaultModeFor(Type type) =>
		ValueComparer.IsSimpleType(type) ? ComparisonMode.Value : ComparisonMode.Reference;

	/// <summary>
	/// Whether a parameter is the captured attributes, which aren't in the plan. Blazor builds them afresh on every call, and
	/// the tracker keeps a copy of them itself.
	/// </summary>
	private bool IsUnmatchedValues(TrackedMember parameter) =>
		string.Equals(parameter.DisplayName, UnmatchedValuesParameter?.Name, StringComparison.Ordinal);

	internal static bool IsCodeToRun(Type type) =>
		typeof(Delegate).IsAssignableFrom(type) || typeof(Expression).IsAssignableFrom(type) || ParameterDiff.IsEventCallback(type);

	/// <summary>
	/// Services that never hold what a component shows, so a component that has one can still be judged.
	/// Matched by name, so the library doesn't need their packages. <c>IJSInProcessRuntime</c> isn't one of them: a
	/// component can show what its <c>Invoke</c> returns. Nor is <c>IServiceProvider</c>: it can show any service it gets
	/// from one.
	/// </summary>
	private static readonly HashSet<string> _statelessServiceNames =
	[
		"Blazor.WhyDidYouRender.IRenderTrackingSession",
		"System.Net.Http.HttpClient",
		"System.Net.Http.IHttpClientFactory",
		"Microsoft.Extensions.Localization.IStringLocalizer",
		"Microsoft.Extensions.Localization.IStringLocalizer`1",
		"Microsoft.Extensions.Localization.IStringLocalizerFactory",
		"Microsoft.Extensions.Logging.ILogger",
		"Microsoft.Extensions.Logging.ILogger`1",
		"Microsoft.Extensions.Logging.ILoggerFactory",
		"Microsoft.JSInterop.IJSRuntime",
	];

	/// <summary>A component that hosts its own tracker keeps it in a field; that's no state of the component's.</summary>
	private static bool NeverHoldsWhatItShows(Type type) => type == typeof(ComponentRenderTracker) || IsStatelessService(type);

	/// <summary>An <c>@ref</c>, and what JavaScript interop hands out: Blazor or the component sets them after a render.</summary>
	private static bool IsLateReference(Type type) =>
		typeof(IComponent).IsAssignableFrom(type)
		|| typeof(IJSObjectReference).IsAssignableFrom(type)
		|| (Nullable.GetUnderlyingType(type) ?? type) == typeof(ElementReference)
		|| IsDotNetObjectReference(type);

	internal static bool IsDotNetObjectReference(Type type) =>
		type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DotNetObjectReference<>);

	/// <summary>Found on the open generic type first: the trimmer sees that, and keeps the property.</summary>
	internal static PropertyInfo? ValueOfDotNetObjectReference(Type type) =>
		typeof(DotNetObjectReference<>).GetProperty(nameof(DotNetObjectReference<object>.Value)) is { } value
			? (PropertyInfo)type.GetMemberWithSameMetadataDefinitionAs(value)
			: null;

	private static bool IsStatelessService(Type type)
	{
		var name = type.IsGenericType ? type.GetGenericTypeDefinition().FullName : type.FullName;
		return name is not null && _statelessServiceNames.Contains(name);
	}

	/// <summary>
	/// Whether comparing a member this way sees every change to it. A collection copy holds the elements, not
	/// copies of them, so it only sees changes when the elements can't change in place. This goes by the declared type;
	/// the tracker looks at the value as well when it can be of another class.
	/// </summary>
	private static bool IsFullyObserved(TrackedMember member, ComparisonMode mode) =>
		member.HoldsCode
		|| (
			mode == ComparisonMode.Collection
				? ValueComparer.CollectionCopyShowsEveryChange(member.ValueType)
				: ValueComparer.CannotChangeInPlace(member.ValueType) || member.ValueOfReferenceToItsOwnType is not null
		);

	/// <summary>A readonly field holding an immutable value can never change, so leaving it out hides nothing.</summary>
	private static bool IsImmutableAndNeverReassigned(TrackedMember member) =>
		member.IsReadOnly && ValueComparer.CannotChangeInPlace(member.ValueType);

	/// <summary>How <c>[TrackState]</c> says to compare a member, or null for one without it.</summary>
	internal static ComparisonMode? ModeFor(TrackStateAttribute? track) =>
		track switch
		{
			null => null,
			{ MaxComparisonDepth: 0 } => ComparisonMode.Reference,
			{ TrackCollectionContents: true } => ComparisonMode.Collection,
			_ => ComparisonMode.Value,
		};

	/// <summary>
	/// The component's own type, then each base type, stopping before <see cref="ComponentBase"/> and the library's own
	/// bases. Blazor's other bases are part of it: <see cref="LayoutComponentBase"/> declares a layout's <c>Body</c>.
	/// </summary>
	private static List<Type> GetComponentHierarchy(Type componentType)
	{
		var hierarchy = new List<Type>();
		for (var type = componentType; type is not null && !IsWhereTheWalkStops(type); type = type.BaseType)
			hierarchy.Add(type);
		return hierarchy;
	}

	private static bool IsWhereTheWalkStops(Type type) =>
		type == typeof(object) || type == typeof(ComponentBase) || type.Assembly == typeof(TrackedFieldCatalog).Assembly;

	private static bool IsBlazorBase(Type type) => type.Assembly == typeof(ComponentBase).Assembly;

	private static TrackedMember[] DiscoverMembers(List<Type> hierarchy)
	{
		var members = new List<TrackedMember>();
		for (var depth = 0; depth < hierarchy.Count; depth++)
		{
			var type = hierarchy[depth];
			if (IsBlazorBase(type))
			{
				members.AddRange(DiscoverBlazorBaseMembers(type, depth));
				continue;
			}

			foreach (var field in type.GetFields(DeclaredInstanceMembers))
			{
				var member = ToMember(type, depth, field);
				if (member is not null)
					members.Add(member);
			}

			// A [TrackState] property with no backing field (a computed one) is read through its getter.
			foreach (var property in type.GetProperties(DeclaredInstanceMembers))
			{
				var isComputedAndTracked =
					property.GetCustomAttribute<TrackStateAttribute>() is not null
					&& property.GetIndexParameters().Length == 0
					&& property.CanRead
					&& type.GetField(BackingFieldName(property.Name), DeclaredInstanceMembers) is null;
				if (isComputedAndTracked)
					members.Add(
						new(
							property.Name,
							null,
							property,
							property.PropertyType,
							type,
							depth,
							false,
							property.GetCustomAttribute<TrackStateAttribute>(),
							null
						)
					);
			}
		}

		return DisambiguateNames(members);
	}

	/// <summary>
	/// Only what one of Blazor's own bases lets a component read. The rest is private plumbing (a service scope, an
	/// error count) that the component can't show and nobody can mark <c>[IgnoreState]</c>.
	/// </summary>
	private static IEnumerable<TrackedMember> DiscoverBlazorBaseMembers(Type type, int depth)
	{
		foreach (var field in type.GetFields(DeclaredInstanceMembers))
		{
			var propertyName = TryGetBackingFieldPropertyName(field.Name);
			// Blazor never renders a component after disposing it, so OwningComponentBase.IsDisposed can't show.
			if (propertyName is null or "IsDisposed")
				continue;

			var isReadableByTheComponent = type.GetProperty(propertyName, DeclaredInstanceMembers)?.GetMethod is { IsPrivate: false };
			if (isReadableByTheComponent && ToMember(type, depth, field) is { } member)
				yield return member;
		}

		// OwningComponentBase<TService> hands out its service through a computed property that creates it on first use.
		var ownsAService = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(OwningComponentBase<>);
		if (ownsAService && type.GetProperty("Service", DeclaredInstanceMembers) is { } service)
			yield return new(service.Name, null, service, service.PropertyType, type, depth, true, null, null, MemberKind.InjectedService);
	}

	private static TrackedMember? ToMember(Type declaringType, int depth, FieldInfo field)
	{
		var isCompilerGenerated = field.Name.StartsWith('<');
		if (!isCompilerGenerated)
		{
			return new(
				field.Name,
				field,
				null,
				field.FieldType,
				declaringType,
				depth,
				field.IsInitOnly,
				field.GetCustomAttribute<TrackStateAttribute>(),
				field.GetCustomAttribute<IgnoreStateAttribute>()
			);
		}

		// A primary constructor parameter the class uses after construction is a field too. Blazor fills it with a service,
		// but the class can reassign it, so one holding a plain value is compared like any other field.
		var capturedParameterName = TryGetPrimaryConstructorParameterName(field.Name);
		if (capturedParameterName is not null)
		{
			var isPlainValue = field.FieldType.IsValueType || ValueComparer.IsImmutable(field.FieldType);
			return new(
				capturedParameterName,
				field,
				null,
				field.FieldType,
				declaringType,
				depth,
				field.IsInitOnly,
				null,
				FindIgnoreOnConstructorParameter(declaringType, capturedParameterName),
				isPlainValue ? MemberKind.State : MemberKind.InjectedService
			);
		}

		// Auto-property backing fields are shown under the property's name.
		var propertyName = TryGetBackingFieldPropertyName(field.Name);
		var property = propertyName is null ? null : declaringType.GetProperty(propertyName, DeclaredInstanceMembers);
		if (property is null)
			return null;

		var kind =
			IsParameter(property) ? MemberKind.Parameter
			: property.GetCustomAttribute<InjectAttribute>() is not null ? MemberKind.InjectedService
			: MemberKind.State;
		return new(
			property.Name,
			field,
			null,
			field.FieldType,
			declaringType,
			depth,
			field.IsInitOnly,
			property.GetCustomAttribute<TrackStateAttribute>() ?? field.GetCustomAttribute<TrackStateAttribute>(),
			property.GetCustomAttribute<IgnoreStateAttribute>() ?? field.GetCustomAttribute<IgnoreStateAttribute>(),
			kind
		);
	}

	/// <summary>
	/// The compiler doesn't copy a parameter's attributes to the field that captures it, or say which constructor is the
	/// primary one. So the mark counts only when every constructor with a parameter of that name has it.
	/// </summary>
	private static IgnoreStateAttribute? FindIgnoreOnConstructorParameter(Type declaringType, string parameterName)
	{
		var marks = declaringType
			.GetConstructors(DeclaredInstanceMembers)
			.SelectMany(constructor => constructor.GetParameters())
			.Where(parameter => parameter.Name == parameterName)
			.Select(parameter => parameter.GetCustomAttribute<IgnoreStateAttribute>())
			.ToList();
		return marks.Contains(null) ? null : marks.FirstOrDefault();
	}

	/// <summary>
	/// Gives each member a name of its own, since the tracker looks them up by it. Two base types can have the same name
	/// too, in different namespaces say, so what's still the same after the type's name is numbered.
	/// </summary>
	private static TrackedMember[] DisambiguateNames(List<TrackedMember> members)
	{
		var duplicates = members.GroupBy(m => m.DisplayName).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
		var timesUsed = new Dictionary<string, int>();
		return [.. members.Select(m => m with { DisplayName = NumberIfUsed(WithTypeIfShared(m)) })];

		string WithTypeIfShared(TrackedMember member) =>
			duplicates.Contains(member.DisplayName) && member.InheritanceDepth > 0
				? $"{TypeNames.Of(member.DeclaringType)}.{member.DisplayName}"
				: member.DisplayName;

		string NumberIfUsed(string name)
		{
			var count = timesUsed[name] = timesUsed.GetValueOrDefault(name) + 1;
			return count == 1 ? name : $"{name} ({count})";
		}
	}

	private static List<ParameterMember> DiscoverParameters(List<Type> hierarchy)
	{
		var parameters = new List<ParameterMember>();
		foreach (var type in hierarchy)
		{
			foreach (var property in type.GetProperties(DeclaredInstanceMembers))
			{
				var parameter = property.GetCustomAttribute<ParameterAttribute>();
				var isCascading = property.GetCustomAttribute<CascadingParameterAttributeBase>() is not null;
				var isAlreadyFound = parameters.Exists(p => string.Equals(p.Name, property.Name, StringComparison.OrdinalIgnoreCase));
				if ((parameter is not null || isCascading) && !isAlreadyFound)
					parameters.Add(
						new(
							property.Name,
							property,
							isCascading,
							parameter?.CaptureUnmatchedValues == true,
							property.GetCustomAttribute<TrackStateAttribute>(),
							property.GetCustomAttribute<IgnoreStateAttribute>()
						)
					);
			}
		}

		return parameters;
	}

	private static bool IsParameter(PropertyInfo property) =>
		property.GetCustomAttribute<ParameterAttribute>() is not null
		|| property.GetCustomAttribute<CascadingParameterAttributeBase>() is not null;

	/// <summary>An indexer can have the same name, so it only looks for one without arguments.</summary>
	internal static PropertyInfo? FindDeclaredProperty(Type type, string name) =>
		type.GetProperty(name, DeclaredInstanceMembers, null, null, Type.EmptyTypes, null);

	internal static string BackingFieldName(string propertyName) => $"<{propertyName}>k__BackingField";

	/// <summary>The C# compiler names the field that holds a captured primary constructor parameter <c>&lt;name&gt;P</c>.</summary>
	private static string? TryGetPrimaryConstructorParameterName(string fieldName)
	{
		var isCapturedParameter = fieldName.Length > 3 && fieldName[0] == '<' && fieldName.EndsWith(">P", StringComparison.Ordinal);
		return isCapturedParameter ? fieldName[1..^2] : null;
	}

	private static string? TryGetBackingFieldPropertyName(string fieldName)
	{
		const string suffix = ">k__BackingField";
		var isBackingField = fieldName.Length > suffix.Length + 1 && fieldName.EndsWith(suffix, StringComparison.Ordinal);
		return isBackingField ? fieldName[1..^suffix.Length] : null;
	}
}
