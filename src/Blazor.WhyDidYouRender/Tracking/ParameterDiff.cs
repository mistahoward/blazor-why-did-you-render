using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;
using AttributePair = System.Collections.Generic.KeyValuePair<string, object?>;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Compares the parameters a component is about to receive with the values it has now. It runs inside
/// <c>SetParametersAsync</c>, before they're assigned, and copies what it needs then: a
/// <see cref="ParameterView"/> can't be read after that call returns.
/// </summary>
internal static class ParameterDiff
{
	/// <param name="component">The component, still holding its previous parameter values.</param>
	/// <param name="catalog">The component type's catalog.</param>
	/// <param name="parameters">The incoming parameters.</param>
	/// <param name="previousUnmatchedValues">The unmatched values from the last call, if the component captures them.</param>
	/// <param name="isPreviousKnown">Whether there's a last call to compare unmatched values with. If not, they can't be compared.</param>
	/// <param name="unmatchedValues">The unmatched values from this call, to keep for the next one.</param>
	/// <param name="failure">
	/// The first exception from the component's own code (a value's <c>Equals</c> or a getter) or from inspecting a
	/// value's type, if any. The parameter it came from can't be compared this time, and the rest still are.
	/// </param>
	public static List<ParameterChange> Compute(
		object component,
		TrackedFieldCatalog catalog,
		in ParameterView parameters,
		IReadOnlyDictionary<string, object?>? previousUnmatchedValues,
		bool isPreviousKnown,
		out Dictionary<string, object?>? unmatchedValues,
		out Exception? failure
	)
	{
		var changes = new List<ParameterChange>();
		unmatchedValues = null;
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
					kind = Classify(member, previous, parameter.Value, ref failure);
				}
				catch (Exception exception)
				{
					failure ??= exception;
					kind = ParameterChangeKind.CannotCompare;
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
			var kind = isPreviousKnown ? ClassifyUnmatchedValues(previous, current, ref failure) : ParameterChangeKind.CannotCompare;
			changes.Add(new(unmatched.Name, previous, current, kind, false));
		}

		return changes;
	}

	/// <summary>
	/// Whether two renders' captured attributes have the same names in the same order, each with a value that's unchanged by
	/// the rules for one the parent passes. Null is none at all, and anything but an array of pairs isn't a full copy.
	/// </summary>
	/// <param name="previous">The last render's copy.</param>
	/// <param name="current">This render's copy.</param>
	/// <param name="failure">Why a value's type couldn't be inspected, if that's why they aren't.</param>
	public static bool AreSurelyEqual(object? previous, object? current, out Exception? failure)
	{
		failure = null;
		if (previous is not AttributePair[] previousPairs || current is not AttributePair[] currentPairs)
			return previous is null && current is null;

		var areSame = previousPairs.Length == currentPairs.Length;
		for (var i = 0; areSame && i < currentPairs.Length; i++)
			areSame = IsUnchanged(previousPairs[i], currentPairs[i], ref failure);
		return areSame;
	}

	private static bool IsUnchanged(AttributePair previous, AttributePair current, ref Exception? failure) =>
		previous.Key == current.Key
		&& ClassifyValue(previous.Value, current.Value, ComparisonMode.Value, ref failure)
			is ParameterChangeKind.Unchanged
				or ParameterChangeKind.EqualValue;

	/// <summary>
	/// Compares a parameter that's code with the last render's. A handler for the same method on the same object is
	/// unchanged, and so is the very same instance of anything. A new <c>RenderFragment</c> for the same method on the same
	/// object can't be compared, as when the parent passes one: it draws whatever the state is now. Anything else was
	/// replaced, whatever the new code does. When the parent did that, <see cref="Compute"/> has it too.
	/// </summary>
	public static ParameterChangeKind ClassifyCodeSinceTheLastRender(object? previous, object? current)
	{
		if (ReferenceEquals(previous, current))
			return ParameterChangeKind.Unchanged;
		if (current is not null && IsRenderFragment(current))
			return Equals(previous, current) ? ParameterChangeKind.CannotCompare : ParameterChangeKind.Changed;

		// It stays null: code is compared without inspecting its type.
		Exception? failure = null;
		var isTheSame = ClassifyValue(previous, current, ComparisonMode.Value, ref failure) == ParameterChangeKind.Unchanged;
		return isTheSame ? ParameterChangeKind.Unchanged : ParameterChangeKind.Changed;
	}

	/// <summary>Forgets every type, after Hot Reload changed some.</summary>
	public static void ClearCache() => EventCallbackFields.ClearCache();

	private static ParameterChangeKind Classify(ParameterMember member, object? previous, object? current, ref Exception? failure)
	{
		// The component may have changed its items in place, so what it has now isn't what the last render showed. The
		// tracker settles this one at the render, from the copies it makes there.
		if (member.IsComparedByItsItems(current))
			return ParameterChangeKind.CannotCompare;

		var isSameJavaScriptObject =
			current is not null
			&& ReferenceEquals(previous, current)
			&& ValueComparer.IsAsyncJavaScriptObject(member.Property.PropertyType);
		if (isSameJavaScriptObject)
			return ParameterChangeKind.Unchanged;

		return ClassifyValue(previous, current, TrackedFieldCatalog.ModeFor(member.Track) ?? ComparisonMode.Value, ref failure);
	}

	private static ParameterChangeKind ClassifyValue(object? previous, object? current, ComparisonMode mode, ref Exception? failure)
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
		if (IsEventCallback(current.GetType()))
			return AreSameEventCallback(previous, current) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;

		// Razor builds a new `ValueExpression` for `@bind-Value` on every parent render, and like a lambda it could
		// capture anything. Even the same one can read a new value, so it's never called unchanged.
		if (current is Expression)
			return ParameterChangeKind.CannotCompare;

		var isSameInstance = ReferenceEquals(previous, current);
		if (isSameInstance)
		{
			// The parent may have changed it in place before passing it again, unless its type can't change.
			return CannotChangeInPlace(current, ref failure) ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare;
		}

		if (!ValueComparer.AreEqual(previous, current, mode))
			return ParameterChangeKind.Changed;

		// Equal says nothing about what it holds: a record or tuple holding a list compares the list by
		// reference, and an entity may compare only its Id. Only a type that can't change sees every change.
		if (!CannotChangeInPlace(current, ref failure))
			return ParameterChangeKind.CannotCompare;

		return current.GetType().IsValueType || ValueComparer.IsSimpleType(current.GetType())
			? ParameterChangeKind.Unchanged
			: ParameterChangeKind.EqualValue;
	}

	private static bool CannotChangeInPlace(object value, ref Exception? failure)
	{
		failure ??= ValueComparer.LoadFailureOf(value.GetType());
		return ValueComparer.CannotChangeInPlace(value.GetType());
	}

	public static bool IsEventCallback(Type type) =>
		type == typeof(EventCallback) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EventCallback<>));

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
					// Found on the open generic type first: the trimmer sees that, and keeps the fields.
					const BindingFlags instanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
					var definition = type.IsGenericType ? typeof(EventCallback<>) : typeof(EventCallback);
					return
						definition.GetField("Delegate", instanceFields) is { } @delegate
						&& definition.GetField("Receiver", instanceFields) is { } receiver
						? new(
							(FieldInfo)type.GetMemberWithSameMetadataDefinitionAs(@delegate),
							(FieldInfo)type.GetMemberWithSameMetadataDefinitionAs(receiver)
						)
						: null;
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
				valueKind = ClassifyValue(previousValue, value, ComparisonMode.Value, ref failure);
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
