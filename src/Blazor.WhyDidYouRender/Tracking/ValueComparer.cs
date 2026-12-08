using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Implementation;
using ValuePair = (object Previous, object Current);
using AttributePair = System.Collections.Generic.KeyValuePair<string, object?>;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>How a tracked value is compared between two renders.</summary>
internal enum ComparisonMode
{
	/// <summary>Same instance or not. The default for reference types: a new instance is a change.</summary>
	Reference,

	/// <summary>
	/// Equal by value: <see cref="IEquatable{T}"/>, records, or an <c>Equals</c> override. An immutable type must
	/// also hold the same in every field, since its <c>Equals</c> may compare fewer.
	/// </summary>
	Value,

	/// <summary>Element by element. The elements are copied when the value is captured, so in-place changes show up.</summary>
	Collection,

	/// <summary>
	/// Same instance or not (an element by value), for references that are set once there's a first render to refer to.
	/// Most components don't show that one arrived, but one can, so <see cref="ComponentRenderTracker"/> calls that
	/// unseen instead of a change.
	/// </summary>
	LateReference,
}

/// <summary>
/// A collection's elements, copied when a render was captured. Comparing two of these finds in-place
/// changes that comparing the collection itself never could, since it's the same instance both times.
/// </summary>
/// <param name="Items">The copied elements, up to the item cap.</param>
/// <param name="Count">The collection's full count, which can be more than <paramref name="Items"/> holds.</param>
internal sealed record CollectionSnapshot(object?[] Items, int Count)
{
	public bool IsTruncated => Count > Items.Length;

	/// <summary>Whether the collection can hold more than its items, like a page's total count, which this has no copy of.</summary>
	public bool HasOtherState { get; init; }

	/// <summary>Whether an item can change in place. This holds the item itself, so it would look the same.</summary>
	public bool HasMutableItems { get; init; }

	/// <summary>Why the first item that counts as mutable couldn't be inspected, if that's why it does.</summary>
	public Exception? LoadFailure { get; init; }

	public bool ShowsEveryChange => !IsTruncated && !HasOtherState && !HasMutableItems;
}

/// <summary>
/// Compares the values of tracked state and parameters between renders, copies collections to compare them by their
/// items, and says which types can't change in place. <see cref="ParameterDiff"/> compares the parameters that are code
/// to run itself: handlers, event callbacks, render fragments and expressions.
/// </summary>
internal static class ValueComparer
{
	/// <summary>Collections bigger than this are compared on their count and first this-many elements.</summary>
	public const int MaxCollectionItems = 1_000;

	private const string ImmutableCollectionsNamespace = "System.Collections.Immutable";

	private static TypeCaches _caches = new();

	/// <summary>
	/// What's been worked out about each type. Hot Reload replaces all of it at once, so a thread still working from the
	/// old code can only leave its answer in the old caches.
	/// </summary>
	private sealed class TypeCaches
	{
		public readonly ConditionalWeakTable<Type, Func<object, object, bool>> ValueEquality = new();
		public readonly ConditionalWeakTable<Type, StrongBox<FieldInfo[]?>> FieldsToCompare = new();
		public readonly ConditionalWeakTable<Type, StrongBox<Func<object, int>?>> CountReader = new();
		public readonly ConditionalWeakTable<Type, StrongBox<FieldInfo[]?>> WrappedCollections = new();
		public readonly ConditionalWeakTable<Type, StrongBox<(bool AsDeclared, bool ForCertain, Exception? LoadFailure)>> IsImmutable =
			new();
		public readonly ConditionalWeakTable<Type, StrongBox<bool>> CopyShowsEveryChange = new();
	}

	/// <summary>Forgets every type, after Hot Reload changed some.</summary>
	public static void ClearCache() => Interlocked.Exchange(ref _caches, new());

	/// <summary>
	/// Types compared by value with no opt-in: they can't change without being replaced, and a replacement
	/// with an equal value isn't a real change.
	/// </summary>
	public static bool IsSimpleType(Type type)
	{
		var underlying = Nullable.GetUnderlyingType(type) ?? type;
		return underlying.IsPrimitive
			|| underlying.IsEnum
			|| underlying == typeof(string)
			|| underlying == typeof(decimal)
			|| underlying == typeof(DateTime)
			|| underlying == typeof(DateTimeOffset)
			|| underlying == typeof(DateOnly)
			|| underlying == typeof(TimeOnly)
			|| underlying == typeof(TimeSpan)
			|| underlying == typeof(Guid);
	}

