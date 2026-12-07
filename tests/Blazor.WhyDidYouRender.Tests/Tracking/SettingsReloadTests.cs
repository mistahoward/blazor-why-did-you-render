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

	[Fact]
	public async Task A_reload_that_read_the_settings_earlier_does_not_undo_a_newer_one()
	{
		// Two configurations, because one never notifies the same subscriber twice at a time.
		var slow = Configuration();
		var quick = Configuration();
		using var hasRead = new ManualResetEventSlim();
		using var mayFinish = new ManualResetEventSlim();
		using var provider = await StartServerAsync(s =>
		{
			s.AddWhyDidYouRender(slow);
			s.AddWhyDidYouRender(
				quick,
				config =>
				{
					var isTheSlowReload = config.MaxChangesListed == 3 && config.Verbosity == TrackingVerbosity.Normal;
					if (!isTheSlowReload)
						return;
					hasRead.Set();
					mayFinish.Wait(TimeSpan.FromSeconds(30));
				}
			);
		});

		var slowReload = Task.Run(() => Reload(slow, "MaxChangesListed", "3"));
		Assert.True(hasRead.Wait(TimeSpan.FromSeconds(30)));
		var quickReload = Task.Run(() => Reload(quick, "Verbosity", "Minimal"));
		// Time for the newer reload to finish first, if nothing makes it wait.
		await Task.WhenAny(quickReload, Task.Delay(300));
		mayFinish.Set();
		await Task.WhenAll(slowReload, quickReload);

		Assert.Equal((3, TrackingVerbosity.Minimal), (CurrentOf(provider).MaxChangesListed, CurrentOf(provider).Verbosity));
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
		var services = new ServiceCollection();
		services.AddFakeLogging();
		register(services);
		var provider = services.BuildServiceProvider();
		await provider.GetServices<IHostedService>().OfType<StartupValidation>().Single().StartAsync(default);
		return provider;
	}

	private static TrackingOptions CurrentOf(IServiceProvider provider) =>
		provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

	private static int UnusedReloadsLoggedBy(IServiceProvider provider) =>
		provider.GetFakeLogCollector().GetSnapshot().Count(r => r.Id.Id == 1201);
}
