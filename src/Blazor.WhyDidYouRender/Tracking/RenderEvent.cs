namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>What the tracker concluded about one render.</summary>
internal enum RenderVerdict
{
	/// <summary>The first render the tracker saw for this instance: the baseline everything after is compared with.</summary>
	FirstRender,

	/// <summary>A parameter or tracked field changed.</summary>
	Necessary,

	/// <summary>Something asked for a render, and nothing the tracker can see changed.</summary>
	Avoidable,

	/// <summary>The tracker can't tell; see <see cref="RenderEvent.Reason"/>. Never reported as avoidable.</summary>
	Undetermined,
}

/// <summary>Why a render got its verdict.</summary>
internal enum RenderReason
{
	None,

	/// <summary>The parent re-rendered and passed values equal to the last ones.</summary>
	ParametersUnchanged,

	/// <summary>An event or <c>StateHasChanged</c> asked for a render and no tracked state changed.</summary>
	NoTrackedStateChanged,

	/// <summary>Nothing the tracker hooks asked for this render: Blazor itself, Hot Reload, or a hosted tracker's events.</summary>
	NoObservedTrigger,

	/// <summary>An async lifecycle method was running or had just finished, so the render may be one Blazor makes for it.</summary>
	LifecycleContinuation,

	/// <summary>A parameter can't be compared: a new <c>RenderFragment</c> or lambda, or the same mutable instance.</summary>
	ParameterCannotBeCompared,

	/// <summary>The component holds something the tracker can't see inside, like a service or a mutable object, so a change there is invisible.</summary>
	UnobservedState,

	/// <summary>Avoidable-render detection is turned off.</summary>
	DetectionDisabled,

	/// <summary>The component asked for the render with <c>StateHasChangedIntentionally</c>, so it isn't judged.</summary>
	Intentional,

	/// <summary>Parameters were set, but parameter tracking is off, so a changed one wouldn't show.</summary>
	ParametersNotTracked,
}

/// <summary>How one parameter compares with the value the component had before.</summary>
internal enum ParameterChangeKind
{
	/// <summary>The same value: an equal simple value, or the same delegate.</summary>
	Unchanged,

	/// <summary>A new instance equal to the old one by value. Blazor re-renders for these anyway.</summary>
	EqualValue,

	/// <summary>A different value.</summary>
	Changed,

	/// <summary>A new <c>RenderFragment</c> or lambda, or the same instance of a mutable object: it may or may not have changed.</summary>
	CannotCompare,
}

internal sealed record ParameterChange(string Name, object? Previous, object? Current, ParameterChangeKind Kind, bool IsCascading);

/// <summary>
/// A tracked field or property whose value differs from the previous render. <c>IsParameter</c> marks a parameter
/// the component assigned itself, which the parameter diff didn't explain.
/// </summary>
internal sealed record FieldChange(string Name, object? Previous, object? Current, bool IsParameter = false);

/// <summary>Everything that asked for a render since the previous one.</summary>
internal sealed record RenderTriggers(
	bool ParametersSet,
	IReadOnlyList<ParameterChange> Parameters,
	IReadOnlyList<string> Events,
	int StateHasChangedCalls,
	bool IsLifecycleContinuation
)
{
	public static RenderTriggers None { get; } = new(false, [], [], 0, false);

	/// <summary>Whether one of the <c>StateHasChanged</c> calls was <c>StateHasChangedIntentionally</c>.</summary>
	public bool IsIntentional { get; init; }

	/// <summary>How many of the <see cref="StateHasChangedCalls"/> ran inside <c>InvokeAsync</c>.</summary>
	public int StateHasChangedViaInvokeAsync { get; init; }

	/// <summary>Whether something the tracker hooks asked for this render.</summary>
	public bool HasObservedTrigger => ParametersSet || Events.Count > 0 || StateHasChangedCalls > 0;
}

/// <summary>One render of one component, as the tracker saw it.</summary>
internal sealed record RenderEvent(
	Type ComponentType,
	string ComponentName,
	int RenderNumber,
	RenderVerdict Verdict,
	RenderReason Reason,
	RenderTriggers Triggers,
	IReadOnlyList<FieldChange> StateChanges,
	IReadOnlyList<string> UnobservedFields,
	TimeSpan? Duration,
	int RendersInLastSecond,
	bool IsFrequent,
	string? RendererName,
	DateTimeOffset Timestamp
)
{
	/// <summary>
	/// Whether the renderer was interactive (net9+; null before). JavaScript can't be called from a static or
	/// prerendered render, so the browser console skips those.
	/// </summary>
	public bool? IsInteractive { get; init; }

	/// <summary>Injected services the tracker can't see inside. Like <see cref="UnobservedFields"/>, they keep a render from being called avoidable.</summary>
	public IReadOnlyList<string> UnobservedServices { get; init; } = [];

	/// <summary>The <c>CaptureUnmatchedValues</c> property, if it's one of the <see cref="UnobservedFields"/>, or null.</summary>
	public string? UnseenCapturedAttributes { get; init; }
}
