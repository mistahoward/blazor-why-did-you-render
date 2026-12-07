using System.Collections;
using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Holds the current <see cref="TrackingOptions"/> for the whole app: one subscription to configuration
/// changes, however many circuits or sessions there are. A reload with invalid settings keeps the last good
/// snapshot instead of breaking every render; invalid or unreadable settings at startup switch tracking off until a
/// reload fixes them. With tracking switched off in the settings, invalid ones are only a warning.
/// </summary>
internal sealed class WhyDidYouRenderOptionsHolder : IDisposable
{
	private static readonly PropertyInfo[] _settings = typeof(WhyDidYouRenderConfig).GetProperties(
		BindingFlags.Public | BindingFlags.Instance
	);

	private readonly object _reloadLock = new();
	private readonly ILogger _logger;
	private readonly IHostEnvironment? _serverEnvironment;
	private readonly IDisposable? _subscription;
	private TrackingOptions _current = TrackingOptions.Disabled;
	private object?[] _lastInputs = [];
	private IReadOnlyList<string> _lastWarnings = [];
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
		try
		{
			var config = monitor.CurrentValue;
			_lastInputs = InputsOf(config);
			_current = Build(config, isStartup: true) ?? TrackingOptions.Disabled;
		}
		catch (Exception exception)
		{
			LogMessages.ConfigurationInvalidAtStartup(_logger, DescribeUnreadable(exception));
		}

		_subscription = monitor.OnChange(Reload);
	}

	public TrackingOptions Current => Volatile.Read(ref _current);

	public void Dispose() => _subscription?.Dispose();

	/// <summary>
	/// Names the settings a configuration binder exception is about, and the exception's type. Its message and inner
	/// exceptions stay out of the log: they quote the value, or hold whatever the app's own code put there, and either
	/// could be a secret.
	/// </summary>
	private static string DescribeUnreadable(Exception exception)
	{
		// The binder quotes the path of the setting it couldn't convert: 'WhyDidYouRender:Output'.
		var messageParts = exception.Message.Split('\'', ':');
		var settingNames = _settings.Select(setting => setting.Name).Intersect(messageParts, StringComparer.OrdinalIgnoreCase).ToList();
		var what = settingNames.Count == 0 ? "the settings" : string.Join(", ", settingNames);
		return $"{what} couldn't be read ({exception.GetType()}). The exception's message isn't logged, because it can contain a setting's value.";
	}

	/// <summary>
	/// A bound section reloads when any key in the file changes, even one that isn't ours. Equal settings keep the same
	/// snapshot, because a new one makes every component's next render a first render again.
	/// </summary>
	private void Reload(WhyDidYouRenderConfig config)
	{
		lock (_reloadLock)
		{
			var inputs = InputsOf(config);
			if (AreEqual(inputs, _lastInputs))
				return;
			var options = Build(config, isStartup: false);
			// Null: the reload was rejected, so the current snapshot and its inputs stay the ones to compare with.
			if (options is null)
				return;
			_lastInputs = inputs;
			Volatile.Write(ref _current, options);
		}
	}

	/// <summary>
	/// Every public setting, lists by their items, and the server's environment: all that <see cref="Build"/> reads.
	/// Read by reflection, so a new setting can't be left out of the comparison.
	/// </summary>
	private object?[] InputsOf(WhyDidYouRenderConfig config) =>
		[.. _settings.Select(setting => ItemsOrValue(setting.GetValue(config))), _serverEnvironment?.EnvironmentName];

	private static object? ItemsOrValue(object? value) =>
		value is IEnumerable items and not string ? items.Cast<object?>().ToArray() : value;

	private static bool AreEqual(object?[] inputs, object?[] previous) =>
		inputs.Length == previous.Length
		&& inputs
			.Zip(previous)
			.All(pair =>
				pair is (object?[] items, object?[] previousItems) ? items.SequenceEqual(previousItems) : Equals(pair.First, pair.Second)
			);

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

	/// <returns>The new snapshot, or null when a reload is invalid and the current snapshot stays.</returns>
	private TrackingOptions? Build(WhyDidYouRenderConfig config, bool isStartup)
	{
		var validation = WhyDidYouRenderConfigValidator.Validate(config);
		var errors = string.Join(" ", validation.Errors);
		// Settings nobody is using shouldn't stop the app or read as an error, but they will once tracking is turned on.
		var isIgnoringInvalidSettings = !validation.IsValid && !config.Enabled;
		LogNewWarnings(
			isIgnoringInvalidSettings
				?
				[
					.. validation.Warnings,
					$"Tracking is off, so these invalid settings are ignored. Fix them before turning it on: {errors}",
				]
				: validation.Warnings
		);

		if (validation.IsValid)
		{
			var options = TrackingOptions.From(config, OperatingSystem.IsBrowser(), _serverEnvironment);
			// With tracking off nothing is written anywhere, so saying why the browser console is quiet waits until it's on.
			var isQuietBecauseOfTheGuard = config.Enabled && options.IsBrowserConsoleHeldBack;
			if (isQuietBecauseOfTheGuard && Interlocked.Exchange(ref _hasLoggedBrowserConsoleHeldBack, 1) == 0)
				LogMessages.BrowserConsoleHeldBack(_logger, _serverEnvironment!.EnvironmentName);
			return options;
		}

		if (isIgnoringInvalidSettings)
			return TrackingOptions.Disabled;

		if (isStartup)
		{
			LogMessages.ConfigurationInvalidAtStartup(_logger, errors);
			return TrackingOptions.Disabled;
		}

		LogMessages.ConfigurationInvalidOnReload(_logger, errors);
		return null;
	}

	/// <summary>
	/// Logs the warnings the last settings didn't have, so a warning that stays isn't repeated every time the file reloads.
	/// One that goes away and comes back is logged again.
	/// </summary>
	private void LogNewWarnings(IReadOnlyList<string> warnings)
	{
		foreach (var warning in warnings.Except(_lastWarnings))
			LogMessages.ConfigurationWarning(_logger, warning);
		_lastWarnings = warnings;
	}
}
