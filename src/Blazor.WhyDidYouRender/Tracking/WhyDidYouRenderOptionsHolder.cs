using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Holds the current <see cref="TrackingOptions"/> for the whole app: one subscription to configuration
/// changes, however many circuits or sessions there are. A reload with invalid settings keeps the last good
/// snapshot instead of breaking every render; invalid settings at startup switch tracking off.
/// </summary>
internal sealed class WhyDidYouRenderOptionsHolder : IDisposable
{
	private readonly ILogger _logger;
	private readonly IDisposable? _subscription;
	private TrackingOptions _current;

	public WhyDidYouRenderOptionsHolder(IOptionsMonitor<WhyDidYouRenderConfig> monitor, ILoggerFactory loggerFactory)
	{
		_logger = loggerFactory.CreateLogger(LogCategories.Library);
		_current = Build(monitor.CurrentValue, previous: null);
		_subscription = monitor.OnChange(config => Volatile.Write(ref _current, Build(config, Volatile.Read(ref _current))));
	}

	public TrackingOptions Current => Volatile.Read(ref _current);

	public void Dispose() => _subscription?.Dispose();

	private TrackingOptions Build(WhyDidYouRenderConfig config, TrackingOptions? previous)
	{
		var validation = WhyDidYouRenderConfigValidator.Validate(config);
		foreach (var warning in validation.Warnings)
			LogMessages.ConfigurationWarning(_logger, warning);

		if (validation.IsValid)
			return TrackingOptions.From(config);

		var errors = string.Join(" ", validation.Errors);
		if (previous is null)
		{
			LogMessages.ConfigurationInvalidAtStartup(_logger, errors);
			return TrackingOptions.Disabled;
		}

		LogMessages.ConfigurationInvalidOnReload(_logger, errors);
		return previous;
	}
}
