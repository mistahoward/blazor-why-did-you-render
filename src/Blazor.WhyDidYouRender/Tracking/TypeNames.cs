namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Type names as output shows them. They need nothing of a type but its name and generic arguments, so one whose
/// members can't be read still has one.
/// </summary>
internal static class TypeNames
{
	/// <summary>The type's name, with its generic arguments: <c>Grid&lt;Person&gt;</c>.</summary>
	public static string Of(Type type)
	{
		if (!type.IsGenericType)
			return type.Name;

		var name = type.Name;
		var backtick = name.IndexOf('`', StringComparison.Ordinal);
		var baseName = backtick < 0 ? name : name[..backtick];
		return $"{baseName}<{string.Join(", ", type.GetGenericArguments().Select(Of))}>";
	}
}