	/// <summary>
	/// Whether a value of this type can't change without being replaced, as far as the types its members are declared as
	/// say. One declared as a class that isn't sealed can hold an object that changes in place, so only
	/// <see cref="CannotChangeInPlace"/> is enough to call a render avoidable. True for simple types, delegates,
	/// <see cref="Type"/>, <see cref="Uri"/>, <see cref="Version"/>, references to elements and asynchronous ones to
	/// JavaScript objects, the System.Collections.Immutable collections, and types whose fields are all immutable and (for
	/// classes) readonly, such as a positional record of simple values. A record or class with a settable member, an array
	/// or <see cref="object"/> is mutable: it can change in place, and nothing short of a deep copy would see it.
	/// </summary>
	public static bool IsImmutable(Type type) => Immutability(type).AsDeclared;

	/// <summary>
	/// Whether an object of exactly this type can't change without being replaced: it's <see cref="IsImmutable"/>, and
	/// nothing it holds is declared as a class something mutable could derive from. Pass the object's own type. A member's
	/// declared type only settles it if <see cref="CanBeDerivedFrom"/> is false.
	/// </summary>
	public static bool CannotChangeInPlace(Type runtimeType) => Immutability(runtimeType).ForCertain;

	/// <summary>Whether a value declared as this type can be of another class, which can change in place even if this one can't.</summary>
	public static bool CanBeDerivedFrom(Type declaredType) =>
		declaredType.IsClass && !declaredType.IsSealed && !IsKnownImmutable(declaredType);

	/// <summary>
	/// Why a type couldn't be inspected, or null if it could. Something it holds is declared as a type that can't be loaded,
	/// because its assembly wasn't deployed, say. It could hold anything then, so it counts as one that changes in place.
	/// </summary>
	public static Exception? LoadFailureOf(Type type) => Immutability(type).LoadFailure;

	private static (bool AsDeclared, bool ForCertain, Exception? LoadFailure) Immutability(Type type) =>
		_caches.IsImmutable.GetValue(type, static t => new(InspectImmutability(t))).Value;

	/// <summary>The cache keeps a failure like any other answer, so it isn't thrown again at every render.</summary>
	private static (bool AsDeclared, bool ForCertain, Exception? LoadFailure) InspectImmutability(Type type)
	{
		try
		{
			return (
				ComputeIsImmutable(type, trustsDeclaredTypes: true, []),
				ComputeIsImmutable(type, trustsDeclaredTypes: false, []),
				null
			);
		}
		catch (Exception exception) when (IsLoadFailure(exception))
		{
			return (false, false, exception);
		}
	}

	/// <summary>
	/// What reflection throws for a type that can't be loaded. Anything else is a bug here, or reflection that can't be
	/// trusted at all, which <see cref="FieldVisibility"/> has to hear about, so it isn't taken for an answer.
	/// </summary>
	private static bool IsLoadFailure(Exception exception) =>
		exception is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException;

	private static bool ComputeIsImmutable(Type type, bool trustsDeclaredTypes, HashSet<Type> visiting)
	{
		bool IsHeldImmutable(Type declaredType) =>
			(trustsDeclaredTypes || !CanBeDerivedFrom(declaredType)) && ComputeIsImmutable(declaredType, trustsDeclaredTypes, visiting);

		// Builders and enumerators report their outer type's namespace, and they change in place.
		var isImmutableCollectionInternals = type.IsNested && type.Namespace == ImmutableCollectionsNamespace;
		if (isImmutableCollectionInternals)
			return false;

		if (IsKnownImmutable(type))
		{
			// An immutable list can still hold objects that change in place. A delegate only takes or returns them.
			var isDelegate = typeof(Delegate).IsAssignableFrom(type);
			return !type.IsGenericType
				|| type.GetGenericArguments()
					.All(argument =>
						isDelegate ? ComputeIsImmutable(argument, trustsDeclaredTypes: true, [.. visiting]) : IsHeldImmutable(argument)
					);
		}

		var couldHoldAnything =
			type == typeof(object) || type.IsInterface || type.IsArray || (type.IsAbstract && !type.IsSealed) || type.IsPointer;
		if (couldHoldAnything)
			return false;

		// A type that contains itself (a linked node, say) is judged by its other fields.
		if (!visiting.Add(type))
			return true;

		foreach (var field in InstanceFields(type))
		{
			// A struct is copied when it's captured, so its own fields can be settable; a class's can't.
			var canBeReassignedInPlace = !type.IsValueType && !field.IsInitOnly;
			if (canBeReassignedInPlace || !IsHeldImmutable(field.FieldType))
				return false;
		}

		return true;
	}

