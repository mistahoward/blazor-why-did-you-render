namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Type names as output shows them. They need nothing of a type but its name and generic arguments, so one whose
/// members can't be read still has one.
/// </summary>
internal static class TypeNames
{
	/// <summary>
	/// The type's name, with its generic arguments: <c>Grid&lt;Person&gt;</c>. A type nested in a generic one has that one
	/// in front, since some of the arguments are its: <c>Grid&lt;Person&gt;.Row</c>.
	/// </summary>
	public static string Of(Type type)
	{
		// An array's own name ends in its brackets, after its element type's name.
		if (type.GetElementType() is { } elementType)
			return Of(elementType) + type.Name[elementType.Name.Length..];

		return type.IsGenericType ? WithArguments(type, type.GetGenericArguments()) : type.Name;
	}

	/// <param name="type">A generic type, or the definition of one that <paramref name="arguments"/> belong to.</param>
	/// <param name="arguments">The arguments of the types it's nested in, then its own, then any of types nested in it.</param>
	private static string WithArguments(Type type, Type[] arguments)
	{
		var count = type.GetGenericArguments().Length;
		var outerCount = type.DeclaringType?.GetGenericArguments().Length ?? 0;
		// C# repeats the outer type's parameters on a nested one, but an obfuscator or Reflection.Emit may not.
		var isNestedInAGenericType = outerCount > 0 && outerCount <= count;
		var ownArguments = arguments[(isNestedInAGenericType ? outerCount : 0)..count];

		var name = type.Name;
		var backtick = name.IndexOf('`', StringComparison.Ordinal);
		var ownName = backtick < 0 ? name : name[..backtick];
		if (ownArguments.Length > 0)
			ownName = $"{ownName}<{string.Join(", ", ownArguments.Select(Of))}>";
		return isNestedInAGenericType ? $"{WithArguments(type.DeclaringType!, arguments)}.{ownName}" : ownName;
	}
}
