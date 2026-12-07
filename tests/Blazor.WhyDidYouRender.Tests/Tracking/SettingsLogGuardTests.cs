using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// What the library says about its settings goes to the app's logging. A logging provider that throws there changes
/// neither the app nor the settings.
/// </summary>
public class SettingsLogGuardTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void A_component_is_tracked_when_a_settings_warning_cannot_be_logged(bool canCreateLogger)
	{
		using var bunit = new BunitContext();
		var renders = RegisterWithFailingLogging(bunit.Services, canCreateLogger);

		bunit.Render<Greeting>().MarkupMatches("<p>hello</p>");

		var options = Assert.Single(renders.Options);
		Assert.Equal((false, TrackingVerbosity.Verbose), (options.EnableStateTracking, options.Verbosity));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void A_component_that_injects_the_session_renders_when_a_settings_warning_cannot_be_logged(bool canCreateLogger)
	{
		using var bunit = new BunitContext();
		RegisterWithFailingLogging(bunit.Services, canCreateLogger);

		Assert.Matches("^<p>[0-9a-f]{8}</p>$", bunit.Render<ShowsTheSession>().Markup);
	}

	[Fact]
	public async Task A_server_starts_when_a_settings_warning_cannot_be_logged()
	{
		var services = new ServiceCollection();
		RegisterWithFailingLogging(services, canCreateLogger: true);
		using var provider = services.BuildServiceProvider();
		var startupValidation = provider.GetServices<IHostedService>().OfType<StartupValidation>().Single();

		Assert.Null(await Record.ExceptionAsync(() => startupValidation.StartAsync(default)));
	}

	[Fact]
	public void The_default_settings_stay_in_force_in_production_when_the_browser_console_notice_cannot_be_logged()
	{
		using var loggerFactory = RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Information);

		using var holder = new WhyDidYouRenderOptionsHolder(
			new TestOptionsMonitor(new WhyDidYouRenderConfig()),
			[],
			loggerFactory,
			new HostingEnvironment { EnvironmentName = Environments.Production }
		);

		Assert.Equal((true, true, false), (holder.Current.Enabled, holder.Current.WritesToLogger, holder.Current.WritesToBrowserConsole));
	}

	[Fact]
	public void Invalid_settings_turn_tracking_off_until_a_reload_fixes_them_when_the_error_cannot_be_logged()
	{
		var monitor = new TestOptionsMonitor(new WhyDidYouRenderConfig { MaxTrackedFieldsPerComponent = -1 });
		using var loggerFactory = RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Error);

		using var holder = new WhyDidYouRenderOptionsHolder(monitor, [monitor], loggerFactory);
		Assert.False(holder.Current.Enabled);

		monitor.Change(new WhyDidYouRenderConfig());
		Assert.True(holder.Current.Enabled);
	}

	[Fact]
	public void A_reload_is_used_when_its_warning_cannot_be_logged()
	{
		var monitor = new TestOptionsMonitor(new WhyDidYouRenderConfig());
		using var loggerFactory = RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Warning);
		using var holder = new WhyDidYouRenderOptionsHolder(monitor, [monitor], loggerFactory);

		var thrown = Record.Exception(() => monitor.Change(new WhyDidYouRenderConfig { EnableStateTracking = false }));

		Assert.False(holder.Current.EnableStateTracking);
		Assert.Null(thrown);
	}

	[Fact]
	public void An_invalid_reload_does_not_throw_into_the_app_when_it_cannot_be_logged()
	{
		var monitor = new TestOptionsMonitor(new WhyDidYouRenderConfig());
		using var loggerFactory = RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Warning);
		using var holder = new WhyDidYouRenderOptionsHolder(monitor, [monitor], loggerFactory);
		var before = holder.Current;

		var thrown = Record.Exception(() => monitor.Change(new WhyDidYouRenderConfig { MaxTrackedFieldsPerComponent = -1 }));

		Assert.Null(thrown);
		Assert.Same(before, holder.Current);
	}

	/// <summary>Registers the library with settings that get a warning, and logging that throws on it.</summary>
	private static RecordingSink RegisterWithFailingLogging(IServiceCollection services, bool canCreateLogger)
	{
		var renders = new RecordingSink();
		services.AddWhyDidYouRender(config =>
		{
			config.EnableStateTracking = false;
			config.Verbosity = TrackingVerbosity.Verbose;
		});
		services.AddSingleton<IRenderEventSink>(renders);
		services.AddSingleton(
			canCreateLogger ? RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Warning) : new NoLibraryLoggerFactory()
		);
		return renders;
	}

	private sealed class Greeting : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddMarkupContent(0, "<p>hello</p>");
	}

	private sealed class ShowsTheSession : ComponentBase
	{
		[Inject]
		private IRenderTrackingSession Session { get; set; } = null!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddMarkupContent(0, $"<p>{Session.Id}</p>");
	}

	/// <summary>Fails only for the library's own log: Blazor's renderer can't run without a logger factory that works.</summary>
	private sealed class NoLibraryLoggerFactory : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) =>
			categoryName == LogCategories.Library ? throw new IOException("log file locked") : NullLogger.Instance;

		public void AddProvider(ILoggerProvider provider) { }

		public void Dispose() { }
	}

	/// <summary>Keeps the settings each render was published with.</summary>
	private sealed class RecordingSink : IRenderEventSink
	{
		public List<TrackingOptions> Options { get; } = [];

		public string Name => "recording";

		public bool IsEnabled(TrackingOptions options) => true;

		public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options) => Options.Add(options);

		public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options) { }
	}
}
