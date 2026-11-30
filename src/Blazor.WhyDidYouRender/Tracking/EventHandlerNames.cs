using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>Names an event handler the way a developer would recognize it in output.</summary>
internal static class EventHandlerNames
{
	/// <summary>
	/// <c>IncrementCount</c> for a method, <c>lambda in OnInitialized</c> or <c>inline lambda</c> for a
	/// lambda, <c>@bind</c> for a binding, and the event's argument type when there's no handler to name.
	/// </summary>
	public static string Describe(MulticastDelegate? handler, object? argument)
	{
		if (handler is null)
			return argument is null ? "event" : argument.GetType().Name;

		var method = handler.Method;
		var isBinding = method.DeclaringType?.Assembly == typeof(ComponentBase).Assembly;
		if (isBinding)
			return "@bind";

		var name = method.Name;
		var isLambda = name.StartsWith('<');
		if (!isLambda)
			return name;

		// Lambdas compile to names like <BuildRenderTree>b__3_0 or <OnInitialized>b__5_1.
		var enclosingMethod = name[1..Math.Max(1, name.IndexOf('>', StringComparison.Ordinal))];
		return enclosingMethod is "BuildRenderTree" or "" ? "inline lambda" : $"lambda in {enclosingMethod}";
	}
}
