using System.Collections;
using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Holds the current <see cref="TrackingOptions"/> for the whole app: one subscription to configuration
/// changes, however many circuits or sessions there are. A reload with invalid or unreadable settings keeps the last good
/// snapshot instead of breaking every render; invalid or unreadable settings at startup switch tracking off until a
/// reload fixes them. With tracking switched off in the settings, invalid ones are only a warning. Under Native AOT,
/// tracking stays off whatever the settings say: see <see cref="FieldVisibility"/>.
/// </summary>
/// <remarks>
/// It reads the settings through the options factory and not <c>IOptionsMonitor</c>: once a monitor exists, a reload it
/// can't read throws out of the app's own <c>IConfigurationRoot.Reload()</c>, and its subscribers never hear of it.
/// </remarks>
internal sealed class WhyDidYouRenderOptionsHolder : IDisposable
{
	private static readonly PropertyInfo[] _settings = typeof(WhyDidYouRenderConfig).GetProperties(
		BindingFlags.Public | BindingFlags.Instance
	);

	private readonly ILogger _logger;
	private readonly IHostEnvironment? _serverEnvironment;
	private readonly bool _areFieldsHidden;
	private readonly IOptionsFactory<WhyDidYouRenderConfig> _factory;
	private readonly IDisposable[] _subscriptions;
	private TrackingOptions _current = TrackingOptions.Disabled;
	private object?[] _lastInputs = [];
	private IReadOnlyList<string> _lastWarnings = [];
	private string? _lastUnreadableProblem;
	private int _hasLoggedBrowserConsoleHeldBack;
	private int _hasLoggedFieldsHidden;

	/// <summary>0 when nobody is reading, otherwise how many reads were asked for since the thread that's reading began. It starts at 1 for the first read.</summary>
	private int _pendingReads = 1;

	public WhyDidYouRenderOptionsHolder(
		IOptionsFactory<WhyDidYouRenderConfig> factory,
		IEnumerable<IOptionsChangeTokenSource<WhyDidYouRenderConfig>> changeSources,
		ILoggerFactory loggerFactory,
		IServiceProvider services
	)
		: this(
			factory,
			changeSources,
			loggerFactory,
			FindServerEnvironment(services, WebHostEnvironmentType()),
			FieldVisibility.AreFieldsHidden
		) { }

	/// <param name="factory">Reads the settings.</param>
	/// <param name="changeSources">Say when to read them again.</param>
	/// <param name="loggerFactory">Where the library's own messages go.</param>
	/// <param name="serverEnvironment">The ASP.NET Core host's environment, or null when the app isn't served by ASP.NET Core.</param>
	/// <param name="areFieldsHidden">Whether reflection can't see fields, so tracking has to stay off.</param>
	internal WhyDidYouRenderOptionsHolder(
		IOptionsFactory<WhyDidYouRenderConfig> factory,
		IEnumerable<IOptionsChangeTokenSource<WhyDidYouRenderConfig>> changeSources,
		ILoggerFactory loggerFactory,
		IHostEnvironment? serverEnvironment = null,
		bool areFieldsHidden = false
	)
	{
		_logger = NonThrowingLogger.Create(loggerFactory);
		_serverEnvironment = serverEnvironment;
		_areFieldsHidden = areFieldsHidden;
		_factory = factory;
		// Subscribed before the first read, so a reload during it isn't missed.
		_subscriptions = [.. changeSources.Where(IsForOurSettings).Select(source => ChangeToken.OnChange(source.GetChangeToken, Reload))];
		ReadUntilUpToDate(isStartup: true);
	}

	public TrackingOptions Current => Volatile.Read(ref _current);

	public void Dispose()
	{
		foreach (var subscription in _subscriptions)
			subscription.Dispose();
	}

	/// <summary>An app can have named settings of the same type. The library's are the unnamed ones, as for <c>IOptionsMonitor</c>.</summary>
	private static bool IsForOurSettings(IOptionsChangeTokenSource<WhyDidYouRenderConfig> source) =>
		(source.Name ?? Options.DefaultName) == Options.DefaultName;

