using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// On Server, the browser console shows server memory to every user, so a server outside Development keeps it off
/// unless <see cref="WhyDidYouRenderConfig.AllowBrowserConsoleOutsideDevelopment"/> is set.
/// </summary>
public class BrowserConsolePrivacyTests
{
	private const int HeldBackEventId = 1106;

	[Fact]
	public void A_server_in_production_keeps_the_browser_console_off_by_default_and_says_how_to_turn_it_on()
	{
		var (holder, logs, _) = CreateHolder(new WhyDidYouRenderConfig(), Environments.Production);

		Assert.False(holder.Current.WritesToBrowserConsole);
		var heldBack = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);
		Assert.Equal(LogLevel.Information, heldBack.Level);
		Assert.Contains("Production", heldBack.Message);
		Assert.Contains("set AllowBrowserConsoleOutsideDevelopment to true", heldBack.Message);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void The_fallback_for_invalid_settings_on_a_server_in_production_keeps_the_browser_console_off(bool enabled)
	{
		var (holder, _, _) = CreateHolder(
			new WhyDidYouRenderConfig { Enabled = enabled, MaxTrackedFieldsPerComponent = -1 },
			Environments.Production
		);

		Assert.False(holder.Current.Enabled);
		Assert.False(holder.Current.WritesToBrowserConsole);
	}

	[Fact]
	public void A_server_in_development_writes_to_the_browser_console()
	{
		var (holder, logs, _) = CreateHolder(new WhyDidYouRenderConfig(), Environments.Development);

		Assert.True(holder.Current.WritesToBrowserConsole);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);
	}

	[Fact]
	public void The_setting_lets_a_server_in_production_write_to_the_browser_console()
	{
		var (holder, logs, _) = CreateHolder(
			new WhyDidYouRenderConfig { AllowBrowserConsoleOutsideDevelopment = true },
			Environments.Production
		);

		Assert.True(holder.Current.WritesToBrowserConsole);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);
	}

	[Fact]
	public void WebAssembly_writes_to_the_browser_console_whatever_the_environment()
	{
		var options = TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: true, new FakeEnvironment(Environments.Production));

		Assert.True(options.WritesToBrowserConsole);
		Assert.False(options.IsBrowserConsoleHeldBack);
	}

	[Fact]
	public void An_app_not_served_by_ASP_NET_Core_writes_to_the_browser_console()
	{
		var (holder, _, _) = CreateHolder(new WhyDidYouRenderConfig(), environmentName: null);

		Assert.True(holder.Current.WritesToBrowserConsole);
	}

	[Theory]
	[InlineData(TrackingOutput.Both)]
	[InlineData(TrackingOutput.Console)]
	public void ILogger_and_OpenTelemetry_are_unaffected(TrackingOutput output)
	{
		var config = new WhyDidYouRenderConfig { Output = output | TrackingOutput.OpenTelemetry };
		var (holder, _, _) = CreateHolder(config, Environments.Production);

		Assert.True(holder.Current.WritesToLogger);
		Assert.True(holder.Current.WritesTelemetryMetrics);
	}

	[Fact]
	public void With_tracking_off_the_browser_console_stays_off_and_the_reason_waits_until_it_is_turned_on()
	{
		var (holder, logs, monitor) = CreateHolder(new WhyDidYouRenderConfig { Enabled = false }, Environments.Production);

		Assert.False(holder.Current.WritesToBrowserConsole);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);

		monitor.Change(new WhyDidYouRenderConfig());

		Assert.False(holder.Current.WritesToBrowserConsole);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);
	}

	[Fact]
	public void The_reason_is_logged_once_however_often_the_settings_reload()
	{
		var (holder, logs, monitor) = CreateHolder(new WhyDidYouRenderConfig(), Environments.Production);

		monitor.Change(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose });
		monitor.Change(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Minimal });

		Assert.False(holder.Current.WritesToBrowserConsole);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == HeldBackEventId);
	}

	[Fact]
	public void A_reload_that_sets_the_setting_turns_the_browser_console_on()
	{
		var (holder, _, monitor) = CreateHolder(new WhyDidYouRenderConfig(), Environments.Production);

		monitor.Change(new WhyDidYouRenderConfig { AllowBrowserConsoleOutsideDevelopment = true });

		Assert.True(holder.Current.WritesToBrowserConsole);
	}

	[Fact]
	public void The_server_environment_is_the_web_host_environment_service()
	{
		var services = new ServiceCollection();
		var webHostEnvironment = new FakeEnvironment(Environments.Production);
		services.AddSingleton<IFakeWebHostEnvironment>(webHostEnvironment);
		services.AddSingleton<IHostEnvironment>(new FakeEnvironment(Environments.Staging));
		using var provider = services.BuildServiceProvider();

		Assert.Same(webHostEnvironment, WhyDidYouRenderOptionsHolder.FindServerEnvironment(provider, typeof(IFakeWebHostEnvironment)));
		Assert.Null(WhyDidYouRenderOptionsHolder.FindServerEnvironment(provider, webHostEnvironmentType: null));
	}

	[Fact]
	public void Registered_in_a_server_in_production_the_browser_console_sink_is_off()
	{
		var services = new ServiceCollection();
		services.AddWhyDidYouRender();
		services.AddSingleton(provider => new WhyDidYouRenderOptionsHolder(
			provider.GetRequiredService<IOptionsFactory<WhyDidYouRenderConfig>>(),
			provider.GetServices<IOptionsChangeTokenSource<WhyDidYouRenderConfig>>(),
			provider.GetRequiredService<ILoggerFactory>(),
			new FakeEnvironment(Environments.Production)
		));
		using var provider = services.BuildServiceProvider();
		using var scope = provider.CreateScope();

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;
		var browserConsole = scope.ServiceProvider.GetServices<IRenderEventSink>().OfType<BrowserConsoleSink>().Single();
		var logger = scope.ServiceProvider.GetServices<IRenderEventSink>().OfType<LoggerSink>().Single();

		Assert.False(browserConsole.IsEnabled(options));
		Assert.True(logger.IsEnabled(options));
	}

	[Fact]
	public void A_host_environment_without_ASP_NET_Core_is_not_a_server()
	{
		// MAUI registers an IHostEnvironment (Production unless set), and its browser console is the device's own.
		var services = new ServiceCollection();
		services.AddSingleton<IHostEnvironment>(new FakeEnvironment(Environments.Production));
		services.AddWhyDidYouRender();
		using var provider = services.BuildServiceProvider();

		Assert.True(provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.WritesToBrowserConsole);
	}

	private static (WhyDidYouRenderOptionsHolder Holder, FakeLogCollector Logs, TestOptionsMonitor Monitor) CreateHolder(
		WhyDidYouRenderConfig config,
		string? environmentName
	)
	{
		var logs = new FakeLogCollector();
		var monitor = new TestOptionsMonitor(config);
		var environment = environmentName is null ? null : new FakeEnvironment(environmentName);
		var holder = new WhyDidYouRenderOptionsHolder(monitor, [monitor], new LoggerFactory([new FakeLoggerProvider(logs)]), environment);
		return (holder, logs, monitor);
	}

	/// <summary>Stands in for ASP.NET Core's <c>IWebHostEnvironment</c>, which this test project doesn't reference.</summary>
	private interface IFakeWebHostEnvironment : IHostEnvironment;

	private sealed class FakeEnvironment(string name) : IFakeWebHostEnvironment
	{
		public string EnvironmentName { get; set; } = name;

		public string ApplicationName { get; set; } = "App";

		public string ContentRootPath { get; set; } = "";

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}
