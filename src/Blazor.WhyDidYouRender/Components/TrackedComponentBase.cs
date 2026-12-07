using System.Diagnostics.CodeAnalysis;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Components;

/// <summary>
/// A <see cref="ComponentBase"/> whose renders are tracked: each render is reported with what asked for it,
/// what changed, and whether it could have been skipped. Inherit from it instead of <see cref="ComponentBase"/>.
/// </summary>
/// <remarks>
/// Tracking hooks Blazor below the methods components usually override (the render delegate,
/// <see cref="IComponent.SetParametersAsync"/> and <see cref="IHandleEvent"/>), so overrides don't have to call
/// base methods. A derived class that re-implements <see cref="IComponent"/> or <see cref="IHandleEvent"/> itself
/// takes those hooks over, and what it does there goes untracked. Components that already inherit from another
/// base class can host a <see cref="ComponentRenderTracker"/> themselves instead.
/// </remarks>
public abstract class TrackedComponentBase : ComponentBase, IComponent, IHandleEvent
{
	private readonly ComponentRenderTracker _tracker;

	// Blazor sets the [Inject] property by reflection, and the router finds pages that way too, so the trimmer sees no use
	// of its setter. Every tracked component runs this constructor, so the properties stay wherever one can be created.
	/// <summary>Attaches this component's tracker.</summary>
	[DynamicDependency(
		DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties,
		typeof(TrackedComponentBase)
	)]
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
		_tracker.BeforeStateHasChanged();
		base.StateHasChanged();
		_tracker.AfterStateHasChanged();
	}

	/// <summary>
	/// Runs <paramref name="workItem"/> on the component's renderer thread, exactly as
	/// <see cref="ComponentBase.InvokeAsync(Action)"/> does, and reports <see cref="StateHasChanged"/> calls in it
	/// as "via InvokeAsync".
	/// </summary>
	/// <param name="workItem">The work to run on the renderer's thread.</param>
	/// <returns>The task <see cref="ComponentBase.InvokeAsync(Action)"/> returns.</returns>
	protected new Task InvokeAsync(Action workItem)
	{
		// Null goes straight to ComponentBase, so it fails exactly as it does on each Blazor version.
		if (workItem is null || !_tracker.IsConnected)
			return base.InvokeAsync(workItem!);

		return base.InvokeAsync(() =>
			_tracker.RunInvokeAsyncWork(() =>
			{
				workItem();
				return true;
			})
		);
	}

	/// <summary>
	/// Runs <paramref name="workItem"/> on the component's renderer thread, exactly as
	/// <see cref="ComponentBase.InvokeAsync(Func{Task})"/> does, and reports <see cref="StateHasChanged"/> calls in its
	/// synchronous part, up to its first <c>await</c>, as "via InvokeAsync". Calls after an <c>await</c> run on the
	/// renderer's thread too, and are reported like any other.
	/// </summary>
	/// <param name="workItem">The work to run on the renderer's thread.</param>
	/// <returns>The task <see cref="ComponentBase.InvokeAsync(Func{Task})"/> returns.</returns>
	protected new Task InvokeAsync(Func<Task> workItem)
	{
		if (workItem is null || !_tracker.IsConnected)
			return base.InvokeAsync(workItem!);

		return base.InvokeAsync(() => _tracker.RunInvokeAsyncWork(workItem));
	}

	/// <summary>
	/// Asks Blazor to render the component, like <see cref="StateHasChanged"/>, for a render you know is needed even
	/// though nothing WhyDidYouRender tracks changed: the second call a component library sometimes needs to show
	/// a refresh, say. That render is reported as intentional and never called avoidable.
	/// </summary>
	/// <remarks>
	/// It's a separate method rather than a <c>StateHasChanged(bool)</c> overload, which would make
	/// <c>OnSomething="StateHasChanged"</c> ambiguous for any <c>EventCallback&lt;bool&gt;</c>. If
	/// <see cref="ComponentBase.ShouldRender"/> stops the render, the mark is dropped.
	/// </remarks>
	protected void StateHasChangedIntentionally()
	{
		_tracker.BeforeStateHasChangedIntentionally();
		base.StateHasChanged();
		_tracker.AfterStateHasChanged();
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
