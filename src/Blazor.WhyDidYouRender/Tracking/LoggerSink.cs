using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Writes each render to <c>ILogger</c> under <see cref="LogCategories.Renders"/>: Warning for avoidable and
/// frequent renders and for warnings about a component, Information for the rest. Nothing is formatted unless that level is on.
/// </summary>
internal sealed class LoggerSink(ILoggerFactory loggerFactory) : IRenderEventSink
{
	private readonly ILogger _logger = loggerFactory.CreateLogger(LogCategories.Renders);

	public string Name => "logger";

	public bool IsEnabled(TrackingOptions options) => options.WritesToLogger;

	public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
	{
		var isWorthAttention = renderEvent.Verdict == RenderVerdict.Avoidable || renderEvent.IsFrequent;
		var level = isWorthAttention ? LogLevel.Warning : LogLevel.Information;
		if (!_logger.IsEnabled(level))
			return;

		var view = RenderEventFormatter.Format(renderEvent, options);
		LogMessages.Render(_logger, level, renderEvent.ComponentName, renderEvent.RenderNumber, view.Verdict, view.Details, session.Id);
	}

	public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
	{
		if (!_logger.IsEnabled(LogLevel.Warning))
			return;

		var view = RenderEventFormatter.FormatWarning(warning);
		LogMessages.StateHasChangedOffRendererThread(_logger, warning.ComponentName, view.Advice, session.Id);
	}
}
