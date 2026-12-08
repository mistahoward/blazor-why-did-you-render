using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using AttributePair = System.Collections.Generic.KeyValuePair<string, object?>;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Tracks the renders of one component instance: what asked for each render, what changed since the last
/// one, and whether the render was needed.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Components.TrackedComponentBase"/> hosts one of these for you. A component that has to inherit from another base
/// class (a component library's, for example) can host one itself:
/// </para>
/// <code>
/// using Blazor.WhyDidYouRender.Attributes;
/// using Blazor.WhyDidYouRender.Tracking;
/// using Microsoft.AspNetCore.Components;
///
/// public class MyGrid : SomeLibraryComponentBase
/// {
///     private readonly ComponentRenderTracker _tracker;
///
///     [Inject, IgnoreState] private IServiceProvider Services { get; set; } = default!;
///
///     public MyGrid() => _tracker = ComponentRenderTracker.Attach(this);
///
///     public override Task SetParametersAsync(ParameterView parameters)
///     {
///         _tracker.OnSetParameters(parameters, Services);
///         return base.SetParametersAsync(parameters);
///     }
/// }
/// </code>
/// <para>
/// <c>[IgnoreState]</c> is there because the component only passes <c>Services</c> on to the tracker. Without it, a
/// render that changed nothing is always "can't tell", since the component could show any service it gets from there.
/// If it does, leave <c>[IgnoreState]</c> off.
/// </para>
/// <para>
/// A hosted tracker can't see event handlers, so a render only an event asked for is "can't tell" unless something
/// it compares changed. If handling the event makes the parent render the component too, Blazor does both in one
/// render, and it's judged like any other the parent asks for: avoidable only if nothing changed and the tracker can
/// see everything the component holds.
/// Call <see cref="BeforeStateHasChanged"/> right before your own <c>StateHasChanged</c> calls to have them counted, and
/// <see cref="AfterStateHasChanged"/> right after them if the component overrides <c>ShouldRender</c>.
/// </para>
/// </remarks>
public sealed class ComponentRenderTracker
{
	/// <summary>Stands in for a member's value when it couldn't be read, so the next render knows it has nothing to compare with.</summary>
	private static readonly object _unread = new();

	private readonly TimeProvider _clock;
	private readonly ComponentBase _component;
	private readonly Type _componentType;

	private IRenderTrackingContext? _context;
	private TrackedFieldCatalog? _catalog;
	private int _catalogGeneration;
	private RenderFragment? _originalRenderFragment;
	private bool _isBound;
	private bool _isDisabled;

	private TrackingOptions? _planOptions;
	private FieldPlan _plan = FieldPlan.Empty;
	private object?[] _previousState = [];
	private object?[] _currentState = [];
	private bool _hasBaseline;
	private int _renderCount;

	private bool _parametersSet;
	private List<ParameterChange>? _pendingParameterChanges;
	private List<string>? _pendingEvents;
	private int _stateHasChangedCalls;
	private int _stateHasChangedViaInvokeAsync;
	private int _invokeAsyncDepth;
	private int _isIntentional;
	private int _hasWarnedAboutRendererThread;
	private SynchronizationContext? _rendererContext;
	private int _pendingLifecycleTasks;
	private Dictionary<string, object?>? _previousUnmatchedValues;

	/// <summary>The settings the parent last passed parameters under, or null if tracking was off since.</summary>
	private TrackingOptions? _parametersOptions;

	/// <summary>The last render's copy of the captured attributes: an array of pairs, null for none, or unread if there's no full copy.</summary>
	private object? _previousAttributes;

	/// <summary>
	/// Each millisecond of the last second that had a render, with how many renders came before it. Renders in the same
	/// millisecond share an entry, so there are never more than 1,000, whatever the render rate.
	/// </summary>
	private readonly Queue<(long Millisecond, int RendersBefore)> _rendersByMillisecond = new();
	private long _lastRenderMillisecond = -1;

	private ComponentRenderTracker(ComponentBase component, TimeProvider clock)
	{
		_clock = clock;
		_component = component;
		_componentType = component.GetType();
	}

	/// <summary>
	/// Creates the tracker for a component. Call it from the component's constructor, before its first render.
	/// </summary>
	/// <param name="component">The component to track.</param>
	/// <returns>The component's tracker. Keep it in a field and call <see cref="OnSetParameters"/> from <c>SetParametersAsync</c>.</returns>
	public static ComponentRenderTracker Attach(ComponentBase component) => Attach(component, TimeProvider.System);

	/// <param name="component">The component to track.</param>
	/// <param name="clock">What renders per second are counted with. Tests pass one they move themselves.</param>
	internal static ComponentRenderTracker Attach(ComponentBase component, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(component);
		return new ComponentRenderTracker(component, clock);
	}

