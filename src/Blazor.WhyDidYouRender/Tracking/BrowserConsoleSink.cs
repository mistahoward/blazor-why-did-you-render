using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// A render event as the browser console script draws it, already worded. <paramref name="Verdict"/> only picks the
/// color; <paramref name="VerdictText"/> is what people read.
/// </summary>
internal sealed record BrowserRenderMessage(
	string Title,
	RenderVerdict Verdict,
	string VerdictText,
	RenderSeverity Severity,
	string? Timing,
	BrowserRenderDetails? Details
);

/// <summary>What's inside a render's group. At Minimal verbosity there's none, and the render is a single line.</summary>
internal sealed record BrowserRenderDetails(
	string Headline,
	BrowserLabeledText? Triggers,
	BrowserChange[] Changes,
	string? MoreChanges,
	BrowserLabeledText? Tip,
	string Footer
);

/// <summary>A line whose label is drawn in a quieter color than its text.</summary>
internal sealed record BrowserLabeledText(string Label, string Text);

internal sealed record BrowserChange(string Kind, string Name, string Previous, string Current, string? Note);

/// <summary>A warning about a component, as the script draws it.</summary>
internal sealed record BrowserWarning(string Title, string Advice, string Footer);

/// <summary>One thing to draw: a render or a warning, never both.</summary>
internal sealed record BrowserEntry(BrowserRenderMessage? Render, BrowserWarning? Warning);

/// <summary>
/// What one <c>logBatch</c> call sends: the renders and warnings in the order they happened, a note if any were dropped
/// since the last batch got through, and the note the script shows for one it can't draw.
/// </summary>
internal sealed record BrowserBatch(BrowserEntry[] Entries, string? DroppedNote, string FailureNote);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(BrowserBatch))]
internal sealed partial class BrowserConsoleJsonContext : JsonSerializerContext;

/// <summary>
/// Draws renders in the user's own browser console. One per DI scope, so a circuit's renders only ever reach
/// that circuit's browser (v3 sent every user's renders to whichever browser connected last).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Write"/> runs on the render thread: it formats the event into plain strings there, so nothing
/// later touches the component's live objects, and queues it. One loop drains the queue in order and sends
/// everything waiting in a single <c>logBatch</c> call, so a burst of renders costs one round trip, not one
/// per render, and console groups never interleave.
/// </para>
/// <para>
/// A call that times out or finds the browser unreachable pauses output: those events are counted as
/// dropped, and the next event tries again and reports how many were lost. A script that won't load (a 404,
/// a path base, a content security policy) turns browser output off for the session with one warning.
/// Static and prerendered renders can't reach JavaScript, so they're skipped.
/// </para>
/// <para>
/// Once it's off in WebAssembly, where the logger output was only off because this one was on, events go to
/// <c>ILogger</c> instead (<see cref="TrackingOptions.FallsBackToLogger"/>). The ones queued before that are lost:
/// logging them later would mean wording every event for the log as well, in case the script doesn't load.
/// </para>
/// </remarks>
internal sealed class BrowserConsoleSink : IRenderEventSink, IAsyncDisposable, IDisposable
{
	/// <summary>
	/// The start of the SHA-256 of whydidyourender.ts. Change the script and <c>BrowserScriptContractTests</c> fails with
	/// the new value to put here. A constant, so trimming can't break it the way it could reading the assembly's version.
	/// </summary>
	public const string ScriptVersion = "60abde4abbe1";

	/// <summary>
	/// Where the Razor SDK serves the script from this package. The version makes the address new whenever the script
	/// changes, so a browser never runs one it cached before an upgrade, which wouldn't understand what this sends.
	/// </summary>
	public const string ModulePath = $"./_content/Blazor.WhyDidYouRender/whydidyourender.js?v={ScriptVersion}";

	private readonly IServiceProvider _services;
	private readonly ILogger _logger;
	private readonly LoggerSink _fallback;
	private readonly Channel<BrowserEntry> _queue;
	private readonly int _maxBatch;
	private readonly TimeSpan _callTimeout;
	private readonly CancellationTokenSource _stop = new();

	private IJSObjectReference? _module;

	/// <summary>For the loop's own log messages: only a write is handed the session. One sink per scope, so it's always the same id.</summary>
	private string _sessionId = "";
	private int _isLoopStarted;
	private int _isOff;
	private int _isPaused;
	private int _dropped;

