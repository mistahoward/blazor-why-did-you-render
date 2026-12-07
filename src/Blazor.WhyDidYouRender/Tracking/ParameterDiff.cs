using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Compares the parameters a component is about to receive with the values it has now. It runs inside
/// <c>SetParametersAsync</c>, before they're assigned, and copies what it needs then: a
/// <see cref="ParameterView"/> can't be read after that call returns.
/// </summary>
internal static class ParameterDiff
{
	/// <summary>Stands in for a collection parameter's copy when there isn't one, so the next call knows it has nothing to compare with.</summary>
	private static readonly object _notCopied = new();

	/// <param name="component">The component, still holding its previous parameter values.</param>
	/// <param name="catalog">The component type's catalog.</param>
	/// <param name="parameters">The incoming parameters.</param>
	/// <param name="previousUnmatchedValues">The unmatched values from the last call, if the component captures them.</param>
	/// <param name="unmatchedValues">The unmatched values from this call, to keep for the next one.</param>
	/// <param name="previousCollectionSnapshots">Element copies of <c>[TrackState(TrackCollectionContents = true)]</c> parameters from the last call.</param>
	/// <param name="collectionSnapshots">This call's element copies, to keep for the next one.</param>
	/// <param name="failure">
	/// The first exception from the component's own code (a value's <c>Equals</c>, a getter, a collection), if any. The
	/// parameter it came from can't be compared this time, and the rest still are.
	/// </param>
	public static List<ParameterChange> Compute(
		object component,
		TrackedFieldCatalog catalog,
		in ParameterView parameters,
		IReadOnlyDictionary<string, object?>? previousUnmatchedValues,
		out Dictionary<string, object?>? unmatchedValues,
		IReadOnlyDictionary<string, object?>? previousCollectionSnapshots,
		out Dictionary<string, object?>? collectionSnapshots,
		out Exception? failure
	)
	{
		var changes = new List<ParameterChange>();
		unmatchedValues = null;
		collectionSnapshots = null;
		failure = null;

		foreach (var parameter in parameters)
		{
			if (catalog.TryGetParameter(parameter.Name, out var member))
			{
				object? previous = null;
				ParameterChangeKind kind;
				try
				{
					previous = member.Read(component);
					kind = Classify(member, previous, parameter.Value, previousCollectionSnapshots, ref collectionSnapshots);
				}
				catch (Exception exception)
				{
					failure ??= exception;
					kind = ParameterChangeKind.CannotCompare;
					// A copy that was made is still there for the next call; only comparing it failed.
					(collectionSnapshots ??= new(StringComparer.OrdinalIgnoreCase)).TryAdd(member.Name, _notCopied);
				}

				changes.Add(new(member.Name, previous, parameter.Value, kind, parameter.Cascading));
			}
			else if (catalog.UnmatchedValuesParameter is not null)
			{
				unmatchedValues ??= new(StringComparer.OrdinalIgnoreCase);
				unmatchedValues[parameter.Name] = parameter.Value;
			}
			else
			{
				// The component reads it itself in SetParametersAsync, so no property holds the last value to compare with.
				changes.Add(new(parameter.Name, null, parameter.Value, ParameterChangeKind.CannotCompare, parameter.Cascading));
			}
		}

		if (catalog.UnmatchedValuesParameter is { } unmatched)
		{
			// Blazor builds a new dictionary for these on every call, so compare their contents, not the dictionary.
			var current = (IReadOnlyDictionary<string, object?>?)unmatchedValues ?? new Dictionary<string, object?>();
			var previous = previousUnmatchedValues ?? new Dictionary<string, object?>();
			changes.Add(new(unmatched.Name, previous, current, ClassifyUnmatchedValues(previous, current, ref failure), false));
		}

		return changes;
	}

	/// <summary>Forgets every type, after Hot Reload changed some.</summary>
	public static void ClearCache() => EventCallbackFields.ClearCache();

	private static ParameterChangeKind Classify(
		ParameterMember member,
		object? previous,
		object? current,
		IReadOnlyDictionary<string, object?>? previousCollectionSnapshots,
		ref Dictionary<string, object?>? collectionSnapshots
	)
	{
		var isCollectionTracked =
			member.Track is { TrackCollectionContents: true, MaxComparisonDepth: not 0 }
			&& (current is null || ValueComparer.IsSequence(current.GetType()));
		if (isCollectionTracked)
		{
			var snapshot = ValueComparer.Capture(current, ComparisonMode.Collection);
			(collectionSnapshots ??= new(StringComparer.OrdinalIgnoreCase))[member.Name] = snapshot;
			object? previousSnapshot = null;
			var hasPrevious = previousCollectionSnapshots?.TryGetValue(member.Name, out previousSnapshot) == true;
			if (ReferenceEquals(previousSnapshot, _notCopied))
				return ParameterChangeKind.CannotCompare;
			if (!hasPrevious || !ValueComparer.AreEqual(previousSnapshot, snapshot, ComparisonMode.Collection))
				return ParameterChangeKind.Changed;

			// Equal copies only mean nothing changed when both are of all there is, and no element can change in place.
			var copyShowsEveryChange =
				current is null
				|| (
					previousSnapshot is CollectionSnapshot { ShowsEveryChange: true }
					&& snapshot is CollectionSnapshot { ShowsEveryChange: true }
					&& ValueComparer.CollectionCopyShowsEveryChange(current.GetType())
				);
			return copyShowsEveryChange ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;
		}

		var isSameJavaScriptObject =
			current is not null
			&& ReferenceEquals(previous, current)
			&& ValueComparer.IsAsyncJavaScriptObject(member.Property.PropertyType);
		if (isSameJavaScriptObject)
			return ParameterChangeKind.Unchanged;

		var mode = member.Track is { MaxComparisonDepth: 0 } ? ComparisonMode.Reference : ComparisonMode.Value;
		return ClassifyValue(previous, current, mode);
	}

