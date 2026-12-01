using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// The tracker reaches into three private Blazor fields and re-implements <see cref="IComponent"/>.
/// These tests fail first, on every target framework, if a Blazor release breaks either.
/// </summary>
public class ComponentInternalsTests
{
	[Fact]
	public void The_render_fragment_can_be_wrapped_and_runs_on_every_render()
	{
		using var context = new BunitContext();

		var cut = context.Render<WrappedComponent>();
		Assert.Equal(1, cut.Instance.WrapperCalls);

		cut.Find("button").Click();
		Assert.Equal(2, cut.Instance.WrapperCalls);
		Assert.Equal("1", cut.Find("button").TextContent);
	}

	[Fact]
	public void An_event_work_item_exposes_the_handler_it_invokes()
	{
		Action handler = The_render_fragment_can_be_wrapped_and_runs_on_every_render;
		var workItem = new EventCallbackWorkItem(handler);

		Assert.Same(handler, ComponentInternals.Delegate(ref workItem));
	}

	[Fact]
	public async Task The_render_handle_is_attached_and_its_dispatcher_knows_its_own_thread()
	{
		using var context = new BunitContext();
		var cut = context.Render<WrappedComponent>();

		var handle = ComponentInternals.RenderHandle(cut.Instance);

		Assert.True(handle.IsInitialized);
		Assert.False(handle.Dispatcher.CheckAccess());
		Assert.True(await cut.InvokeAsync(() => handle.Dispatcher.CheckAccess()));
	}

	[Fact]
	public void The_pending_render_flag_is_set_while_a_render_is_queued_and_cleared_when_it_runs()
	{
		using var context = new BunitContext();
		var cut = context.Render<PendingRenderProbe>();

		cut.Find("button").Click();

		Assert.True(cut.Instance.WasQueuedDuringHandler);
		Assert.False(ComponentInternals.HasPendingQueuedRender(cut.Instance));
	}

	[Fact]
	public void Re_implementing_SetParametersAsync_keeps_ComponentBases_own_Attach()
	{
		using var context = new BunitContext();

		var cut = context.Render<ReimplementingComponent>(parameters => parameters.Add(c => c.Label, "first"));
		Assert.Equal("first", cut.Markup);
		Assert.Equal(1, cut.Instance.InterceptedCalls);

		cut.Render(parameters => parameters.Add(c => c.Label, "second"));
		Assert.Equal("second", cut.Markup);
		Assert.Equal(2, cut.Instance.InterceptedCalls);
	}

	private sealed class WrappedComponent : ComponentBase
	{
		private int _clicks;

		public WrappedComponent()
		{
			ref var renderFragment = ref ComponentInternals.RenderFragment(this);
			var original = renderFragment;
			renderFragment = builder =>
			{
				WrapperCalls++;
				original(builder);
			};
		}

		public int WrapperCalls { get; private set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => _clicks++));
			builder.AddContent(2, _clicks);
			builder.CloseElement();
		}
	}

	/// <summary>Inside an event handler renders are batched, so StateHasChanged queues one instead of running it.</summary>
	private sealed class PendingRenderProbe : ComponentBase
	{
		public bool WasQueuedDuringHandler { get; private set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, CheckWhileQueued));
			builder.CloseElement();
		}

		private void CheckWhileQueued()
		{
			StateHasChanged();
			WasQueuedDuringHandler = ComponentInternals.HasPendingQueuedRender(this);
		}
	}

	private sealed class ReimplementingComponent : ComponentBase, IComponent
	{
		[Parameter]
		public string Label { get; set; } = "";

		public int InterceptedCalls { get; private set; }

		Task IComponent.SetParametersAsync(ParameterView parameters)
		{
			InterceptedCalls++;
			return SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Label);
	}
}