	/// <summary>Immutable types judged by what they are, not by their fields.</summary>
	private static bool IsKnownImmutable(Type type) =>
		IsSimpleType(type)
		|| typeof(Delegate).IsAssignableFrom(type)
		|| typeof(Type).IsAssignableFrom(type)
		|| type == typeof(Uri)
		|| type == typeof(Version)
		|| type == typeof(Half)
		|| type == typeof(ElementReference)
		|| IsAsyncJavaScriptObject(type)
		|| IsImmutableCollection(type);

	/// <summary>
	/// References to JavaScript objects a component can't read while it renders, since every call is asynchronous. Pass the
	/// declared type: in WebAssembly the object behind one is always in-process, and only a member declared that way can
	/// show what <c>Invoke</c> returns. A class of the app's can hold anything, so it isn't one either.
	/// </summary>
	public static bool IsAsyncJavaScriptObject(Type declaredType) =>
		declaredType == typeof(IJSObjectReference) || declaredType == typeof(JSObjectReference);

	/// <summary>Every instance field of a type and its base types, private ones included.</summary>
	private static IEnumerable<FieldInfo> InstanceFields(Type type)
	{
		for (var current = type; current is not null; current = current.BaseType)
		{
			foreach (var field in DeclaredMembers.Fields(current))
				yield return field;
		}
	}

	private static bool IsImmutableCollection(Type type) => type.Namespace == ImmutableCollectionsNamespace && !type.IsInterface;

	/// <summary>
	/// Whether a copy of a collection of this type shows every change to it: <see cref="Capture"/> copies it (it's
	/// materialized, not a lazy sequence) and its elements can't change in place. The copy holds the elements
	/// themselves, so a mutable element changed in place looks the same, and so does an element type it can't
	/// know, as in a non-generic collection. The collection at hand can hold more than its items, and an item can be of a
	/// mutable class derived from the element type. The copy says so then
	/// (<see cref="CollectionSnapshot.ShowsEveryChange"/>). A type that's no sequence at all isn't copied but compared by
	/// value, so it only has to be immutable.
	/// </summary>
	public static bool CollectionCopyShowsEveryChange(Type collectionType) =>
		_caches.CopyShowsEveryChange.GetValue(collectionType, static t => new(ComputeCollectionCopyShowsEveryChange(t))).Value;

	private static bool ComputeCollectionCopyShowsEveryChange(Type type)
	{
		if (!IsSequence(type))
			return CannotChangeInPlace(type);
		if (type.IsArray)
			return CannotChangeInPlace(type.GetElementType()!);

		var isMaterialized = typeof(ICollection).IsAssignableFrom(type) || CountedItemType(type) is not null;
		var elementTypes = ItemTypes(type, typeof(IEnumerable<>)).ToList();
		return isMaterialized && elementTypes.Count > 0 && elementTypes.All(CannotChangeInPlace);
	}

