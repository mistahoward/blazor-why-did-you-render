using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.CompilerServices;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>Names an event handler the way a developer would recognize it in output.</summary>
internal static class EventHandlerNames
{
	/// <summary>
	/// <c>IncrementCount</c> for a method or local function, <c>lambda in OnInitialized</c> or <c>inline lambda</c>
	/// for a lambda, <c>@bind</c> for a binding, and the event's argument type when there's no handler to name.
	/// </summary>
	public static string Describe(MulticastDelegate? handler, object? argument)
	{
		if (handler is null)
			return argument is null ? "event" : TypeNames.Of(argument.GetType());

		var method = handler.Method;
		if (IsBinding(method))
			return "@bind";

		var name = method.Name;
		var isCompilerGenerated = name.StartsWith('<');
		if (!isCompilerGenerated)
			return name;

		if (LocalFunctionName(name) is { } localFunction)
			return localFunction;

		// Lambdas compile to names like <BuildRenderTree>b__3_0 or <OnInitialized>b__5_1.
		var enclosingMethod = name[1..Math.Max(1, name.IndexOf('>', StringComparison.Ordinal))];
		return enclosingMethod is "BuildRenderTree" or "" ? "inline lambda" : $"lambda in {enclosingMethod}";
	}

	/// <summary>
	/// Every form of <c>@bind</c> on an element, <c>@bind:after</c> and <c>@bind:set</c> included, is handled by a
	/// lambda inside one of these two Blazor classes, so the method's type is a closure nested in one of them.
	/// </summary>
	private static bool IsBinding(MethodInfo method)
	{
		var closureOwner = method.DeclaringType?.DeclaringType;
		return closureOwner == typeof(EventCallbackFactoryBinderExtensions) || closureOwner == typeof(RuntimeHelpers);
	}

	/// <summary><c>Save</c> for a local function, which compiles to a name like <c>&lt;OnInitialized&gt;g__Save|5_0</c>.</summary>
	private static string? LocalFunctionName(string compiledName)
	{
		const string marker = ">g__";
		var markerStart = compiledName.IndexOf(marker, StringComparison.Ordinal);
		if (markerStart < 0)
			return null;

		var start = markerStart + marker.Length;
		var end = compiledName.IndexOf('|', start);
		return end > start ? compiledName[start..end] : null;
	}
}
