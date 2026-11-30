using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;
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
	public void A_binding_is_named_bind()
	{
		var value = "";
		var binder = EventCallback.Factory.CreateBinder(this, v => value = v, value);
		var workItem = new EventCallbackWorkItem(GetDelegate(binder));

		Assert.Equal("@bind", EventHandlerNames.Describe(ComponentInternals.Delegate(ref workItem), new ChangeEventArgs()));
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
}
