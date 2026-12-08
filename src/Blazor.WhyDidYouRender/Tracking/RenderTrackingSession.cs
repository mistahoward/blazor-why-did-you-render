using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// One per DI scope. Trackers publish to it, and it hands each event to the outputs the options ask for.
/// A static SSR request costs almost nothing: the outputs are looked up on the first event, not before.
/// </summary>
internal sealed class RenderTrackingSession : IRenderTrackingContext, IRenderTrackingSession, IDisposable, IAsyncDisposable
{
	private readonly WhyDidYouRenderOptionsHolder _options;
	private readonly IServiceProvider _services;
	private readonly ILogger _logger;
	private SinkSet? _sinkSet;
	private int _isDisposed;

	public RenderTrackingSession(WhyDidYouRenderOptionsHolder options, IServiceProvider services, ILoggerFactory loggerFactory)
	{
		_options = options;
		_services = services;
		_logger = NonThrowingLogger.Create(loggerFactory);
		Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
		LogMessages.SessionStarted(_logger, Id);
	}

	public string Id { get; }

	public TrackingOptions Options => _options.Current;

	public void Publish(RenderEvent renderEvent) =>
		WriteToSinks(renderEvent, static (sink, item, session, options) => sink.Write(item, session, options));

	public void PublishWarning(TrackingWarning warning) =>
		WriteToSinks(warning, static (sink, item, session, options) => sink.WriteWarning(item, session, options));

	private void WriteToSinks<TItem>(TItem item, Action<IRenderEventSink, TItem, IRenderTrackingSession, TrackingOptions> write)
	{
		if (Volatile.Read(ref _isDisposed) != 0)
			return;

		var options = Options;
		var sinkSet = Sinks();
		for (var i = 0; i < sinkSet.Sinks.Length; i++)
		{
			var sink = sinkSet.Sinks[i];
			if (Volatile.Read(ref sinkSet.Failed[i]) != 0 || !sink.IsEnabled(options))
				continue;

			try
			{
				write(sink, item, this, options);
			}
			catch (Exception exception)
			{
				// One output failing turns off that output for this session, and nothing else.
				if (Interlocked.Exchange(ref sinkSet.Failed[i], 1) == 0)
					LogMessages.OutputFailed(_logger, sink.Name, Id, exception);
			}
		}
	}

	public void ReportFailure(TrackingFailure failure, Type componentType, Exception exception)
	{
		try
		{
			// Not the catalog's name for it: building the catalog can be what failed.
			LogMessages.TrackingFailed(_logger, TypeNames.Of(componentType), failure, LogMessages.OutcomeOf(failure), exception);
		}
		catch (Exception)
		{
			// Reading the type's name can throw too, and reporting a failure must never become a second one.
		}
	}

	public void Dispose() => Interlocked.Exchange(ref _isDisposed, 1);

	public ValueTask DisposeAsync()
	{
		Dispose();
		return ValueTask.CompletedTask;
	}

	private SinkSet Sinks()
	{
		var current = Volatile.Read(ref _sinkSet);
		if (current is not null)
			return current;

		var sinks = _services.GetServices<IRenderEventSink>().ToArray();
		var resolved = new SinkSet(sinks, new int[sinks.Length]);
		return Interlocked.CompareExchange(ref _sinkSet, resolved, null) ?? resolved;
	}

	/// <summary>The outputs and which of them have failed, swapped in together so they always match.</summary>
	private sealed record SinkSet(IRenderEventSink[] Sinks, int[] Failed);
}