	/// <summary>
	/// Tells one unreadable value from another, inner exceptions included, because on .NET 8 and 9 only those quote the
	/// value. For comparing, never for logging: see <see cref="DescribeUnreadable"/>.
	/// </summary>
	private static string ProblemOf(Exception exception)
	{
		var problem = "";
		for (var current = exception; current is not null; current = current.InnerException)
			problem += $"{current.GetType()}: {MessageOf(current)}; ";
		return problem;
	}

	/// <summary>An exception from the app's own code can have a message that's null or throws.</summary>
	private static string MessageOf(Exception exception)
	{
		try
		{
			return exception.Message ?? "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	/// <summary>
	/// Names the settings a configuration binder exception is about, and the exception's type. Its message and inner
	/// exceptions stay out of the log: they quote the value, or hold whatever the app's own code put there, and either
	/// could be a secret.
	/// </summary>
	private static string DescribeUnreadable(Exception exception)
	{
		// The binder quotes the path of the setting it couldn't convert: 'WhyDidYouRender:Output'.
		var messageParts = MessageOf(exception).Split('\'', ':');
		var settingNames = _settings.Select(setting => setting.Name).Intersect(messageParts, StringComparer.OrdinalIgnoreCase).ToList();
		var what = settingNames.Count == 0 ? "the settings" : string.Join(", ", settingNames);
		return $"{what} couldn't be read ({exception.GetType()}). The exception's message isn't logged, because it can contain a setting's value.";
	}

	/// <summary>
	/// One thread reads at a time and nobody waits for it, because reading and logging run the app's own code, which may
	/// wait for a lock the app holds around its reload. So a reload during a read returns at once, before its settings are
	/// in use: the thread that's reading reads them next.
	/// </summary>
	private void Reload()
	{
		var isNobodyReading = Interlocked.Increment(ref _pendingReads) == 1;
		if (isNobodyReading)
			ReadUntilUpToDate(isStartup: false);
	}

	/// <summary>Stops being the reader only if no reload arrived since the last read started, in one step, so none is lost.</summary>
	private void ReadUntilUpToDate(bool isStartup)
	{
		int answered;
		do
		{
			answered = Volatile.Read(ref _pendingReads);
			Read(isStartup);
			isStartup = false;
		} while (Interlocked.CompareExchange(ref _pendingReads, 0, answered) != answered);
	}

	/// <summary>
	/// Nothing may escape: this runs inside the app's own configuration reload, and the next read depends on this one
	/// ending. One reload can bring several reads, so the same unreadable value is logged once until the settings can be
	/// read again.
	/// </summary>
	private void Read(bool isStartup)
	{
		try
		{
			Apply(_factory.Create(Options.DefaultName), isStartup);
			_lastUnreadableProblem = null;
		}
		catch (Exception exception)
		{
			var problem = ProblemOf(exception);
			if (problem == _lastUnreadableProblem)
				return;
			_lastUnreadableProblem = problem;
			if (isStartup)
				LogMessages.ConfigurationInvalidAtStartup(_logger, DescribeUnreadable(exception));
			else
				LogMessages.ConfigurationInvalidOnReload(_logger, DescribeUnreadable(exception));
		}
	}

	/// <summary>
	/// A bound section reloads when any key in the file changes, even one that isn't ours. Equal settings keep the same
	/// snapshot, because a new one makes every component's next render a first render again.
	/// </summary>
	private void Apply(WhyDidYouRenderConfig config, bool isStartup)
	{
		var inputs = InputsOf(config);
		if (AreEqual(inputs, _lastInputs))
			return;
		var options = Build(config, isStartup);
		// Null: the reload was rejected, so the current snapshot and its inputs stay the ones to compare with.
		if (options is null)
			return;
		_lastInputs = inputs;
		Volatile.Write(ref _current, options);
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

		var isAskedForInVain = validation.IsValid && config.Enabled && _areFieldsHidden;
		if (isAskedForInVain)
		{
			if (Interlocked.Exchange(ref _hasLoggedFieldsHidden, 1) == 0)
				LogMessages.FieldsHidden(_logger);
			return TrackingOptions.Disabled;
		}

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
