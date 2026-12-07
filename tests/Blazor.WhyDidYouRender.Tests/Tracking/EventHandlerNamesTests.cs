using System.Reflection.Emit;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.CompilerServices;
using Microsoft.AspNetCore.Components.Web;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class EventHandlerNamesTests
{
	[Fact]
	public void A_method_is_named_by_its_name()
	{
		Action handler = IncrementCount;

		Assert.Equal(nameof(IncrementCount), EventHandlerNames.Describe(handler, null));
	}

	[Fact]
	public void A_lambda_is_named_by_the_method_it_was_written_in()
	{
		var handler = CreateLambda();

		Assert.Equal($"lambda in {nameof(CreateLambda)}", EventHandlerNames.Describe(handler, null));
	}

	[Fact]
	public void A_lambda_in_the_markup_is_an_inline_lambda()
	{
		Assert.Equal("inline lambda", EventHandlerNames.Describe(MarkupHandlers.BuildRenderTree().Lambda, null));
	}

	[Fact]
	public void A_local_function_is_named_by_its_own_name()
	{
		var clicks = 0;
		Action capturing = Save;
		Action notCapturing = SaveStatic;
		Func<Task> async = SaveAsync;

		Assert.Equal("Save", EventHandlerNames.Describe(capturing, null));
		Assert.Equal("SaveStatic", EventHandlerNames.Describe(notCapturing, null));
		Assert.Equal("SaveAsync", EventHandlerNames.Describe(async, null));
		Assert.Equal("Save", EventHandlerNames.Describe(MarkupHandlers.BuildRenderTree().LocalFunction, null));

		void Save() => clicks++;
		static void SaveStatic() { }
		async Task SaveAsync() => await Task.Yield();
	}

	[Fact]
	public void A_local_function_in_an_explicit_generic_interface_method_is_named_by_its_own_name()
	{
		// Its compiled name has a second '>' in it: <...IHandlerSource<System.Int32>.Create>g__Save|0_0.
		IHandlerSource<int> source = new MarkupHandlers();

		Assert.Equal("Save", EventHandlerNames.Describe(source.Create(), null));
	}

	public static TheoryData<string, MulticastDelegate> Bindings()
	{
		// The calls the Razor compiler writes for each form of @bind on an element.
		var receiver = new object();
		var factory = EventCallback.Factory;
		var afterOrSet = RuntimeHelpers.CreateInferredBindSetter<string?>((string? _) => { }, "");
		var asyncSet = RuntimeHelpers.CreateInferredBindSetter<string?>((string? _) => Task.CompletedTask, "");

		return new()
		{
			{ "@bind", GetDelegate(factory.CreateBinder(receiver, (string? _) => { }, "")) },
			{ "@bind to an int", GetDelegate(factory.CreateBinder(receiver, (int _) => { }, 0)) },
			{ "@bind to an enum", GetDelegate(factory.CreateBinder(receiver, (DayOfWeek _) => { }, DayOfWeek.Monday)) },
			{ "@bind:format", GetDelegate(factory.CreateBinder(receiver, (DateTime _) => { }, default, "yyyy")) },
			{ "@bind:after, or @bind:set to a method", GetDelegate(factory.CreateBinder(receiver, afterOrSet, "")) },
			{ "@bind:set to an async method", GetDelegate(factory.CreateBinder(receiver, asyncSet, "")) },
			{
				"@bind:format with @bind:set",
				GetDelegate(factory.CreateBinder(receiver, (DateTime _) => Task.CompletedTask, default, "yyyy"))
			},
			{ "the setter Blazor wraps around a method", afterOrSet },
		};
	}

	[Theory]
	[MemberData(nameof(Bindings), DisableDiscoveryEnumeration = true)]
	public void A_binding_is_named_bind(string form, MulticastDelegate handler)
	{
		Assert.True(
			EventHandlerNames.Describe(handler, new ChangeEventArgs()) == "@bind",
			$"{form} is handled by {handler.Method.DeclaringType}.{handler.Method.Name}, which wasn't recognized as a binding."
		);
	}

	[Fact]
	public void A_Blazor_method_that_is_not_a_binding_is_named_by_its_name()
	{
		// What @onclick="OnSave.InvokeAsync" passes, to hand a click straight to the parent.
		Func<MouseEventArgs, Task> passOn = new EventCallback<MouseEventArgs>(null, IncrementCount).InvokeAsync;

		Assert.Equal("InvokeAsync", EventHandlerNames.Describe(passOn, new MouseEventArgs()));
		Assert.Equal("StateHasChanged", EventHandlerNames.Describe(new Refresher().Refresh, null));
	}

	/// <summary>No compiler writes these today. They only have to give some name, never an exception.</summary>
	[Theory]
	[InlineData("<", "inline lambda")]
	[InlineData("<>", "inline lambda")]
	[InlineData("<Load", "inline lambda")]
	[InlineData("<Load>", "lambda in Load")]
	[InlineData("<Load>g__", "lambda in Load")]
	[InlineData("<Load>g__Save", "lambda in Load")]
	[InlineData("<Load>g__|5_0", "lambda in Load")]
	[InlineData("<Lo|ad>g__Save", "lambda in Lo|ad")]
	[InlineData("Load>g__Save|5_0", "Load>g__Save|5_0")]
	public void An_unexpected_name_shape_never_throws(string methodName, string expected)
	{
		var method = new DynamicMethod(methodName, typeof(void), Type.EmptyTypes);
		method.GetILGenerator().Emit(OpCodes.Ret);

		Assert.Equal(expected, EventHandlerNames.Describe((Action)method.CreateDelegate(typeof(Action)), null));
	}

	[Fact]
	public void Without_a_handler_the_event_arguments_name_it()
	{
		Assert.Equal(nameof(MouseEventArgs), EventHandlerNames.Describe(null, new MouseEventArgs()));
		Assert.Equal("event", EventHandlerNames.Describe(null, null));
	}

	private static void IncrementCount() { }

	private static Action CreateLambda()
	{
		var clicks = 0;
		return () => clicks++;
	}

	private static MulticastDelegate GetDelegate(EventCallback<ChangeEventArgs> callback) =>
		(MulticastDelegate)
			typeof(EventCallback<ChangeEventArgs>)
				.GetField("Delegate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
				.GetValue(callback)!;

	private interface IHandlerSource<T>
	{
		Action Create();
	}

	private sealed class MarkupHandlers : IHandlerSource<int>
	{
		public static (Action Lambda, Action LocalFunction) BuildRenderTree()
		{
			return (() => { }, Save);

			static void Save() { }
		}

		Action IHandlerSource<int>.Create()
		{
			return Save;

			static void Save() { }
		}
	}

	private sealed class Refresher : ComponentBase
	{
		public Action Refresh => StateHasChanged;
	}
}
