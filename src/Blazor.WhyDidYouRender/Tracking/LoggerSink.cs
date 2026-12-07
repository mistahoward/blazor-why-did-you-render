using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Writes each render to <c>ILogger</c> under <see cref="LogCategories.Renders"/>: Warning for avoidable and
/// frequent renders and for warnings about a component, Information for the rest. Nothing is formatted unless that level is on.
/// </summary>
internal sealed class LoggerSink(ILoggerFactory loggerFactory) : IRenderEventSink
{
	private ILogger? _logger;

	public string Name => "logger";

	public bool IsEnabled(TrackingOptions options) => options.WritesToLogger;

	public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
	{
		var level = RenderEventFormatter.SeverityOf(renderEvent) == RenderSeverity.Warning ? LogLevel.Warning : LogLevel.Information;
		var logger = Logger();
		if (!logger.IsEnabled(level))
			return;

		var view = RenderEventFormatter.Format(renderEvent, options);
		LogMessages.Render(logger, level, renderEvent.ComponentName, renderEvent.RenderNumber, view.Verdict, view.Details, session.Id);
	}

	public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
	{
		var logger = Logger();
		if (!logger.IsEnabled(LogLevel.Warning))
			return;

		var view = RenderEventFormatter.FormatWarning(warning);
		switch (warning.Kind)
		{
			case TrackingWarningKind.StateHasChangedOffRendererThread:
				LogMessages.StateHasChangedOffRendererThread(logger, view.Component, view.Advice, session.Id);
				break;
			default:
				LogMessages.OtherWarning(logger, view.Component, view.Problem, view.Advice, session.Id);
				break;
		}
	}

	/// <summary>
	/// Created on the first write, not in the constructor, so a provider that throws fails this output and not the lookup
	/// of all of them. Every session shares this sink, so a failure isn't kept: the next session tries again.
	/// </summary>
	private ILogger Logger()
	{
		var current = Volatile.Read(ref _logger);
		if (current is not null)
			return current;

		var created = loggerFactory.CreateLogger(LogCategories.Renders);
		return Interlocked.CompareExchange(ref _logger, created, null) ?? created;
	}
}
