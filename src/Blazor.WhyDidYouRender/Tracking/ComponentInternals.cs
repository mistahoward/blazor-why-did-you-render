using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// The four pieces of Blazor's private state the tracker needs. <see cref="UnsafeAccessorAttribute"/>
/// binds when the JIT first compiles a caller, is safe under trimming, and throws
/// <see cref="MissingFieldException"/> if a future Blazor version renames a field. Callers catch that
/// and either fall back (a missing handler name, say) or stop tracking that instance, but never break the component.
/// </summary>
internal static class ComponentInternals
{
	/// <summary>
	/// The delegate <see cref="ComponentBase"/> hands the renderer for every render. It runs exactly when
	/// <c>BuildRenderTree</c> does, so wrapping it gives an exact "this component is rendering now" hook.
	/// </summary>
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_renderFragment")]
	public static extern ref RenderFragment RenderFragment(ComponentBase component);

	/// <summary>The component's handle to its renderer, for the dispatcher and the renderer's info.</summary>
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_renderHandle")]
	public static extern ref RenderHandle RenderHandle(ComponentBase component);

	/// <summary>
	/// Whether a render is queued and hasn't run yet. <see cref="ComponentBase.StateHasChanged"/> returns early
	/// while it's set, and doesn't queue a render when <c>ShouldRender</c> says no.
	/// </summary>
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasPendingQueuedRender")]
	public static extern ref bool HasPendingQueuedRender(ComponentBase component);

	/// <summary>The event handler an <see cref="EventCallbackWorkItem"/> invokes, so a render can name the handler that caused it.</summary>
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_delegate")]
	public static extern ref MulticastDelegate Delegate(ref EventCallbackWorkItem workItem);
}