	/// <summary>The <c>T</c> of the <see cref="ICollection{T}"/> or <see cref="IReadOnlyCollection{T}"/> a type is, or null if it's neither.</summary>
	private static Type? CountedItemType(Type type) =>
		ItemTypes(type, typeof(ICollection<>), typeof(IReadOnlyCollection<>)).FirstOrDefault();

	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2070",
		Justification = "The callers name the interfaces, so the trimmer keeps them on every class that's created."
	)]
	private static IEnumerable<Type> ItemTypes(Type type, params Type[] interfaces) =>
		type.GetInterfaces()
			.Append(type)
			.Where(t => t.IsGenericType && interfaces.Contains(t.GetGenericTypeDefinition()))
			.Select(t => t.GetGenericArguments()[0]);

	/// <summary>Whether <see cref="ComparisonMode.Collection"/> treats a type as a collection, or a lazy sequence. A string is a value.</summary>
	public static bool IsSequence(Type type) => typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string);

	/// <summary>
	/// Prepares a value to be kept for the next render's comparison. Only <see cref="ComparisonMode.Collection"/>
	/// copies anything, and only from materialized collections (<see cref="ICollection"/>,
	/// <see cref="ICollection{T}"/>, <see cref="IReadOnlyCollection{T}"/>). A lazy sequence or an
	/// <c>IQueryable</c> is never enumerated, since that could re-run a query on every render.
	/// </summary>
	/// <exception cref="InvalidOperationException">The collection changed while it was being copied.</exception>
	public static object? Capture(object? value, ComparisonMode mode)
	{
		var isCopied = mode == ComparisonMode.Collection && value is not null && IsSequence(value.GetType());
		var readCount = isCopied ? CountReaderFor(value!.GetType()) : null;
		if (readCount is null)
			return value;

		var hasOtherState = HasStateBesidesItsItems(value!);
		var hasMutableItems = false;
		Exception? loadFailure = null;
		var items = new List<object?>();
		foreach (var item in (IEnumerable)value!)
		{
			// The collection's own count stands in for the rest, so a million items cost no more than the cap. A copy
			// that stopped here is truncated whatever that count says, since a wrong one mustn't pass it off as whole.
			var isPastTheCap = items.Count == MaxCollectionItems;
			if (isPastTheCap)
				return new CollectionSnapshot([.. items], Math.Max(readCount(value!), MaxCollectionItems + 1))
				{
					HasOtherState = hasOtherState,
					LoadFailure = loadFailure,
				};
			items.Add(item);
			if (hasMutableItems || item is null || CannotChangeInPlace(item.GetType()))
				continue;

			hasMutableItems = true;
			loadFailure = LoadFailureOf(item.GetType());
		}

		return new CollectionSnapshot([.. items], items.Count)
		{
			HasOtherState = hasOtherState,
			HasMutableItems = hasMutableItems,
			LoadFailure = loadFailure,
		};
	}

	/// <summary>
	/// Copies captured attributes, in their order. Null if a copy wouldn't show every change to the set: for a lazy
	/// sequence, which isn't enumerated, and for an object that can hold more than its pairs.
	/// </summary>
	public static AttributePair[]? CopyAttributes(object attributes)
	{
		var isMaterialized = attributes is ICollection<AttributePair> or IReadOnlyCollection<AttributePair>;
		return isMaterialized && !HasStateBesidesItsItems(attributes) ? ((IEnumerable<AttributePair>)attributes).ToArray() : null;
	}

	/// <summary>
	/// Whether a collection can hold something its items don't show: any field that isn't declared by a plain collection,
	/// which has a comparer or spare capacity at most. One that derives from a wrapper such as <c>Collection&lt;T&gt;</c> without
	/// adding a field can still hand on what the collection it wraps holds.
	/// </summary>
	private static bool HasStateBesidesItsItems(object collection)
	{
		var wrapped = _caches.WrappedCollections.GetValue(collection.GetType(), static t => new(FindWrappedCollections(t))).Value;
		return wrapped is null || Array.Exists(wrapped, field => field.GetValue(collection) is { } inner && HasStateBesidesItsItems(inner));
	}

	/// <summary>The fields a class of the app's can reach a wrapped collection through, or null if the type has fields of its own.</summary>
	private static FieldInfo[]? FindWrappedCollections(Type type)
	{
		if (type.IsArray || IsPlainCollection(type))
			return [];

		var fields = InstanceFields(type).ToList();
		return fields.TrueForAll(field => IsPlainCollection(field.DeclaringType!))
			? [.. fields.Where(field => field.FieldType.IsInterface && IsSequence(field.FieldType))]
			: null;
	}

	/// <summary>
	/// A collection from <c>System.Collections</c> or a namespace under it, or a list the compiler makes for a
	/// <c>[1, 2]</c> assigned to a read-only interface. A <see cref="BlockingCollection{T}"/> isn't plain: it also says
	/// whether adding to it is completed.
	/// </summary>
	private static bool IsPlainCollection(Type type)
	{
		if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(BlockingCollection<>))
			return false;

		var isFromDotNet =
			type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true
			&& type.Assembly.GetName().Name?.StartsWith("System.", StringComparison.Ordinal) == true;
		return isFromDotNet || type.Name.StartsWith("<>z__ReadOnly", StringComparison.Ordinal);
	}

	/// <summary>Whether two captured values are the same for the purposes of deciding whether a render was needed.</summary>
	public static bool AreEqual(object? previous, object? current, ComparisonMode mode)
	{
		if (ReferenceEquals(previous, current))
			return true;
		if (previous is null || current is null)
			return false;

		if (previous is CollectionSnapshot previousItems && current is CollectionSnapshot currentItems)
			return AreSameElements(previousItems, currentItems);

		// Boxed value types are never the same reference, so compare them by value whatever the mode.
		var isValueType = previous.GetType().IsValueType;
		if (mode is ComparisonMode.Reference or ComparisonMode.LateReference && !isValueType)
			return false;

		if (previous.GetType() != current.GetType() || !HasValueEquality(previous, current))
			return false;

		// Equals may compare fewer members than the component shows, and a record's generated one asks each member's
		// own Equals. A mutable type isn't looked into, so equal stays equal here: for a parameter, ParameterDiff then
		// says it can't be compared; tracked state and collections are judged by their declared type instead.
		var canCompareFields = FieldsToCompare(previous.GetType()) is not null && IsImmutable(previous.GetType());
		return !canCompareFields || HoldTheSame(previous, current);
	}

	/// <summary>
	/// Whether two equal values hold the same in every field, all the way down. It keeps its own stack, and compares
	/// each pair once, so neither a long chain nor objects that refer back to each other can overflow the real one.
	/// </summary>
	private static bool HoldTheSame(object previous, object current)
	{
		FieldWalk? walk = null;
		ValuePair pair = (previous, current);
		do
		{
			if (!FieldsHoldTheSame(pair.Previous, pair.Current, ref walk))
				return false;
		} while (walk is not null && walk.Pending.TryPop(out pair));

		return true;
	}

	private static bool FieldsHoldTheSame(object previous, object current, ref FieldWalk? walk)
	{
		foreach (var field in FieldsToCompare(previous.GetType())!)
		{
			var previousValue = field.GetValue(previous);
			var currentValue = field.GetValue(current);
			if (ReferenceEquals(previousValue, currentValue))
				continue;
			if (previousValue is null || currentValue is null || previousValue.GetType() != currentValue.GetType())
				return false;

			var type = previousValue.GetType();
			var isSettledByItsOwnEquality = FieldsToCompare(type) is null;
			if (!isSettledByItsOwnEquality && !type.IsValueType)
			{
				walk ??= new();
				if (walk.Seen.Add((previousValue, currentValue)))
					walk.Pending.Push((previousValue, currentValue));
				continue;
			}

			// A struct can't contain itself, so this only recurses as deep as the types nest.
			var isSame = isSettledByItsOwnEquality
				? HasValueEquality(previousValue, currentValue)
				: FieldsHoldTheSame(previousValue, currentValue, ref walk);
			if (!isSame)
				return false;
		}

		return true;
	}

	/// <summary>The nested objects still to compare. Most values have none, so it's only created for one that does.</summary>
	private sealed class FieldWalk
	{
		private static readonly IEqualityComparer<ValuePair> _sameInstances = EqualityComparer<ValuePair>.Create(
			static (x, y) => ReferenceEquals(x.Previous, y.Previous) && ReferenceEquals(x.Current, y.Current),
			static pair => HashCode.Combine(RuntimeHelpers.GetHashCode(pair.Previous), RuntimeHelpers.GetHashCode(pair.Current))
		);

		public HashSet<ValuePair> Seen { get; } = new(_sameInstances);

		public Stack<ValuePair> Pending { get; } = new();
	}

	/// <summary>
	/// The fields to compare a type by, or null for one its own equality settles: a known immutable type, one with no
	/// value equality, where only the same instance is equal, or one with a field that can't be read, which is never
	/// called unchanged.
	/// </summary>
	private static FieldInfo[]? FieldsToCompare(Type type) =>
		_caches
			.FieldsToCompare.GetValue(
				type,
				static t => new(IsKnownImmutable(t) || !DefinesValueEquality(t) ? null : ReadableFieldsOrNull(t))
			)
			.Value;

	/// <summary>
	/// Asks for every field's type, since reading the field would throw at each comparison if it can't be loaded.
	/// <see cref="LoadFailureOf"/> doesn't say: it stops at the first field that shows the type can change.
	/// </summary>
	private static FieldInfo[]? ReadableFieldsOrNull(Type type)
	{
		try
		{
			return [.. InstanceFields(type).Where(field => field.FieldType is not null)];
		}
		catch (Exception exception) when (IsLoadFailure(exception))
		{
			return null;
		}
	}

	private static bool AreSameElements(CollectionSnapshot previous, CollectionSnapshot current)
	{
		if (previous.Count != current.Count || previous.Items.Length != current.Items.Length)
			return false;

		for (var i = 0; i < previous.Items.Length; i++)
		{
			if (!AreEqual(previous.Items[i], current.Items[i], ComparisonMode.Value))
				return false;
		}

		return true;
	}

	private static bool HasValueEquality(object previous, object current) =>
		_caches.ValueEquality.GetValue(previous.GetType(), CreateValueEquality)(previous, current);

	/// <summary>
	/// Builds the equality check for a type once, so calling it never goes through reflection.
	/// <see cref="IEquatable{T}"/> wins, then an <c>Equals</c> override, then reference equality. The types whose
	/// <c>Equals</c> ignores something they print are compared exactly instead.
	/// </summary>
	private static Func<object, object, bool> CreateValueEquality(Type type)
	{
		// A decimal's bits hold its scale, which tells 1.5 from 1.50.
		if (type == typeof(decimal))
			return static (a, b) => Unsafe.BitCast<decimal, UInt128>((decimal)a) == Unsafe.BitCast<decimal, UInt128>((decimal)b);
		if (type == typeof(double))
			return AreSameNumber<double>;
		if (type == typeof(float))
			return AreSameNumber<float>;
		if (type == typeof(Half))
			return AreSameNumber<Half>;
		if (type == typeof(DateTime))
			return static (a, b) => (DateTime)a == (DateTime)b && ((DateTime)a).Kind == ((DateTime)b).Kind;
		if (type == typeof(DateTimeOffset))
			return static (a, b) => ((DateTimeOffset)a).EqualsExact((DateTimeOffset)b);
		if (type == typeof(Uri))
			return static (a, b) => a.Equals(b) && ((Uri)a).OriginalString == ((Uri)b).OriginalString;

		if (ImplementsEquatable(type))
		{
			var create = typeof(ValueComparer).GetMethod(nameof(CreateEquatableEquality), BindingFlags.NonPublic | BindingFlags.Static)!;
			return (Func<object, object, bool>)create.MakeGenericMethod(type).Invoke(null, null)!;
		}

		return DefinesValueEquality(type) ? static (a, b) => a.Equals(b) : static (a, b) => ReferenceEquals(a, b);
	}

	/// <summary>Tells 0 from -0. Every NaN is the same: they all print alike.</summary>
	private static bool AreSameNumber<T>(object previous, object current)
		where T : IFloatingPointIeee754<T>
	{
		var (a, b) = ((T)previous, (T)current);
		return a.Equals(b) && (T.IsNaN(a) || T.IsNegative(a) == T.IsNegative(b));
	}

	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2070",
		Justification = "The comparer calls Equals, so the trimmer keeps the override of every class that's created."
	)]
	private static bool DefinesValueEquality(Type type) =>
		ImplementsEquatable(type) || type.GetMethod(nameof(Equals), [typeof(object)])?.DeclaringType != typeof(object);

	private static bool ImplementsEquatable(Type type) => typeof(IEquatable<>).MakeGenericType(type).IsAssignableFrom(type);

	private static Func<object, object, bool> CreateEquatableEquality<T>()
	{
		var comparer = EqualityComparer<T>.Default;
		return (a, b) => comparer.Equals((T)a, (T)b);
	}

	/// <summary>
	/// Reads a materialized collection's count without enumerating it, or null for a type that isn't one
	/// (<see cref="ICollection"/>, <see cref="ICollection{T}"/> or <see cref="IReadOnlyCollection{T}"/>).
	/// </summary>
	private static Func<object, int>? CountReaderFor(Type type) =>
		_caches.CountReader.GetValue(type, static t => new(CreateCountReader(t))).Value;

	private static Func<object, int>? CreateCountReader(Type type)
	{
		if (typeof(ICollection).IsAssignableFrom(type))
			return static collection => ((ICollection)collection).Count;

		if (CountedItemType(type) is not { } itemType)
			return null;

		var create = typeof(ValueComparer).GetMethod(nameof(CreateGenericCountReader), BindingFlags.NonPublic | BindingFlags.Static)!;
		return (Func<object, int>)create.MakeGenericMethod(itemType).Invoke(null, null)!;
	}

	private static Func<object, int> CreateGenericCountReader<T>() =>
		static collection => collection is ICollection<T> mutable ? mutable.Count : ((IReadOnlyCollection<T>)collection).Count;
}
