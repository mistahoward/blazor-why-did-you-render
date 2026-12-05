using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Holds the current <see cref="TrackingOptions"/> for the whole app: one subscription to configuration
/// changes, however many circuits or sessions there are. A reload with invalid settings keeps the last good
/// snapshot instead of breaking every render; invalid settings at startup switch tracking off. With tracking switched
/// off in the settings, invalid ones are only a warning.
/// </summary>
internal sealed class WhyDidYouRenderOptionsHolder : IDisposable
{
	private readonly ILogger _logger;
	private readonly IHostEnvironment? _serverEnvironment;
	private readonly IDisposable? _subscription;
	private TrackingOptions _current;
	private int _hasLoggedBrowserConsoleHeldBack;

	public WhyDidYouRenderOptionsHolder(
		IOptionsMonitor<WhyDidYouRenderConfig> monitor,
		ILoggerFactory loggerFactory,
		IServiceProvider services
	)
		: this(monitor, loggerFactory, FindServerEnvironment(services, WebHostEnvironmentType())) { }

	/// <param name="monitor">The settings.</param>
	/// <param name="loggerFactory">Where the library's own messages go.</param>
	/// <param name="serverEnvironment">The ASP.NET Core host's environment, or null when the app isn't served by ASP.NET Core.</param>
	internal WhyDidYouRenderOptionsHolder(
		IOptionsMonitor<WhyDidYouRenderConfig> monitor,
		ILoggerFactory loggerFactory,
		IHostEnvironment? serverEnvironment = null
	)
	{
		_logger = loggerFactory.CreateLogger(LogCategories.Library);
		_serverEnvironment = serverEnvironment;
		_current = Build(monitor.CurrentValue, previous: null);
		_subscription = monitor.OnChange(config => Volatile.Write(ref _current, Build(config, Volatile.Read(ref _current))));
	}

	public TrackingOptions Current => Volatile.Read(ref _current);

	public void Dispose() => _subscription?.Dispose();

	/// <summary>
	/// The environment of the ASP.NET Core host serving the app. <c>IHostEnvironment</c> alone can't tell a server from
	/// an app: MAUI registers one too, and there the browser console is the device's own. So it's ASP.NET Core's
	/// <c>IWebHostEnvironment</c>, which only a web host registers.
	/// </summary>
	internal static IHostEnvironment? FindServerEnvironment(IServiceProvider services, Type? webHostEnvironmentType) =>
		webHostEnvironmentType is null ? null : services.GetService(webHostEnvironmentType) as IHostEnvironment;

	/// <summary>Found by name, because this library doesn't reference ASP.NET Core. Null outside an ASP.NET Core app.</summary>
	private static Type? WebHostEnvironmentType()
	{
		try
		{
			return Type.GetType(
				"Microsoft.AspNetCore.Hosting.IWebHostEnvironment, Microsoft.AspNetCore.Hosting.Abstractions",
				throwOnError: false
			);
		}
		catch (Exception exception) when (exception is IOException or BadImageFormatException)
		{
			// The assembly is there but can't be loaded, so this isn't an ASP.NET Core server.
			return null;
		}
	}

	private TrackingOptions Build(WhyDidYouRenderConfig config, TrackingOptions? previous)
	{
		var validation = WhyDidYouRenderConfigValidator.Validate(config);
		foreach (var warning in validation.Warnings)
			LogMessages.ConfigurationWarning(_logger, warning);

		if (validation.IsValid)
		{
			var options = TrackingOptions.From(config, OperatingSystem.IsBrowser(), _serverEnvironment);
			// With tracking off nothing is written anywhere, so saying why the browser console is quiet waits until it's on.
			var isQuietBecauseOfTheGuard = config.Enabled && options.IsBrowserConsoleHeldBack;
			if (isQuietBecauseOfTheGuard && Interlocked.Exchange(ref _hasLoggedBrowserConsoleHeldBack, 1) == 0)
				LogMessages.BrowserConsoleHeldBack(_logger, _serverEnvironment!.EnvironmentName);
			return options;
		}

		var errors = string.Join(" ", validation.Errors);
		if (!config.Enabled)
		{
			// Settings nobody is using shouldn't stop the app or read as an error, but they will once tracking is turned on.
			LogMessages.ConfigurationWarning(
				_logger,
				$"Tracking is off, so these invalid settings are ignored. Fix them before turning it on: {errors}"
			);
			return TrackingOptions.Disabled;
		}

		if (previous is null)
		{
			LogMessages.ConfigurationInvalidAtStartup(_logger, errors);
			return TrackingOptions.Disabled;
		}

		LogMessages.ConfigurationInvalidOnReload(_logger, errors);
		return previous;
	}
}
