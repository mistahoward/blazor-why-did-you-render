using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>How a tracked value is compared between two renders.</summary>
internal enum ComparisonMode
{
	/// <summary>Same instance or not. The default for reference types: a new instance is a change.</summary>
	Reference,

	/// <summary>Equal by value: <see cref="IEquatable{T}"/>, records, or an <c>Equals</c> override.</summary>
	Value,

	/// <summary>Element by element. The elements are copied when the value is captured, so in-place changes show up.</summary>
	Collection,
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
}

/// <summary>
/// The library's only equality code: how tracked state and parameters are compared between renders.
/// </summary>
internal static class ValueComparer
{
	/// <summary>Collections bigger than this are compared on their count and first this-many elements.</summary>
	public const int MaxCollectionItems = 1_000;

	private const string ImmutableCollectionsNamespace = "System.Collections.Immutable";

	private static readonly ConditionalWeakTable<Type, Func<object, object, bool>> _valueEqualityByType = new();
	private static readonly ConditionalWeakTable<Type, StrongBox<Func<object, int>?>> _countReaderByType = new();
	private static readonly ConditionalWeakTable<Type, StrongBox<bool>> _isImmutableByType = new();
	private static readonly ConditionalWeakTable<Type, StrongBox<bool>> _copyShowsEveryChangeByType = new();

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
	/// Whether a value of this type can't change without being replaced, so comparing it by reference sees
	/// every change. True for simple types, delegates, <see cref="Type"/>, <see cref="Uri"/>,
	/// <see cref="Version"/>, the System.Collections.Immutable collections, and types whose fields are all
	/// immutable and (for classes) readonly, such as a positional record of simple values. A record or class
	/// with a settable member, an array or <see cref="object"/> is mutable: it can change in place, and
	/// nothing short of a deep copy would see it.
	/// </summary>
	public static bool IsImmutable(Type type) => _isImmutableByType.GetValue(type, static t => new(ComputeIsImmutable(t, []))).Value;

	private static bool ComputeIsImmutable(Type type, HashSet<Type> visiting)
	{
		// Builders and enumerators report their outer type's namespace, and they change in place.
		var isImmutableCollectionInternals = type.IsNested && type.Namespace == ImmutableCollectionsNamespace;
		if (isImmutableCollectionInternals)
			return false;

		var isKnownImmutable =
			IsSimpleType(type)
			|| typeof(Delegate).IsAssignableFrom(type)
			|| typeof(Type).IsAssignableFrom(type)
			|| type == typeof(Uri)
			|| type == typeof(Version)
			|| IsImmutableCollection(type);
		if (isKnownImmutable)
		{
			// An immutable list can still hold objects that change in place.
			return !type.IsGenericType || type.GetGenericArguments().All(argument => ComputeIsImmutable(argument, visiting));
		}

		var couldHoldAnything =
			type == typeof(object) || type.IsInterface || type.IsArray || (type.IsAbstract && !type.IsSealed) || type.IsPointer;
		if (couldHoldAnything)
			return false;

		// A type that contains itself (a linked node, say) is judged by its other fields.
		if (!visiting.Add(type))
			return true;

		for (
			var current = type;
			current is not null && current != typeof(object) && current != typeof(ValueType);
			current = current.BaseType
		)
		{
			foreach (
				var field in current.GetFields(
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
				)
			)
			{
				// A struct is copied when it's captured, so its own fields can be settable; a class's can't.
				var canBeReassignedInPlace = !type.IsValueType && !field.IsInitOnly;
				if (canBeReassignedInPlace || !ComputeIsImmutable(field.FieldType, visiting))
					return false;
			}
		}

		return true;
	}

	private static bool IsImmutableCollection(Type type) => type.Namespace == ImmutableCollectionsNamespace && !type.IsInterface;

	/// <summary>
	/// Whether a copy of a collection of this type shows every change to it: <see cref="Capture"/> copies it (it's
	/// materialized, not a lazy sequence) and its elements can't change in place. The copy holds the elements
	/// themselves, so a mutable element changed in place looks the same, and so does an element type it can't
	/// know, as in a non-generic collection.
	/// </summary>
	public static bool CollectionCopyShowsEveryChange(Type collectionType) =>
		_copyShowsEveryChangeByType.GetValue(collectionType, static t => new(ComputeCollectionCopyShowsEveryChange(t))).Value;

