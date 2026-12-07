using System.Reflection;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// <c>ParameterDiff</c> reads two internal fields of <see cref="EventCallback"/> by name, and falls back to
/// Blazor's own equality without a word when one is missing. Before .NET 10 that makes every re-created handler
/// look different, and on .NET 10 nothing else would notice. These tests fail first, on every target framework.
/// </summary>
public class EventCallbackInternalsTests
{
	private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	[Theory]
	[InlineData(typeof(EventCallback), "Delegate", typeof(MulticastDelegate))]
	[InlineData(typeof(EventCallback), "Receiver", typeof(IHandleEvent))]
	[InlineData(typeof(EventCallback<string>), "Delegate", typeof(MulticastDelegate))]
	[InlineData(typeof(EventCallback<string>), "Receiver", typeof(IHandleEvent))]
	public void Blazor_still_has_the_field(Type callbackType, string fieldName, Type expectedType)
	{
		var field = callbackType.GetField(fieldName, AnyMember);

		Assert.True(
			field is not null,
			$"Blazor's {callbackType.Name} has no field '{fieldName}' any more, so ParameterDiff can't compare handlers. "
				+ $"Its fields are: {string.Join(", ", callbackType.GetFields(AnyMember).Select(f => $"{f.FieldType.Name} {f.Name}"))}."
		);
		Assert.True(
			field.FieldType == expectedType,
			$"Blazor's {callbackType.Name}.{fieldName} is now a {field.FieldType}, not a {expectedType}. Check how ParameterDiff compares it."
		);
	}

	[Fact]
	public void The_library_reads_the_handler_and_receiver_of_an_EventCallback()
	{
		var receiver = new Receiver();
		Action handler = receiver.Save;

		AssertLibraryReads(new EventCallback(receiver, handler), handler, receiver);
	}

	[Fact]
	public void The_library_reads_the_handler_and_receiver_of_a_generic_EventCallback()
	{
		var receiver = new Receiver();
		Action<string> handler = receiver.SaveText;

		AssertLibraryReads(new EventCallback<string>(receiver, handler), handler, receiver);
	}

	/// <summary>Goes through the library's own lookup, so a wrong name there fails too, not only a rename in Blazor.</summary>
	private static void AssertLibraryReads(object callback, MulticastDelegate handler, IHandleEvent receiver)
	{
		var lookup = typeof(ParameterDiff).GetNestedType("EventCallbackFields", AnyMember)?.GetMethod("For", AnyMember);
		Assert.True(lookup is not null, "ParameterDiff.EventCallbackFields.For moved or was renamed: point this test at the new lookup.");

		var fields = lookup.Invoke(null, [callback.GetType()]);
		Assert.True(fields is not null, $"ParameterDiff didn't find the fields it looks for on {callback.GetType().Name}.");

		Assert.Same(handler, ReadThrough(fields, "Delegate", callback));
		Assert.Same(receiver, ReadThrough(fields, "Receiver", callback));
	}

	private static object? ReadThrough(object fields, string property, object callback)
	{
		var field = fields.GetType().GetProperty(property, AnyMember)?.GetValue(fields) as FieldInfo;
		Assert.True(field is not null, $"EventCallbackFields.{property} was renamed: point this test at the new property.");
		return field.GetValue(callback);
	}

	private sealed class Receiver : IHandleEvent
	{
		public Task HandleEventAsync(EventCallbackWorkItem item, object? arg) => item.InvokeAsync(arg);

		public void Save() { }

		public void SaveText(string text) { }
	}
}