	/// <remarks>
	/// The limits are round numbers, not measured ones. 500 waiting messages bound what a session with a slow browser keeps
	/// in memory. 100 in a call bound what the browser draws in one go, and what a failed call loses. 5 seconds is ample for
	/// a slow connection, and far less than the minute Blazor Server waits by default, while the queue would overflow.
	/// </remarks>
	public BrowserConsoleSink(IServiceProvider services, ILoggerFactory loggerFactory)
		: this(services, loggerFactory, capacity: 500, maxBatch: 100, callTimeout: TimeSpan.FromSeconds(5)) { }

	internal BrowserConsoleSink(IServiceProvider services, ILoggerFactory loggerFactory, int capacity, int maxBatch, TimeSpan callTimeout)
	{
		_services = services;
		_logger = NonThrowingLogger.Create(loggerFactory);
		_fallback = new LoggerSink(loggerFactory);
		_maxBatch = maxBatch;
		_callTimeout = callTimeout;
		_queue = Channel.CreateBounded<BrowserEntry>(
			new BoundedChannelOptions(capacity)
			{
				FullMode = BoundedChannelFullMode.DropOldest,
				SingleReader = true,
				SingleWriter = false,
			},
			_ => Interlocked.Increment(ref _dropped)
		);
	}

	public string Name => "browser console";

	/// <summary>The loop that drains the queue, so tests can wait for it to end. Nothing else waits on it.</summary>
	internal Task Loop { get; private set; } = Task.CompletedTask;

	private bool IsOff => Volatile.Read(ref _isOff) != 0;

	public bool IsEnabled(TrackingOptions options) => options.WritesToBrowserConsole && (!IsOff || options.FallsBackToLogger);

	public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
	{
		if (IsOff)
		{
			if (options.FallsBackToLogger)
				_fallback.Write(renderEvent, session, options);
			return;
		}

		var isStaticRender = renderEvent.IsInteractive == false;
		if (isStaticRender)
			return;

		Enqueue(new(ToMessage(renderEvent, session, options), null), session);
	}

	public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
	{
		if (IsOff)
		{
			if (options.FallsBackToLogger)
				_fallback.WriteWarning(warning, session, options);
			return;
		}

		var isStaticRender = warning.IsInteractive == false;
		if (isStaticRender)
			return;

		var view = RenderEventFormatter.FormatWarning(warning);
		Enqueue(new(null, new(view.Title, view.Advice, RenderEventFormatter.FormatSession(session.Id, warning.RendererName))), session);
	}

	private void Enqueue(BrowserEntry entry, IRenderTrackingSession session)
	{
		_sessionId = session.Id;
		_queue.Writer.TryWrite(entry);

		if (Interlocked.Exchange(ref _isLoopStarted, 1) == 0)
			Loop = DrainAsync();
	}

	public async ValueTask DisposeAsync()
	{
		// Don't wait on a call that's in flight: cancelling ends it, and the loop with it.
		await _stop.CancelAsync();
		_queue.Writer.TryComplete();
		await ReleaseModuleAsync();
	}

	/// <summary>
	/// For scopes disposed synchronously (a test host, a <c>using var scope</c>): a scoped service that only
	/// implemented <see cref="IAsyncDisposable"/> would make that throw. Releasing the module can't be waited
	/// on here, so it's started and left to finish.
	/// </summary>
	public void Dispose()
	{
		_stop.Cancel();
		_queue.Writer.TryComplete();
		_ = ReleaseModuleAsync();
	}

	private async Task ReleaseModuleAsync()
	{
		var module = Interlocked.Exchange(ref _module, null);
		if (module is null)
			return;

		try
		{
			await module.DisposeAsync();
		}
		catch (Exception)
		{
			// The browser is usually gone by now (a closed tab, a dropped circuit); there's nothing to release.
		}
	}