	private static bool ComputeCollectionCopyShowsEveryChange(Type type)
	{
		if (type.IsArray)
			return IsImmutable(type.GetElementType()!);

		var genericInterfaces = type.GetInterfaces().Append(type).Where(t => t.IsGenericType).ToList();
		bool IsA(Type candidate, Type definition) => candidate.GetGenericTypeDefinition() == definition;
		var isMaterialized =
			typeof(ICollection).IsAssignableFrom(type)
			|| genericInterfaces.Any(t => IsA(t, typeof(ICollection<>)) || IsA(t, typeof(IReadOnlyCollection<>)));
		var elementTypes = genericInterfaces.Where(t => IsA(t, typeof(IEnumerable<>))).Select(t => t.GetGenericArguments()[0]).ToList();
		return isMaterialized && elementTypes.Count > 0 && elementTypes.All(IsImmutable);
	}

	/// <summary>
	/// Prepares a value to be kept for the next render's comparison. Only <see cref="ComparisonMode.Collection"/>
	/// copies anything, and only from materialized collections (<see cref="ICollection"/>,
	/// <see cref="ICollection{T}"/>, <see cref="IReadOnlyCollection{T}"/>). A lazy sequence or an
	/// <c>IQueryable</c> is never enumerated, since that could re-run a query on every render.
	/// </summary>
	/// <exception cref="InvalidOperationException">The collection changed while it was being copied.</exception>
	public static object? Capture(object? value, ComparisonMode mode)
	{
		var readCount = mode == ComparisonMode.Collection && value is IEnumerable and not string ? CountReaderFor(value.GetType()) : null;
		if (readCount is null)
			return value;

		var items = new List<object?>();
		foreach (var item in (IEnumerable)value!)
		{
			// The collection's own count stands in for the rest, so a million items cost no more than the cap. A copy
			// that stopped here is truncated whatever that count says, since a wrong one mustn't pass it off as whole.
			var isPastTheCap = items.Count == MaxCollectionItems;
			if (isPastTheCap)
				return new CollectionSnapshot([.. items], Math.Max(readCount(value!), MaxCollectionItems + 1));
			items.Add(item);
		}

		return new CollectionSnapshot([.. items], items.Count);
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
		if (mode == ComparisonMode.Reference && !isValueType)
			return false;

		return previous.GetType() == current.GetType() && HasValueEquality(previous, current);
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
		_valueEqualityByType.GetValue(previous.GetType(), CreateValueEquality)(previous, current);

	/// <summary>
	/// Builds the equality check for a type once, so comparing never goes through reflection.
	/// <see cref="IEquatable{T}"/> wins, then an <c>Equals</c> override, then reference equality.
	/// </summary>
	private static Func<object, object, bool> CreateValueEquality(Type type)
	{
		var implementsEquatable = typeof(IEquatable<>).MakeGenericType(type).IsAssignableFrom(type);
		if (implementsEquatable)
		{
			var create = typeof(ValueComparer).GetMethod(nameof(CreateEquatableEquality), BindingFlags.NonPublic | BindingFlags.Static)!;
			return (Func<object, object, bool>)create.MakeGenericMethod(type).Invoke(null, null)!;
		}

		var overridesEquals =
			type.GetMethod(nameof(Equals), [typeof(object)])?.DeclaringType is { } declaringType && declaringType != typeof(object);
		return overridesEquals ? static (a, b) => a.Equals(b) : static (a, b) => ReferenceEquals(a, b);
	}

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
		_countReaderByType.GetValue(type, static t => new(CreateCountReader(t))).Value;

	private static Func<object, int>? CreateCountReader(Type type)
	{
		if (typeof(ICollection).IsAssignableFrom(type))
			return static collection => ((ICollection)collection).Count;

		var genericCollection = type.GetInterfaces()
			.FirstOrDefault(i =>
				i.IsGenericType
				&& (i.GetGenericTypeDefinition() == typeof(ICollection<>) || i.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>))
			);
		if (genericCollection is null)
			return null;

		var create = typeof(ValueComparer).GetMethod(nameof(CreateGenericCountReader), BindingFlags.NonPublic | BindingFlags.Static)!;
		return (Func<object, int>)create.MakeGenericMethod(genericCollection.GetGenericArguments()[0]).Invoke(null, null)!;
	}

	private static Func<object, int> CreateGenericCountReader<T>() =>
		static collection => collection is ICollection<T> mutable ? mutable.Count : ((IReadOnlyCollection<T>)collection).Count;
}
