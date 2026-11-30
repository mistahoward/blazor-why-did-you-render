using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// The v4 <c>TrackedComponentBase</c>, built alongside v3's until the cutover replaces it. It hosts a
/// <see cref="ComponentRenderTracker"/> and hooks Blazor where derived code can't bypass it: the render
/// delegate, <see cref="IComponent.SetParametersAsync"/> and <see cref="IHandleEvent"/>. Derived classes
/// don't have to call base methods for tracking to work.
/// </summary>
internal abstract class TrackedComponentBaseNext : ComponentBase, IComponent, IHandleEvent
{
	private readonly ComponentRenderTracker _tracker;

	protected TrackedComponentBaseNext() => _tracker = ComponentRenderTracker.Attach(this);

	[Inject]
	private IServiceProvider WhyDidYouRenderServiceProvider { get; set; } = default!;

	// ComponentBase implements IComponent explicitly. Re-implementing only SetParametersAsync leaves Attach
	// mapped to ComponentBase's own implementation.
	Task IComponent.SetParametersAsync(ParameterView parameters)
	{
		_tracker.OnSetParameters(parameters, WhyDidYouRenderServiceProvider);
		var lifecycle = SetParametersAsync(parameters);
		_tracker.OnLifecycleTask(lifecycle);
		return lifecycle;
	}

	// The same steps as ComponentBase's own IHandleEvent: run the handler, render, and render again once an
	// async handler finishes. It calls base.StateHasChanged so these renders aren't counted as explicit calls.
	Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? arg)
	{
		_tracker.OnEvent(callback, arg, isAfterAwait: false);
		var task = callback.InvokeAsync(arg);
		var shouldAwaitTask = task.Status != TaskStatus.RanToCompletion && task.Status != TaskStatus.Canceled;

		base.StateHasChanged();

		return shouldAwaitTask ? RenderWhenHandlerCompletesAsync(task, callback, arg) : Task.CompletedTask;
	}

	/// <summary>Asks Blazor to render the component, and counts the request.</summary>
	protected new void StateHasChanged()
	{
		_tracker.OnStateHasChanged();
		base.StateHasChanged();
	}

	private async Task RenderWhenHandlerCompletesAsync(Task task, EventCallbackWorkItem callback, object? arg)
	{
		try
		{
			await task;
		}
		catch
		{
			// Same as ComponentBase: a cancelled handler doesn't render; any other exception goes to the renderer.
			if (task.IsCanceled)
				return;
			throw;
		}

		_tracker.OnEvent(callback, arg, isAfterAwait: true);
		base.StateHasChanged();
	}
}
