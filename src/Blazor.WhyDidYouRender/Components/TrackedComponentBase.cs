using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Components;

/// <summary>
/// A <see cref="ComponentBase"/> whose renders are tracked: each render is reported with what asked for it,
/// what changed, and whether it could have been skipped. Inherit from it instead of <see cref="ComponentBase"/>.
/// </summary>
/// <remarks>
/// Tracking hooks Blazor where derived code can't bypass it (the render delegate,
/// <see cref="IComponent.SetParametersAsync"/> and <see cref="IHandleEvent"/>), so overrides don't have to call
/// base methods. Components that already inherit from another base class can host a
/// <see cref="ComponentRenderTracker"/> themselves instead.
/// </remarks>
public abstract class TrackedComponentBase : ComponentBase, IComponent, IHandleEvent
{
	private readonly ComponentRenderTracker _tracker;

	/// <summary>Attaches this component's tracker.</summary>
	protected TrackedComponentBase() => _tracker = ComponentRenderTracker.Attach(this);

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

	/// <summary>
	/// Asks Blazor to render the component, as <see cref="ComponentBase.StateHasChanged"/> does, and counts the
	/// request so the render can say what asked for it.
	/// </summary>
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
