using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Configuration reloads in a server that started the way a real one does, startup check included. Most of these call
/// <c>Reload()</c> with nothing around it, so an exception thrown into the app's reload fails them.
/// </summary>
public class SettingsReloadTests
{
	private const string Secret = "hunter2";

	/// <summary>Only a test that fails waits this long.</summary>
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData("Verbosity")]
	[InlineData("MaxTrackedFieldsPerComponent")]
	public async Task A_reload_with_a_value_that_cannot_be_read_keeps_the_settings_and_says_so_without_the_value(string setting)
	{
		var configuration = Configuration(("MaxChangesListed", "3"));
		using var provider = await StartServerAsync(s => s.AddWhyDidYouRender(configuration));
		var before = CurrentOf(provider);

		Reload(configuration, setting, Secret);

		Assert.Same(before, CurrentOf(provider));
		var warning = Assert.Single(provider.GetFakeLogCollector().GetSnapshot());
		Assert.Equal((LogLevel.Warning, 1201), (warning.Level, warning.Id.Id));
		Assert.Contains($"kept the previous settings: {setting} couldn't be read (System.InvalidOperationException)", warning.Message);
		Assert.DoesNotContain(Secret, warning.Message);
		Assert.Null(warning.Exception);
	}

	[Fact]
	public async Task The_next_good_reload_is_used_after_one_that_could_not_be_read()
	{
		var configuration = Configuration();
		using var provider = await StartServerAsync(s => s.AddWhyDidYouRender(configuration));

		Reload(configuration, "Verbosity", Secret);
		Reload(configuration, "Verbosity", "Minimal");

		Assert.Equal(TrackingVerbosity.Minimal, CurrentOf(provider).Verbosity);
	}

	[Fact]
	public async Task The_browser_console_stays_off_in_production_after_a_reload_that_could_not_be_read()
	{
		var configuration = Configuration();
		using var provider = await StartServerAsync(s =>
		{
			s.AddWhyDidYouRender(configuration);
			s.AddSingleton(p => new WhyDidYouRenderOptionsHolder(
				p.GetRequiredService<IOptionsFactory<WhyDidYouRenderConfig>>(),
				p.GetServices<IOptionsChangeTokenSource<WhyDidYouRenderConfig>>(),
				p.GetRequiredService<ILoggerFactory>(),
				new HostingEnvironment { EnvironmentName = Environments.Production }
			));
		});

		configuration["AllowBrowserConsoleOutsideDevelopment"] = "true";
		Reload(configuration, "Verbosity", Secret);

		Assert.Equal((true, false), (CurrentOf(provider).WritesToLogger, CurrentOf(provider).WritesToBrowserConsole));
	}

	[Fact]
	public async Task One_bad_value_is_logged_once_however_many_notifications_it_brings()
	{
		var configuration = Configuration();
		using var provider = await StartServerAsync(s => s.AddWhyDidYouRender(configuration).AddWhyDidYouRender(configuration));

		Reload(configuration, "Verbosity", Secret);
		configuration.Reload();
		configuration.Reload();

		Assert.Equal(1, UnusedReloadsLoggedBy(provider));
	}

	[Fact]
	public async Task Another_bad_value_is_logged_and_so_is_the_same_one_after_a_good_reload()
	{
		var configuration = Configuration();
		using var provider = await StartServerAsync(s => s.AddWhyDidYouRender(configuration));

		Reload(configuration, "Verbosity", "Lots");
		Reload(configuration, "Verbosity", "Plenty");
		Assert.Equal(2, UnusedReloadsLoggedBy(provider));

		Reload(configuration, "Verbosity", "Normal");
		Reload(configuration, "Verbosity", "Plenty");
		Assert.Equal(3, UnusedReloadsLoggedBy(provider));
	}

	[Theory]
	[InlineData(false, typeof(FormatException))]
	[InlineData(true, typeof(OptionsValidationException))]
	public async Task An_exception_from_the_apps_own_settings_code_stays_out_of_its_reload(bool isValidator, Type exceptionType)
	{
		var configuration = Configuration();
		var isBroken = false;
		using var provider = await StartServerAsync(s =>
		{
			s.AddWhyDidYouRender(
				configuration,
				_ =>
				{
					if (isBroken && !isValidator)
						throw new FormatException(Secret);
				}
			);
			s.AddOptions<WhyDidYouRenderConfig>().Validate(_ => !(isBroken && isValidator), Secret);
		});
		var before = CurrentOf(provider);

		isBroken = true;
		Reload(configuration, "Verbosity", "Minimal");

		Assert.Same(before, CurrentOf(provider));
		var warning = Assert.Single(provider.GetFakeLogCollector().GetSnapshot());
		Assert.Contains($"the settings couldn't be read ({exceptionType})", warning.Message);
		Assert.DoesNotContain(Secret, warning.Message);

		isBroken = false;
		configuration.Reload();
		Assert.Equal(TrackingVerbosity.Minimal, CurrentOf(provider).Verbosity);
	}

	[Fact]
	public async Task A_reload_of_the_apps_own_named_settings_is_not_used()
	{
		var configuration = Configuration();
		var named = Configuration();
		using var provider = await StartServerAsync(s =>
			s.AddWhyDidYouRender(configuration).Configure<WhyDidYouRenderConfig>("theirs", named)
		);
		var before = CurrentOf(provider);

		// The app reads its named settings through a monitor, which is what hears about them.
		provider.GetRequiredService<IOptionsMonitor<WhyDidYouRenderConfig>>();
		Reload(named, "Verbosity", "Minimal");

		Assert.Same(before, CurrentOf(provider));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_reload_while_the_settings_are_being_read_returns_at_once_and_is_read_next(bool firstReadFails)
	{
		// Two configurations, because one never notifies the same subscriber twice at a time.
		var slow = Configuration();
		var quick = Configuration();
		var readsAtOnce = 0;
		var mostReadsAtOnce = 0;
		// Asserted at the end: the library catches whatever is thrown while it reads the settings.
		var wasToldToFinish = false;
		using var hasRead = new ManualResetEventSlim();
		using var mayFinish = new ManualResetEventSlim();
		using var provider = await StartServerAsync(s =>
		{
			s.AddWhyDidYouRender(slow);
			s.AddWhyDidYouRender(
				quick,
				config =>
				{
					mostReadsAtOnce = Math.Max(mostReadsAtOnce, Interlocked.Increment(ref readsAtOnce));
					var isTheSlowRead = config.MaxChangesListed == 3 && config.Verbosity == TrackingVerbosity.Normal;
					if (isTheSlowRead)
					{
						hasRead.Set();
						wasToldToFinish = mayFinish.Wait(2 * _timeout);
					}
					Interlocked.Decrement(ref readsAtOnce);
					if (isTheSlowRead && firstReadFails)
						throw new FormatException(Secret);
				}
			);
		});

		await ReloadDuringAsync(
			() => Reload(slow, "MaxChangesListed", "3"),
			() => Reload(quick, "Verbosity", "Minimal"),
			hasRead,
			mayFinish
		);

		Assert.True(wasToldToFinish, "The slow read stopped waiting before the test told it to finish.");
		Assert.Equal((3, TrackingVerbosity.Minimal), (CurrentOf(provider).MaxChangesListed, CurrentOf(provider).Verbosity));
		Assert.Equal(firstReadFails ? 1 : 0, UnusedReloadsLoggedBy(provider));
		Assert.Equal(1, mostReadsAtOnce);
	}

	[Fact]
	public async Task Good_settings_stay_when_a_reload_during_their_read_brings_back_the_invalid_ones_from_startup()
	{
		var configuration = Configuration(("MaxChangesListed", "-1"));
		var other = Configuration();
		var wasToldToFinish = false;
		using var hasRead = new ManualResetEventSlim();
		using var mayFinish = new ManualResetEventSlim();
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(configuration)
				.AddWhyDidYouRender(
					other,
					config =>
					{
						if (config.MaxChangesListed != 3)
							return;
						hasRead.Set();
						wasToldToFinish = mayFinish.Wait(2 * _timeout);
					}
				)
		);
		Assert.False(CurrentOf(provider).Enabled);

		await ReloadDuringAsync(
			() => Reload(configuration, "MaxChangesListed", "3"),
			() =>
			{
				configuration["MaxChangesListed"] = "-1";
				other.Reload();
			},
			hasRead,
			mayFinish
		);

		Assert.True(wasToldToFinish, "The slow read stopped waiting before the test told it to finish.");
		Assert.Equal((true, 3), (CurrentOf(provider).Enabled, CurrentOf(provider).MaxChangesListed));
		Assert.Equal([1200, 1201], EventsLoggedBy(provider));
	}

	[Fact]
	public void An_invalid_first_read_is_logged_before_a_reload_during_it_and_its_warnings_are_not_remembered()
	{
		var configuration = Configuration(("MaxChangesListed", "-1"), ("EnableStateTracking", "false"));
		var isFirstRead = true;
		var didReloadFinish = false;
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(
				configuration,
				_ =>
				{
					if (!isFirstRead)
						return;
					isFirstRead = false;
					configuration["EnableStateTracking"] = "true";
					didReloadFinish = OnItsOwnThread(() => Reload(configuration, "MaxChangesListed", "-2")).Wait(_timeout);
				}
			)
		);

		Assert.False(CurrentOf(provider).Enabled);
		Assert.True(didReloadFinish);
		Assert.Equal([1202, 1200, 1201], EventsLoggedBy(provider));

		configuration["EnableStateTracking"] = "false";
		Reload(configuration, "MaxChangesListed", "3");
		Assert.Equal([1202, 1200, 1201, 1202], EventsLoggedBy(provider));
	}

	[Fact]
	public void A_value_unreadable_from_the_start_with_a_reload_during_the_first_read_logs_1200_once()
	{
		var configuration = Configuration();
		var isFirstRead = true;
		var didReloadFinish = false;
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(
				configuration,
				_ =>
				{
					if (isFirstRead)
					{
						isFirstRead = false;
						didReloadFinish = OnItsOwnThread(configuration.Reload).Wait(_timeout);
					}
					throw new FormatException(Secret);
				}
			)
		);

		Assert.False(CurrentOf(provider).Enabled);
		Assert.True(didReloadFinish);
		Assert.Equal([1200], EventsLoggedBy(provider));
	}

	[Theory]
	[InlineData("Minimal", TrackingVerbosity.Minimal, 0)]
	[InlineData("Lots", TrackingVerbosity.Normal, 1)]
	public void A_reload_during_the_first_read_is_not_missed(string verbosity, TrackingVerbosity expected, int expectedLogs)
	{
		var configuration = Configuration();
		var isFirstRead = true;
		var didReloadFinish = false;
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(
				configuration,
				_ =>
				{
					if (!isFirstRead)
						return;
					isFirstRead = false;
					didReloadFinish = OnItsOwnThread(() => Reload(configuration, "Verbosity", verbosity)).Wait(_timeout);
				}
			)
		);

		var options = CurrentOf(provider);

		Assert.True(didReloadFinish);
		Assert.Equal((true, expected), (options.Enabled, options.Verbosity));
		Assert.Equal(expectedLogs, UnusedReloadsLoggedBy(provider));
	}

	[Theory]
	[InlineData("settings code in the first read")]
	[InlineData("settings code in a reload")]
	[InlineData("logging in a reload")]
	public async Task The_apps_code_can_wait_for_a_lock_the_app_holds_around_its_reload(string waiting)
	{
		var isFirstRead = waiting == "settings code in the first read";
		var isLogging = waiting == "logging in a reload";
		var read = Configuration();
		var reloaded = Configuration();
		var appLock = new object();
		var isArmed = isFirstRead;
		var wasLockHeld = true;
		var gotTheLock = true;
		using var hasStartedWaiting = new ManualResetEventSlim();
		using var isLockHeld = new ManualResetEventSlim();
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(read)
				.AddWhyDidYouRender(reloaded, _ => WaitForTheLock(isArmed && !isLogging))
				.AddSingleton<ILoggerProvider>(new CallbackLoggerProvider(() => WaitForTheLock(isArmed && isLogging)))
		);
		if (!isFirstRead)
			CurrentOf(provider);
		isArmed = true;

		var reading = OnItsOwnThread(() =>
		{
			if (isFirstRead)
				CurrentOf(provider);
			else
				// Gets a warning, so there's something to log.
				Reload(read, "EnableStateTracking", "false");
		});
		Assert.True(hasStartedWaiting.Wait(_timeout));
		var reloading = OnItsOwnThread(() =>
		{
			lock (appLock)
			{
				isLockHeld.Set();
				Reload(reloaded, "Verbosity", "Minimal");
			}
		});
		await Task.WhenAll(reading, reloading);

		Assert.True(wasLockHeld, "The reload never took the lock, so nothing had to wait for it.");
		Assert.True(gotTheLock);
		Assert.Equal(TrackingVerbosity.Minimal, CurrentOf(provider).Verbosity);

		void WaitForTheLock(bool isWaiting)
		{
			if (!isWaiting)
				return;
			hasStartedWaiting.Set();
			wasLockHeld &= isLockHeld.Wait(_timeout);
			if (Monitor.TryEnter(appLock, _timeout))
				Monitor.Exit(appLock);
			else
				gotTheLock = false;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void An_exception_whose_message_cannot_be_read_is_still_logged(bool isMessageNull)
	{
		var configuration = Configuration();
		var isBroken = true;
		using var provider = BuildProvider(s =>
			s.AddWhyDidYouRender(
				configuration,
				_ =>
				{
					if (isBroken)
						throw new UnreadableException(isMessageNull);
				}
			)
		);

		Assert.False(CurrentOf(provider).Enabled);
		isBroken = false;
		configuration.Reload();
		isBroken = true;
		configuration.Reload();

		Assert.True(CurrentOf(provider).Enabled);
		var logs = provider.GetFakeLogCollector().GetSnapshot();
		Assert.Equal([1200, 1201], logs.Select(r => r.Id.Id));
		Assert.All(logs, r => Assert.Contains($"the settings couldn't be read ({typeof(UnreadableException)})", r.Message));
	}

	[Fact]
	public async Task An_app_with_its_own_monitor_gets_NETs_exception_from_Reload_and_the_log_still_says_why()
	{
		var configuration = Configuration();
		using var provider = await StartServerAsync(s => s.AddWhyDidYouRender(configuration));
		provider.GetRequiredService<IOptionsMonitor<WhyDidYouRenderConfig>>();

		Assert.Throws<AggregateException>(() => Reload(configuration, "Verbosity", Secret));

		Assert.Equal(1, UnusedReloadsLoggedBy(provider));
	}

	[Fact]
	public async Task Settings_set_in_code_win_over_the_configuration_after_a_reload_too()
	{
		var configuration = Configuration(("Verbosity", "Minimal"));
		using var provider = await StartServerAsync(s =>
			s.AddWhyDidYouRender(configuration, config => config.Verbosity = TrackingVerbosity.Verbose)
		);
		Assert.Equal(TrackingVerbosity.Verbose, CurrentOf(provider).Verbosity);

		configuration["MaxChangesListed"] = "3";
		Reload(configuration, "Verbosity", "Normal");

		Assert.Equal((3, TrackingVerbosity.Verbose), (CurrentOf(provider).MaxChangesListed, CurrentOf(provider).Verbosity));
	}

	[Fact]
	public async Task After_the_app_is_disposed_no_change_source_is_followed()
	{
		var first = Configuration();
		var second = Configuration();
		var reads = 0;
		var provider = await StartServerAsync(s => s.AddWhyDidYouRender(first).AddWhyDidYouRender(second, _ => reads++));
		var holder = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		var logs = provider.GetFakeLogCollector();
		var (before, readsBefore) = (holder.Current, reads);

		await provider.DisposeAsync();
		Reload(first, "Verbosity", "Minimal");
		Reload(second, "Verbosity", Secret);

		Assert.Same(before, holder.Current);
		Assert.Equal(readsBefore, reads);
		Assert.Empty(logs.GetSnapshot());
	}

	[Fact]
	public void A_value_that_could_not_be_read_at_startup_is_not_logged_again_by_a_reload()
	{
		var configuration = Configuration(("Verbosity", "Lots"));
		using var provider = BuildProvider(s => s.AddWhyDidYouRender(configuration));
		Assert.False(CurrentOf(provider).Enabled);

		configuration.Reload();
		Assert.Equal([1200], EventsLoggedBy(provider));

		Reload(configuration, "Verbosity", "Plenty");
		Assert.Equal([1200, 1201], EventsLoggedBy(provider));
	}

	private static IConfigurationRoot Configuration(params (string Key, string Value)[] settings) =>
		new ConfigurationBuilder()
			.AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value)))
			.Build();

	private static void Reload(IConfigurationRoot configuration, string setting, string value)
	{
		configuration[setting] = value;
		configuration.Reload();
	}

	private static async Task<ServiceProvider> StartServerAsync(Action<IServiceCollection> register)
	{
		var provider = BuildProvider(register);
		await provider.GetStartupValidation().StartAsync(default);
		return provider;
	}

	/// <summary>An app that runs no startup check, like WebAssembly and MAUI: the first read is the options holder's own.</summary>
	private static ServiceProvider BuildProvider(Action<IServiceCollection> register)
	{
		var services = new ServiceCollection();
		services.AddFakeLogging();
		register(services);
		return services.BuildServiceProvider();
	}

	/// <summary>Runs the second reload from start to finish while the slow one waits with what it read.</summary>
	private static async Task ReloadDuringAsync(
		Action slowReload,
		Action secondReload,
		ManualResetEventSlim hasSlowOneRead,
		ManualResetEventSlim maySlowOneFinish
	)
	{
		var slow = OnItsOwnThread(slowReload);
		Assert.True(hasSlowOneRead.Wait(_timeout));
		try
		{
			await OnItsOwnThread(secondReload).WaitAsync(_timeout);
		}
		finally
		{
			maySlowOneFinish.Set();
			await slow;
		}
	}

	private static Task OnItsOwnThread(Action action) =>
		Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

	private static TrackingOptions CurrentOf(IServiceProvider provider) =>
		provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

	private static IEnumerable<int> EventsLoggedBy(IServiceProvider provider) =>
		provider.GetFakeLogCollector().GetSnapshot().Select(r => r.Id.Id);

	private static int UnusedReloadsLoggedBy(IServiceProvider provider) =>
		provider.GetFakeLogCollector().GetSnapshot().Count(r => r.Id.Id == 1201);

	private sealed class UnreadableException(bool isMessageNull) : Exception
	{
		public override string Message => isMessageNull ? null! : throw new InvalidOperationException(Secret);
	}

	private sealed class CallbackLoggerProvider(Action onLog) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter
		) => onLog();

		public void Dispose() { }
	}
}