	private static BrowserRenderMessage ToMessage(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
	{
		var view = RenderEventFormatter.Format(renderEvent, options);
		return new(
			view.Title,
			renderEvent.Verdict,
			view.Verdict,
			view.Severity,
			RenderEventFormatter.FormatTiming(view),
			options.Verbosity == TrackingVerbosity.Minimal
				? null
				: ToDetails(view, RenderEventFormatter.FormatSession(session.Id, renderEvent.RendererName))
		);
	}

	private static BrowserRenderDetails ToDetails(RenderEventView view, string footer)
	{
		var changesNotListed = view.ChangesNotListed;
		return new(
			view.Headline,
			view.Triggers.Count == 0 ? null : new(RenderEventFormatter.TriggersLabel, string.Join(", ", view.Triggers)),
			[.. view.Changes.Select(c => new BrowserChange(c.Kind, c.Name, c.Previous, c.Current, c.Note))],
			changesNotListed == 0 ? null : RenderEventFormatter.FormatMoreChanges(changesNotListed),
			view.Tip is { } tip ? new(RenderEventFormatter.TipLabel, tip) : null,
			footer
		);
	}

	private async Task DrainAsync()
	{
		// Let the render that queued the first event finish before any JavaScript work starts.
		await Task.Yield();

		var reader = _queue.Reader;
		var batch = new List<BrowserEntry>(_maxBatch);
		try
		{
			while (await reader.WaitToReadAsync(_stop.Token))
			{
				while (batch.Count < _maxBatch && reader.TryRead(out var entry))
					batch.Add(entry);

				var isStillOn = await SendAsync(batch);
				batch.Clear();
				if (!isStillOn)
					return;
			}
		}
		catch (OperationCanceledException) when (_stop.IsCancellationRequested)
		{
			// Disposed: the scope (a circuit, a request) has ended.
		}
	}

	/// <returns>False once the session has ended, or browser output has turned itself off for good.</returns>
	private async Task<bool> SendAsync(List<BrowserEntry> batch)
	{
		var droppedBefore = Interlocked.Exchange(ref _dropped, 0);
		try
		{
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
			timeout.CancelAfter(_callTimeout);

			var module = Volatile.Read(ref _module) ?? await ImportAsync(timeout.Token);
			if (module is null)
				return false;

			// Sent as a string because JS interop would serialize the records by reflection, which trimming can break.
			var json = JsonSerializer.Serialize(
				new BrowserBatch(
					[.. batch],
					droppedBefore == 0 ? null : RenderEventFormatter.FormatDropped(droppedBefore),
					RenderEventFormatter.FailureNote
				),
				BrowserConsoleJsonContext.Default.BrowserBatch
			);
			await module.InvokeVoidAsync("logBatch", timeout.Token, json);
			Interlocked.Exchange(ref _isPaused, 0);
			return true;
		}
		catch (Exception) when (_stop.IsCancellationRequested)
		{
			// The session ended mid-call (a closed tab, a paused circuit), so however the call failed, nothing is wrong.
			return false;
		}
		catch (Exception exception) when (exception is JSDisconnectedException or OperationCanceledException)
		{
			Interlocked.Add(ref _dropped, droppedBefore + batch.Count);
			if (Interlocked.Exchange(ref _isPaused, 1) == 0)
				LogMessages.BrowserConsolePaused(_logger, _sessionId, exception);
			return true;
		}
		catch (Exception exception)
		{
			TurnOff();
			LogMessages.BrowserConsoleFailed(_logger, _sessionId, exception);
			return false;
		}
	}

	private async Task<IJSObjectReference?> ImportAsync(CancellationToken cancellationToken)
	{
		IJSRuntime? jsRuntime;
		try
		{
			// Not a constructor parameter: the outputs are created together, so a scope without one would lose them all.
			jsRuntime = _services.GetService<IJSRuntime>();
		}
		catch (ObjectDisposedException) when (!_stop.IsCancellationRequested)
		{
			// The scope is ending: it stops handing out services before it disposes the ones it made, this sink included.
			TurnOff();
			LogMessages.BrowserConsoleUnavailable(_logger, _sessionId, "its scope has ended");
			return null;
		}

		if (jsRuntime is null)
		{
			TurnOff();
			LogMessages.BrowserConsoleUnavailable(_logger, _sessionId, "there's no IJSRuntime in this scope");
			return null;
		}

		try
		{
			var module = await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
			return await KeepUnlessStoppedAsync(module);
		}
		catch (InvalidOperationException) when (!_stop.IsCancellationRequested)
		{
			// Static rendering: there's no browser connection to call, and there won't be one in this scope.
			TurnOff();
			LogMessages.BrowserConsoleUnavailable(_logger, _sessionId, "this scope renders statically");
			return null;
		}
		catch (JSException exception) when (!_stop.IsCancellationRequested)
		{
			TurnOff();
			LogMessages.BrowserScriptFailed(_logger, ModulePath, _sessionId, exception);
			return null;
		}
	}

	/// <summary>
	/// Keeps the module for later batches, unless the session ended while it was loading. Disposing cancels
	/// <see cref="_stop"/> and then takes the module; this stores the module and then checks <see cref="_stop"/>. So
	/// whichever runs last sees the other, and <see cref="ReleaseModuleAsync"/> hands the module to only one of them.
	/// </summary>
	private async Task<IJSObjectReference?> KeepUnlessStoppedAsync(IJSObjectReference module)
	{
		Interlocked.Exchange(ref _module, module);
		if (!_stop.IsCancellationRequested)
			return module;

		await ReleaseModuleAsync();
		return null;
	}

	private void TurnOff()
	{
		Interlocked.Exchange(ref _isOff, 1);
		_queue.Writer.TryComplete();
	}
}