	private static ParameterChangeKind ClassifyValue(object? previous, object? current, ComparisonMode mode)
	{
		if (previous is null || current is null)
			return previous is null && current is null ? ParameterChangeKind.Unchanged : ParameterChangeKind.Changed;

		// A RenderFragment draws whatever its parent's state is now, even when it's the same method on the
		// same target as last time, so only the very same instance counts as unchanged.
		if (IsRenderFragment(current))
			return ReferenceEquals(previous, current) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;

		// A handler is the same when it's the same method on the same target. Blazor creates a new delegate for
		// `OnSave="Save"` on every parent render; a new lambda could capture anything, so it can't be compared.
		if (current is Delegate)
			return Equals(previous, current) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;
		if (IsEventCallback(current))
			return AreSameEventCallback(previous, current) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;

		// Razor builds a new `ValueExpression` for `@bind-Value` on every parent render, and like a lambda it could
		// capture anything. Even the same one can read a new value, so it's never called unchanged.
		if (current is Expression)
			return ParameterChangeKind.CannotCompare;

		var isSameInstance = ReferenceEquals(previous, current);
		if (isSameInstance)
		{
			// The parent may have changed it in place before passing it again, unless its type can't change.
			return ValueComparer.CannotChangeInPlace(current.GetType()) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;
		}

		if (!ValueComparer.AreEqual(previous, current, mode))
			return ParameterChangeKind.Changed;

		// Equal says nothing about what it holds: a record or tuple holding a list compares the list by
		// reference, and an entity may compare only its Id. Only a type that can't change sees every change.
		if (!ValueComparer.CannotChangeInPlace(current.GetType()))
			return ParameterChangeKind.CannotCompare;

		return current.GetType().IsValueType || ValueComparer.IsSimpleType(current.GetType())
			? ParameterChangeKind.Unchanged
			: ParameterChangeKind.EqualValue;
	}

	private static bool IsEventCallback(object value)
	{
		var type = value.GetType();
		return type == typeof(EventCallback) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EventCallback<>));
	}

	private static bool IsRenderFragment(object value)
	{
		var type = value.GetType();
		return type == typeof(RenderFragment) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(RenderFragment<>));
	}

	/// <summary>
	/// EventCallback's own equality compares delegate instances before .NET 10, so a handler Blazor re-created
	/// for the same method looks different. Compare the delegate (method and target) and the receiver instead.
	/// </summary>
	private static bool AreSameEventCallback(object previous, object current)
	{
		if (previous.GetType() != current.GetType())
			return false;

		var fields = EventCallbackFields.For(current.GetType());
		if (fields is null)
			return Equals(previous, current);

		return ReferenceEquals(fields.Receiver.GetValue(previous), fields.Receiver.GetValue(current))
			&& Equals(fields.Delegate.GetValue(previous), fields.Delegate.GetValue(current));
	}

	/// <summary>EventCallback's internal <c>Delegate</c> and <c>Receiver</c> fields, looked up once per callback type.</summary>
	private sealed class EventCallbackFields(FieldInfo @delegate, FieldInfo receiver)
	{
		private static ConditionalWeakTable<Type, EventCallbackFields?> _byType = new();

		public static void ClearCache() => Interlocked.Exchange(ref _byType, new());

		public FieldInfo Delegate { get; } = @delegate;

		public FieldInfo Receiver { get; } = receiver;

		public static EventCallbackFields? For(Type eventCallbackType) =>
			_byType.GetValue(
				eventCallbackType,
				static type =>
				{
					const BindingFlags instanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
					var @delegate = type.GetField("Delegate", instanceFields);
					var receiver = type.GetField("Receiver", instanceFields);
					return @delegate is null || receiver is null ? null : new EventCallbackFields(@delegate, receiver);
				}
			);
	}

	/// <summary>
	/// Each attribute is classified like a parameter, and the dictionary takes the strongest kind: any change makes it
	/// changed, then any attribute that can't be compared makes the whole set so.
	/// </summary>
	private static ParameterChangeKind ClassifyUnmatchedValues(
		IReadOnlyDictionary<string, object?> previous,
		IReadOnlyDictionary<string, object?> current,
		ref Exception? failure
	)
	{
		if (previous.Count != current.Count)
			return ParameterChangeKind.Changed;

		var kind = ParameterChangeKind.Unchanged;
		foreach (var (name, value) in current)
		{
			if (!previous.TryGetValue(name, out var previousValue))
				return ParameterChangeKind.Changed;

			ParameterChangeKind valueKind;
			try
			{
				valueKind = ClassifyValue(previousValue, value, ComparisonMode.Value);
			}
			catch (Exception exception)
			{
				failure ??= exception;
				valueKind = ParameterChangeKind.CannotCompare;
			}

			if (valueKind == ParameterChangeKind.Changed)
				return ParameterChangeKind.Changed;
			if (Strength(valueKind) > Strength(kind))
				kind = valueKind;
		}

		return kind;
	}

	private static int Strength(ParameterChangeKind kind) =>
		kind switch
		{
			ParameterChangeKind.CannotCompare => 2,
			ParameterChangeKind.EqualValue => 1,
			_ => 0,
		};
}