	/// <summary>
	/// Records the parameters a component is about to receive. Call it at the start of
	/// <c>SetParametersAsync</c>, before <c>base.SetParametersAsync</c> assigns them. The first call connects
	/// the tracker to WhyDidYouRender's services; if they aren't registered, the tracker does nothing.
	/// </summary>
	/// <param name="parameters">The parameters passed to <c>SetParametersAsync</c>.</param>
	/// <param name="services">The component's injected <see cref="IServiceProvider"/>.</param>
	public void OnSetParameters(ParameterView parameters, IServiceProvider services)
	{
		if (!_isBound)
			Bind(services);

		if (!IsTracking(out var options) || !HasCatalog())
			return;

		try
		{
			_parametersSet = true;
			var isPreviousKnown = _renderCount == 0 || ReferenceEquals(_parametersOptions, options);
			_parametersOptions = options;
			if (!options.TrackParameterChanges)
				return;

			var changes = ParameterDiff.Compute(
				_component,
				_catalog,
				parameters,
				_previousUnmatchedValues,
				isPreviousKnown,
				out var unmatchedValues,
				out var failure
			);
			_previousUnmatchedValues = unmatchedValues;
			if (_pendingParameterChanges is null)
				_pendingParameterChanges = changes;
			else
				_pendingParameterChanges.AddRange(changes);

			// The same kind as a failed comparison between renders: a [TrackState] parameter can fail both, and it's one problem.
			ReportOnce(TrackingFailure.State, failure);
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Parameters, exception);
		}
	}

	/// <summary>
	/// Records an explicit <c>StateHasChanged</c> request. Call it right before your own <c>StateHasChanged()</c>: if you
	/// call it after, the render may already have run, and the request is counted on the next render instead.
	/// </summary>
	/// <remarks>
	/// Safe to call from any thread. Called from anywhere but the component's renderer thread, it isn't counted: Blazor
	/// throws there, or ignores the call when a render is already queued, so it asks for nothing. It's reported instead,
	/// once per component.
	/// </remarks>
	public void BeforeStateHasChanged() => RecordStateHasChanged(isIntentional: false);

	/// <summary>Whether WhyDidYouRender's services were found, so there's a point in marking <c>InvokeAsync</c> work.</summary>
	internal bool IsConnected => Volatile.Read(ref _context) is not null;

	/// <summary>
	/// Runs the synchronous part of an <c>InvokeAsync</c> work item, which the dispatcher has already moved to the
	/// renderer's thread, so <c>StateHasChanged</c> calls in it are reported as "via InvokeAsync".
	/// </summary>
	internal TResult RunInvokeAsyncWork<TResult>(Func<TResult> workItem)
	{
		_invokeAsyncDepth++;
		try
		{
			return workItem();
		}
		finally
		{
			_invokeAsyncDepth--;
		}
	}

	/// <summary>
	/// Records a <c>StateHasChanged</c> request the component makes on purpose, such as the second call a component
	/// library sometimes needs to show a refresh. The next render is reported as intentional and never called
	/// avoidable. Call it right before your own <c>StateHasChanged()</c>: if you call it after, the render may already
	/// have run without the mark, and the next render gets it instead.
	/// </summary>
	/// <remarks>
	/// Safe to call from any thread. Called from anywhere but the component's renderer thread, it marks and counts nothing,
	/// like <see cref="BeforeStateHasChanged"/>: it's only reported, once per component.
	/// </remarks>
	public void BeforeStateHasChangedIntentionally() => RecordStateHasChanged(isIntentional: true);

	private void RecordStateHasChanged(bool isIntentional)
	{
		Dispatcher? dispatcher = null;
		var isConnected = IsConnected;
		var isOffRendererThread = isConnected && IsOnRendererThread(out dispatcher) == false;
		if (isOffRendererThread)
		{
			WarnAboutRendererThread(dispatcher);
			return;
		}

		if (isIntentional)
			Interlocked.Exchange(ref _isIntentional, 1);
		Interlocked.Increment(ref _stateHasChangedCalls);
		if (isConnected && _invokeAsyncDepth > 0)
			Interlocked.Increment(ref _stateHasChangedViaInvokeAsync);
	}

	/// <summary>
	/// Takes back the request recorded right before a <c>StateHasChanged</c> call if <c>ShouldRender</c> said no to it, so
	/// it isn't counted on some later, unrelated render. Call it right after your own <c>StateHasChanged()</c> when the
	/// component, or a class it inherits from, overrides <c>ShouldRender</c>.
	/// </summary>
	/// <remarks>
	/// It pairs with both <see cref="BeforeStateHasChanged"/> and <see cref="BeforeStateHasChangedIntentionally"/>. A request
	/// whose render has run or is still queued stays counted on that render. Safe to call from any thread, and does nothing
	/// anywhere but the component's renderer thread.
	/// </remarks>
	public void AfterStateHasChanged()
	{
		// Blazor's own field and the counts belong to the renderer's thread.
		if (!IsConnected || IsOnRendererThread(out _) != true)
			return;

		try
		{
			// A render that ran has already taken the count.
			var isDeclined = !ComponentInternals.HasPendingQueuedRender(_component) && Volatile.Read(ref _stateHasChangedCalls) > 0;
			if (!isDeclined)
				return;

			// Only this call's share: ShouldRender can run inside another call that's still being decided.
			if (_invokeAsyncDepth > 0 && Volatile.Read(ref _stateHasChangedViaInvokeAsync) > 0)
				Interlocked.Decrement(ref _stateHasChangedViaInvokeAsync);
			var isLastRequest = Interlocked.Decrement(ref _stateHasChangedCalls) == 0;
			if (isLastRequest)
				Interlocked.Exchange(ref _isIntentional, 0);
		}
		catch (Exception)
		{
			// Without the field, a declined call carries over to the next render. That's all.
		}
	}

	/// <summary>Records an event handler about to run.</summary>
	internal void OnEvent(EventCallbackWorkItem callback, object? argument, bool isAfterAwait) =>
		OnEvent(callback, argument, isAfterAwait, static (ref EventCallbackWorkItem workItem) => ComponentInternals.Delegate(ref workItem));

	/// <param name="callback">The work item about to run.</param>
	/// <param name="argument">The event's argument.</param>
	/// <param name="isAfterAwait">Whether this is the render after an async handler finished.</param>
	/// <param name="readHandler">Reads the handler out of the work item. Tests pass one that throws, as a renamed Blazor field would.</param>
	internal void OnEvent(EventCallbackWorkItem callback, object? argument, bool isAfterAwait, ReadEventHandler readHandler)
	{
		if (!IsTracking(out _))
			return;

		try
		{
			var handlerName = EventHandlerNames.Describe(ReadHandlerOrNull(ref callback, readHandler), argument);
			(_pendingEvents ??= []).Add(isAfterAwait ? $"{handlerName} (after await)" : handlerName);
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Event, exception);
		}
	}

	/// <summary>
	/// The handler, or null if a Blazor release renamed the field it lives in. The event still counts then, named
	/// after its argument, and the instance stays tracked.
	/// </summary>
	private MulticastDelegate? ReadHandlerOrNull(ref EventCallbackWorkItem callback, ReadEventHandler readHandler)
	{
		try
		{
			return readHandler(ref callback);
		}
		catch (MissingFieldException exception)
		{
			ReportOnce(TrackingFailure.EventHandlerName, exception);
			return null;
		}
	}

	/// <summary>
	/// Records the task <c>SetParametersAsync</c> returned. Until it completes, an async lifecycle method is running or has
	/// just finished: Blazor renders once more after <c>OnInitializedAsync</c> or <c>OnParametersSetAsync</c>, and the task
	/// completes after that. Any render in that time may be one Blazor makes for the method, so it's never called avoidable.
	/// </summary>
	internal void OnLifecycleTask(Task lifecycle)
	{
		if (lifecycle.IsCompleted || !IsTracking(out _))
			return;

		Interlocked.Increment(ref _pendingLifecycleTasks);
		_ = lifecycle.ContinueWith(
			static (_, state) => Interlocked.Decrement(ref ((ComponentRenderTracker)state!)._pendingLifecycleTasks),
			this,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default
		);
	}

	private void Bind(IServiceProvider services)
	{
		_isBound = true;
		// Bind runs on the renderer's thread: its context is what IsOnRendererThread compares against if
		// the dispatcher can't be read.
		_rendererContext = SynchronizationContext.Current;
		Volatile.Write(ref _context, ResolveContext(services));
		if (_context is null)
			return;

		try
		{
			ref var renderFragment = ref ComponentInternals.RenderFragment(_component);
			_originalRenderFragment = renderFragment;
			renderFragment = RenderAndTrack;
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Setup, exception);
		}
	}

	/// <summary>
	/// Off the renderer's thread nothing but <see cref="Interlocked"/> flags is touched: the warning itself is
	/// built and published on the renderer's thread, through its dispatcher.
	/// </summary>
	private void WarnAboutRendererThread(Dispatcher? dispatcher)
	{
		if (Interlocked.Exchange(ref _hasWarnedAboutRendererThread, 1) != 0)
			return;

		try
		{
			if (dispatcher is not null)
				_ = dispatcher
					.InvokeAsync(PublishRendererThreadWarning)
					.ContinueWith(
						static task => _ = task.Exception,
						CancellationToken.None,
						TaskContinuationOptions.OnlyOnFaulted,
						TaskScheduler.Default
					);
			else
				_rendererContext?.Post(static tracker => ((ComponentRenderTracker)tracker!).PublishRendererThreadWarning(), this);
		}
		catch (Exception)
		{
			// The renderer is shutting down; there's no one left to warn.
		}
	}

	/// <summary>
	/// Whether this is the component's renderer thread: its dispatcher says so, or failing that its synchronization
	/// context matches the one seen when tracking started. Null when neither can tell, and then nothing is reported.
	/// Single-threaded WebAssembly's dispatcher always says yes.
	/// </summary>
	private bool? IsOnRendererThread(out Dispatcher? dispatcher)
	{
		dispatcher = null;
		try
		{
			var renderHandle = ComponentInternals.RenderHandle(_component);
			if (!renderHandle.IsInitialized)
				return null;
			dispatcher = renderHandle.Dispatcher;
			return dispatcher.CheckAccess();
		}
		catch (Exception)
		{
			var rendererContext = Volatile.Read(ref _rendererContext);
			return rendererContext is null ? null : ReferenceEquals(SynchronizationContext.Current, rendererContext);
		}
	}

	private void PublishRendererThreadWarning()
	{
		if (!IsTracking(out _))
			return;

		try
		{
			var renderer = RendererInfo();
			_context!.PublishWarning(
				new TrackingWarning(
					TrackingWarningKind.StateHasChangedOffRendererThread,
					TypeNames.Of(_componentType),
					renderer.Name,
					renderer.IsInteractive
				)
			);
		}
		catch (Exception exception)
		{
			ReportOnce(TrackingFailure.PublishWarning, exception);
		}
	}

	private static IRenderTrackingContext? ResolveContext(IServiceProvider services)
	{
		try
		{
			return services.GetService(typeof(IRenderTrackingContext)) as IRenderTrackingContext;
		}
		catch (Exception)
		{
			// Rendering from the root provider (HtmlRenderer, for one) can't resolve a scoped service, and a component
			// created with new has no provider at all. Unreadable settings don't end up here: the options holder logs them.
			return null;
		}
	}

	/// <summary>
	/// Whether this component is tracked right now. If not, it also forgets the baseline, whichever call notices first:
	/// what happens from here on goes unseen, so a later render has nothing to be compared with.
	/// </summary>
	private bool IsTracking([NotNullWhen(true)] out TrackingOptions? options)
	{
		options = _context?.Options;
		if (!_isDisabled && options is { Enabled: true } && options.Components.Allows(_componentType))
			return true;

		_parametersOptions = null;
		if (_hasBaseline)
			ForgetBaseline();
		return false;
	}

	/// <summary>
	/// Whether there's a catalog to track with. It's built here, not in the constructor, so a component that's never
	/// tracked costs no reflection. A settings reload can turn tracking on at any time, so whichever of
	/// <see cref="OnSetParameters"/> and the render comes first builds it, both on the renderer's thread. If the type
	/// can't be read, tracking stops for this instance.
	/// </summary>
	[MemberNotNullWhen(true, nameof(_catalog))]
	private bool HasCatalog()
	{
		if (_catalog is not null)
			return true;

		try
		{
			// Generation first: if Hot Reload comes in between, the next render sees a new one and gets the catalog again.
			_catalogGeneration = TrackedFieldCatalog.Generation;
			_catalog = TrackedFieldCatalog.For(_componentType);
			return true;
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Setup, exception);
			return false;
		}
	}

	private void RenderAndTrack(RenderTreeBuilder builder)
	{
		var originalRenderFragment = _originalRenderFragment!;
		if (!IsTracking(out var options) || !HasCatalog())
		{
			originalRenderFragment(builder);
			return;
		}

		PendingRender pending;
		try
		{
			pending = BeginRender(options);
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Render, exception);
			originalRenderFragment(builder);
			return;
		}

		var start = Stopwatch.GetTimestamp();
		originalRenderFragment(builder);
		var duration = Stopwatch.GetElapsedTime(start);

		try
		{
			_context!.Publish(pending.ToEvent(options.TrackRenderDuration ? duration : null));
		}
		catch (Exception exception)
		{
			Fail(TrackingFailure.Publish, exception);
		}
	}

	private PendingRender BeginRender(TrackingOptions options)
	{
		_renderCount++;

		var generation = TrackedFieldCatalog.Generation;
		var isCatalogReplaced = generation != _catalogGeneration;
		if (isCatalogReplaced)
		{
			_catalog = TrackedFieldCatalog.For(_componentType);
			_catalogGeneration = generation;
			ForgetBaseline();
		}

		var plan = PlanFor(options);
		var isFirstRender = !_hasBaseline;
		var stateChanges = CaptureState(plan, compare: !isFirstRender, out var unseen);
		_hasBaseline = true;

		// The next steps' lambdas are in methods of their own: in this one, every render would allocate what they capture.
		var triggers = TakeTriggers();
		if (plan.HasCollections)
			triggers = SettleCollections(triggers, plan, isFirstRender ? null : stateChanges, unseen);
		foreach (var ignored in plan.IgnoredNames)
		{
			// [IgnoreState] leaves out the component's own changes. The parent's are in the triggers by now.
			stateChanges.RemoveAll(change => change.Name == ignored);
			unseen.RemoveAll(name => name == ignored);
		}

		string? unseenAttributes = null;
		if (_catalog!.UnmatchedValuesParameter is { } attributes)
		{
			// [IgnoreState] leaves out only the component's own renders here too.
			var isCompared = !isFirstRender && (attributes.Ignore is null || triggers.ParametersSet);
			if (CaptureAttributes(attributes, options, isCompared, triggers))
			{
				unseenAttributes = attributes.Name;
				unseen.Add(unseenAttributes);
			}
		}

		if (stateChanges.Count > 0)
			RemoveWhatTheParentExplains(stateChanges, triggers, unseen);
		if (stateChanges.Count > 0 && triggers.Parameters.Count > 0)
			RemoveWhatRepeatsTheParent(stateChanges, triggers, plan);
		var unobservedServices = plan.UnobservedServices;
		foreach (var member in plan.TrustedMembers)
		{
			if (!CanChangeInPlace(member.Read(_component), ComparisonMode.Reference))
				continue;

			if (member.Kind == MemberKind.InjectedService)
				unobservedServices = [.. unobservedServices, member.DisplayName];
			else
				unseen.Add(member.DisplayName);
		}

		var unobservedFields = unseen.Count == 0 ? plan.UnobservedFields : [.. plan.UnobservedFields.Union(unseen)];
		var (verdict, reason) = isFirstRender
			? (RenderVerdict.FirstRender, RenderReason.None)
			: Judge(options, unobservedFields.Length > 0 || unobservedServices.Length > 0, triggers, stateChanges);
		var rendersInLastSecond = CountRendersInLastSecond();

		return new PendingRender(
			this,
			verdict,
			reason,
			triggers,
			stateChanges,
			unobservedFields,
			unobservedServices,
			unseenAttributes,
			rendersInLastSecond,
			options.FrequentRenderThreshold > 0 && rendersInLastSecond > options.FrequentRenderThreshold
		);
	}

	/// <summary>docs/how-it-works.md describes these rules, in this order. Change both together.</summary>
	private static (RenderVerdict Verdict, RenderReason Reason) Judge(
		TrackingOptions options,
		bool hasUnobservedMembers,
		RenderTriggers triggers,
		List<FieldChange> stateChanges
	)
	{
		var hasChangedParameter = triggers.Parameters.Any(p => p.Kind == ParameterChangeKind.Changed);
		if (hasChangedParameter || stateChanges.Count > 0)
			return (RenderVerdict.Necessary, RenderReason.None);
		if (triggers.IsIntentional)
			return (RenderVerdict.Necessary, RenderReason.Intentional);

		if (!options.DetectAvoidableRenders)
			return (RenderVerdict.Undetermined, RenderReason.DetectionDisabled);
		if (!triggers.HasObservedTrigger)
		{
			var reason = triggers.IsLifecycleContinuation ? RenderReason.LifecycleContinuation : RenderReason.NoObservedTrigger;
			return (RenderVerdict.Undetermined, reason);
		}

		var areParametersUnseen = triggers.ParametersSet && !options.TrackParameterChanges;
		if (areParametersUnseen)
			return (RenderVerdict.Undetermined, RenderReason.ParametersNotTracked);
		if (triggers.Parameters.Any(p => p.Kind == ParameterChangeKind.CannotCompare))
			return (RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared);

		// Whoever asked: a parent's render can be what shows a change inside a service or a mutable object.
		if (hasUnobservedMembers)
			return (RenderVerdict.Undetermined, RenderReason.UnobservedState);
		if (triggers.IsLifecycleContinuation)
			return (RenderVerdict.Undetermined, RenderReason.LifecycleContinuation);

		var isAskedForByTheComponentItself = triggers.Events.Count > 0 || triggers.StateHasChangedCalls > 0;
		return (
			RenderVerdict.Avoidable,
			isAskedForByTheComponentItself ? RenderReason.NoTrackedStateChanged : RenderReason.ParametersUnchanged
		);
	}

	private RenderTriggers SettleCollections(
		RenderTriggers triggers,
		FieldPlan plan,
		List<FieldChange>? stateChanges,
		List<string> unseen
	) => triggers with { Parameters = [.. triggers.Parameters.Select(p => SettleByItsCopies(p, plan, stateChanges, unseen))] };

	/// <summary>
	/// What became of a parameter that's compared by its items, going by the copies of this render and the last one. A
	/// change the component made and already rendered isn't one, and a change nobody has rendered yet is, even if the
	/// component made it to the same collection the parent then passed again. A first render compares nothing else, so it
	/// has no <paramref name="stateChanges"/>.
	/// </summary>
	private ParameterChange SettleByItsCopies(
		ParameterChange parameter,
		FieldPlan plan,
		List<FieldChange>? stateChanges,
		List<string> unseen
	)
	{
		var isComparedByItsItems =
			_catalog!.TryGetParameter(parameter.Name, out var found) && found.IsComparedByItsItems(parameter.Current);
		var index = isComparedByItsItems ? Array.FindIndex(plan.Members, m => m.Holds(found.Property)) : -1;
		if (index < 0)
			return parameter;

		var member = plan.Members[index];
		var hasChanged =
			stateChanges?.Exists(change => change.Name == member.DisplayName) ?? DiffersFromAnyOlderCopy(index, member, unseen);
		if (hasChanged)
		{
			var isReplacedByTheComponent = member.Ignore is null && !IsHolding(member, parameter.Current, unseen);
			var kind = isReplacedByTheComponent ? CompareWithTheLastCopy(parameter.Current, index) : ParameterChangeKind.Changed;
			return parameter with { Kind = kind };
		}

		// Equal copies only mean nothing changed when both are of all there is, and no element can change in place.
		var copiesShowEveryChange =
			!unseen.Contains(member.DisplayName)
			&& (parameter.Current is null || ValueComparer.CollectionCopyShowsEveryChange(parameter.Current.GetType()));
		return parameter with { Kind = copiesShowEveryChange ? ParameterChangeKind.Unchanged : ParameterChangeKind.CannotCompare };
	}

	/// <summary>For a first render, whose copy may follow one from before the settings changed, or none at all.</summary>
	private bool DiffersFromAnyOlderCopy(int index, TrackedMember member, List<string> unseen)
	{
		// CaptureState has swapped them: this render's values are the next one's previous ones.
		var (older, current) = (_currentState[index], _previousState[index]);
		if (ReferenceEquals(current, _unread))
			return false;

		return ReferenceEquals(older, _unread) || !AreEqualOrUnseen(member.DisplayName, older, current, ComparisonMode.Collection, unseen);
	}

	/// <summary>
	/// Whose change it is when the component holds another collection than it was passed: its own if the parent passed the
	/// items of the last render, and the parent's if not, whatever the component then made of them. If a component sorts or
	/// filters its items, the last render's aren't the ones the parent passed then, so the parent gets the blame for both.
	/// </summary>
	private ParameterChangeKind CompareWithTheLastCopy(object? passed, int index)
	{
		try
		{
			var copy = Capture(passed, ComparisonMode.Collection);
			var isTheSame = ValueComparer.AreEqual(_currentState[index], copy, ComparisonMode.Collection);
			return isTheSame ? ParameterChangeKind.Unchanged : ParameterChangeKind.Changed;
		}
		catch (Exception exception)
		{
			ReportOnce(TrackingFailure.State, exception);
			return ParameterChangeKind.CannotCompare;
		}
	}

	private bool IsHolding(TrackedMember member, object? value, List<string> unseen) =>
		AreEqualOrUnseen(member.DisplayName, value, CaptureOrUnread(member, ComparisonMode.Reference), ComparisonMode.Reference, unseen);

	/// <summary>
	/// A parameter that differs from the last render because the parent passed something new is reported by the
	/// parameter diff, so it isn't a change of the component's own. One the diff calls unchanged was assigned by the
	/// component itself before the parent passed the same value back, as two-way binding does.
	/// </summary>
	private void RemoveWhatTheParentExplains(List<FieldChange> stateChanges, RenderTriggers triggers, List<string> unseen) =>
		stateChanges.RemoveAll(change =>
			change.IsParameter
			&& triggers.Parameters.Any(p =>
				string.Equals(p.Name, change.Name, StringComparison.OrdinalIgnoreCase) && IsExplainedBy(p.Kind, change, unseen)
			)
		);

	/// <summary>
	/// A new instance equal to the one it replaced explains a new reference, never a new value. If the value differs
	/// from the last render's, the component assigned it, before the parent passed its own or after (in
	/// <c>OnParametersSet</c>, say). If the two can't be compared, nothing says the component changed it, so it's unseen.
	/// </summary>
	private bool IsExplainedBy(ParameterChangeKind kind, FieldChange change, List<string> unseen) =>
		kind switch
		{
			ParameterChangeKind.Unchanged => false,
			ParameterChangeKind.EqualValue => AreEqualOrUnseen(change.Name, change.Previous, change.Current, ComparisonMode.Value, unseen),
			_ => true,
		};

	/// <summary>
	/// The same parameter can be in the plan under another name, or more than once. What only repeats a change the parent
	/// passed, from the same value to the same value, isn't listed again. The parent's own entry stays, so this never
	/// moves a verdict.
	/// </summary>
	private void RemoveWhatRepeatsTheParent(List<FieldChange> stateChanges, RenderTriggers triggers, FieldPlan plan) =>
		stateChanges.RemoveAll(change =>
		{
			var member = Array.Find(plan.Members, m => m.DisplayName == change.Name)!;
			// The last one: the component can change it again after the parent passed the others.
			var passed = triggers.Parameters.LastOrDefault(p =>
				_catalog!.TryGetParameter(p.Name, out var parameter) && member.IsSameParameterAs(parameter.Property)
			);
			return passed is { Kind: ParameterChangeKind.Changed }
				&& IsTheSame(passed.Previous, change.Previous)
				&& IsTheSame(passed.Current, change.Current);
		});

	/// <summary>The same object, or an equal simple value. It never asks an object's own <c>Equals</c>, which may compare too little.</summary>
	private static bool IsTheSame(object? a, object? b) =>
		ReferenceEquals(a, b)
		|| (a is not null && ValueComparer.IsSimpleType(a.GetType()) && ValueComparer.AreEqual(a, b, ComparisonMode.Value));

	private FieldPlan PlanFor(TrackingOptions options)
	{
		if (ReferenceEquals(_planOptions, options))
			return _plan;

		var plan = _catalog!.GetPlan(options);
		if (!ReferenceEquals(plan, _plan))
		{
			// A first render compares no state, but still says whether the parent passed a collection with other items.
			_previousState = Array.ConvertAll(plan.Members, LastCaptured);
			_currentState = new object?[plan.Members.Length];
			_plan = plan;
			ReportOnce(TrackingFailure.State, plan.LoadFailure);
		}

		// With the settings, not the plan: components with nothing to compare share one plan under any settings.
		_hasBaseline = false;
		_planOptions = options;
		return plan;
	}

	/// <summary>What the last tracked render captured of a member, even under other settings, or unread if it didn't.</summary>
	private object? LastCaptured(TrackedMember member)
	{
		var index = Array.FindIndex(_plan.Members, m => m.DeclaringType == member.DeclaringType && m.DisplayName == member.DisplayName);
		return index < 0 ? _unread : _previousState[index];
	}

	/// <param name="plan">The members to capture.</param>
	/// <param name="compare">Whether to compare with the previous render's values.</param>
	/// <param name="unseen">
	/// Members a change could have gone unseen in this time: ones that couldn't be read now or at the last render, ones
	/// that couldn't be compared, references that have just been set or are to another component, objects of a mutable
	/// class derived from the declared one, and collections that are too long to copy whole or hold more than their items.
	/// </param>
	private List<FieldChange> CaptureState(FieldPlan plan, bool compare, out List<string> unseen)
	{
		var changes = new List<FieldChange>();
		unseen = [];
		for (var i = 0; i < plan.Members.Length; i++)
		{
			var member = plan.Members[i];
			var mode = plan.Modes[i];
			var previous = _previousState[i];
			var captured = CaptureOrUnread(member, mode);
			_currentState[i] = captured;

			// An older value won't do instead: whether it matches or not says nothing about what the last render showed.
			var isMissingAValue = ReferenceEquals(captured, _unread) || (compare && ReferenceEquals(previous, _unread));
			if (member.HoldsCode && !isMissingAValue)
			{
				var kind = compare ? ParameterDiff.ClassifyCodeSinceTheLastRender(previous, captured) : ParameterChangeKind.Unchanged;
				if (kind == ParameterChangeKind.Changed && plan.ReportsParameters)
					changes.Add(new(member.DisplayName, previous, captured, IsParameter: true));
				else if (kind != ParameterChangeKind.Unchanged)
					unseen.Add(member.DisplayName);
				continue;
			}

			var isToSomethingElse =
				member.ValueOfReferenceToItsOwnType is { } value && !isMissingAValue && !IsNullOrToThisComponent(captured, value);
			var canMissAChange =
				captured is CollectionSnapshot { ShowsEveryChange: false }
				|| (compare && previous is CollectionSnapshot { ShowsEveryChange: false })
				|| (member.CanHoldASubclass && !isMissingAValue && CanChangeInPlace(captured, mode));
			if (isMissingAValue || isToSomethingElse || canMissAChange)
				unseen.Add(member.DisplayName);
			if (!compare || isMissingAValue || AreEqualOrUnseen(member.DisplayName, previous, captured, mode, unseen))
				continue;

			// Blazor sets an element's reference again whenever it recreates the element, and an unset one isn't null.
			var isReferenceArriving = mode == ComparisonMode.LateReference && previous is null or ElementReference;
			if (isReferenceArriving)
				unseen.Add(member.DisplayName);
			else
				changes.Add(new(member.DisplayName, previous, captured, member.Kind == MemberKind.Parameter));
		}

		(_previousState, _currentState) = (_currentState, _previousState);
		return changes;
	}

	/// <summary>
	/// Copies the captured attributes, and says whether they could have changed since the last copy without the parent
	/// passing a change. The component can change them too, and nothing says who did, so that's unseen, never a state change.
	/// </summary>
	private bool CaptureAttributes(ParameterMember attributes, TrackingOptions options, bool compare, RenderTriggers triggers)
	{
		var previous = _previousAttributes;
		_previousAttributes = _unread;
		var isSettled = !compare;
		try
		{
			_previousAttributes = attributes.Read(_component) is { } value ? ValueComparer.CopyAttributes(value) ?? _unread : null;
			var areLeftOut = !options.TrackParameterChanges && _previousAttributes is not (null or AttributePair[] { Length: 0 });
			if (!isSettled && !areLeftOut)
			{
				isSettled = ParameterDiff.AreSurelyEqual(previous, _previousAttributes, out var failure);
				ReportOnce(TrackingFailure.State, failure);
			}
		}
		catch (Exception exception)
		{
			ReportOnce(TrackingFailure.State, exception);
		}

		return !isSettled
			&& !triggers.Parameters.Any(p => p.Kind == ParameterChangeKind.Changed && p.Name == _catalog!.UnmatchedValuesParameter!.Name);
	}

	/// <summary>Whether a value can change without being replaced, by its own type instead of the one its member is declared as.</summary>
	private bool CanChangeInPlace(object? value, ComparisonMode mode)
	{
		// A copy says it itself.
		if (value is null or CollectionSnapshot)
			return false;

		var type = value.GetType();
		var cannotChange =
			mode == ComparisonMode.Collection
				? ValueComparer.CollectionCopyShowsEveryChange(type)
				: ValueComparer.CannotChangeInPlace(type);
		if (!cannotChange)
			ReportOnce(TrackingFailure.State, ValueComparer.LoadFailureOf(type));
		return !cannotChange;
	}

	/// <summary>Whether a <c>DotNetObjectReference</c> hands out nothing but this component, whose state is tracked already.</summary>
	private bool IsNullOrToThisComponent(object? reference, PropertyInfo value)
	{
		try
		{
			return reference is null || ReferenceEquals(value.GetValue(reference), _component);
		}
		catch (Exception)
		{
			// It throws once it's disposed, and then nothing says what it was to.
			return false;
		}
	}

	/// <summary>One member that can't be read (a throwing getter, a collection changed mid-copy) doesn't stop the rest.</summary>
	private object? CaptureOrUnread(TrackedMember member, ComparisonMode mode)
	{
		try
		{
			return Capture(member.Read(_component), mode);
		}
		catch (Exception exception)
		{
			ReportOnce(TrackingFailure.State, exception);
			return _unread;
		}
	}

	private object? Capture(object? value, ComparisonMode mode)
	{
		var captured = ValueComparer.Capture(value, mode);
		ReportOnce(TrackingFailure.State, (captured as CollectionSnapshot)?.LoadFailure);
		return captured;
	}

	/// <summary>
	/// Whether two values are equal. If an <c>Equals</c> throws, the member is unseen and no change is claimed, for this
	/// render only: both values were read, so the next render still has this one's to compare with.
	/// </summary>
	private bool AreEqualOrUnseen(string name, object? previous, object? current, ComparisonMode mode, List<string> unseen)
	{
		try
		{
			var areEqual = ValueComparer.AreEqual(previous, current, mode);
			var isNewButEqual = areEqual && !ReferenceEquals(previous, current) && current is not CollectionSnapshot;
			if (isNewButEqual)
				ReportOnce(TrackingFailure.State, ValueComparer.LoadFailureOf(current!.GetType()));
			return areEqual;
		}
		catch (Exception exception)
		{
			ReportOnce(TrackingFailure.State, exception);
			unseen.Add(name);
			return true;
		}
	}

	/// <summary>What asked for a render since the last time this was called. It starts over from nothing.</summary>
	private RenderTriggers TakeTriggers()
	{
		var triggers = new RenderTriggers(
			_parametersSet,
			(IReadOnlyList<ParameterChange>?)_pendingParameterChanges ?? [],
			(IReadOnlyList<string>?)_pendingEvents ?? [],
			Interlocked.Exchange(ref _stateHasChangedCalls, 0),
			Volatile.Read(ref _pendingLifecycleTasks) > 0
		)
		{
			IsIntentional = Interlocked.Exchange(ref _isIntentional, 0) != 0,
			StateHasChangedViaInvokeAsync = Interlocked.Exchange(ref _stateHasChangedViaInvokeAsync, 0),
		};

		_parametersSet = false;
		_pendingParameterChanges = null;
		_pendingEvents = null;
		return triggers;
	}

	/// <summary>Counts the renders in the last 1,000 milliseconds, this one included.</summary>
	private int CountRendersInLastSecond()
	{
		var now = _clock.GetElapsedTime(0).Ticks / TimeSpan.TicksPerMillisecond;
		if (now != _lastRenderMillisecond)
		{
			_rendersByMillisecond.Enqueue((now, _renderCount - 1));
			_lastRenderMillisecond = now;
		}

		while (_rendersByMillisecond.Peek().Millisecond <= now - 1_000)
			_rendersByMillisecond.Dequeue();
		return _renderCount - _rendersByMillisecond.Peek().RendersBefore;
	}

	private void ForgetBaseline()
	{
		_hasBaseline = false;
		_planOptions = null;
		_ = TakeTriggers();
	}

	private void Fail(TrackingFailure failure, Exception exception)
	{
		_isDisabled = true;
		ReportOnce(failure, exception);
	}

	private void ReportOnce(TrackingFailure failure, Exception? exception)
	{
		if (exception is null || !TrackedFieldCatalog.TryMarkFailureReported(_componentType, failure))
			return;

		try
		{
			_context?.ReportFailure(failure, _componentType, exception);
		}
		catch
		{
			// Reporting a failure must never become a second one in the user's render.
		}
	}

	/// <summary>Which renderer drew the component, and whether it's interactive (net9+). Extra detail only: if it can't be read, the event just goes without it.</summary>
	private (string? Name, bool? IsInteractive) RendererInfo()
	{
#if NET9_0_OR_GREATER
		try
		{
			var renderHandle = ComponentInternals.RenderHandle(_component);
			return renderHandle.IsInitialized ? (renderHandle.RendererInfo.Name, renderHandle.RendererInfo.IsInteractive) : (null, null);
		}
		catch (Exception)
		{
			return (null, null);
		}
#else
		return (null, null);
#endif
	}

	/// <summary>Reads the handler an <see cref="EventCallbackWorkItem"/> invokes.</summary>
	internal delegate MulticastDelegate ReadEventHandler(ref EventCallbackWorkItem workItem);

	private readonly record struct PendingRender(
		ComponentRenderTracker Tracker,
		RenderVerdict Verdict,
		RenderReason Reason,
		RenderTriggers Triggers,
		List<FieldChange> StateChanges,
		string[] UnobservedFields,
		string[] UnobservedServices,
		string? UnseenCapturedAttributes,
		int RendersInLastSecond,
		bool IsFrequent
	)
	{
		public RenderEvent ToEvent(TimeSpan? duration)
		{
			var renderer = Tracker.RendererInfo();
			return new(
				Tracker._componentType,
				Tracker._catalog!.FriendlyName,
				Tracker._renderCount,
				Verdict,
				Reason,
				Triggers,
				StateChanges,
				UnobservedFields,
				duration,
				RendersInLastSecond,
				IsFrequent,
				renderer.Name,
				DateTimeOffset.UtcNow
			)
			{
				IsInteractive = renderer.IsInteractive,
				UnobservedServices = UnobservedServices,
				UnseenCapturedAttributes = UnseenCapturedAttributes,
			};
		}
	}
}
