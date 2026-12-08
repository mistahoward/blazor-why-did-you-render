using System.Text;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class TrackingRegistrationTests
{
	[Fact]
	public void Each_scope_gets_its_own_session_and_a_scope_shares_one()
	{
		using var provider = BuildProvider();
		using var first = provider.CreateScope();
		using var second = provider.CreateScope();

		var firstSession = first.ServiceProvider.GetRequiredService<IRenderTrackingSession>();
		var firstContext = first.ServiceProvider.GetRequiredService<IRenderTrackingContext>();
		var secondSession = second.ServiceProvider.GetRequiredService<IRenderTrackingSession>();

		Assert.Same(firstSession, firstContext);
		Assert.NotEqual(firstSession.Id, secondSession.Id);
		Assert.Matches("^[0-9a-f]{8}$", firstSession.Id);
	}

	[Fact]
	public async Task A_component_rendered_from_a_root_provider_that_refuses_scoped_services_renders_untracked()
	{
		// HtmlRenderer on app.Services renders from the root provider, which can't hand out a scoped session.
		await using var provider = BuildProvider(
			validateScopes: true,
			s => s.AddFakeLogging().AddWhyDidYouRender(c => c.Output = TrackingOutput.Console)
		);
		Assert.Throws<InvalidOperationException>(() => provider.GetService<IRenderTrackingContext>());

		Assert.Equal("<button>0</button>", await RenderFrom(provider));
		Assert.Empty(provider.GetFakeLogCollector().GetSnapshot());

		// From a scope, the same component is tracked.
		await using var scope = provider.CreateAsyncScope();
		await RenderFrom(scope.ServiceProvider);
		Assert.Single(provider.GetFakeLogCollector().GetSnapshot(), r => r.Category == LogCategories.Renders);

		static async Task<string> RenderFrom(IServiceProvider services)
		{
			await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
			return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<Counter>()).ToHtmlString());
		}
	}

	[Fact]
	public void Registering_twice_adds_each_service_once()
	{
		var services = new ServiceCollection();
		services.AddWhyDidYouRender();
		var registrationsAfterOneCall = services.Count;
		services.AddWhyDidYouRender();

		Assert.Equal(registrationsAfterOneCall, services.Count);

		var sinks = services.Where(d => d.ServiceType == typeof(IRenderEventSink)).ToList();
		Assert.Equal([typeof(LoggerSink), typeof(TelemetrySink), typeof(BrowserConsoleSink)], sinks.Select(d => d.ImplementationType));
		Assert.Equal(ServiceLifetime.Scoped, sinks.Single(d => d.ImplementationType == typeof(BrowserConsoleSink)).Lifetime);
		Assert.Single(services, d => d.ServiceType == typeof(RenderTrackingSession));
		Assert.Single(services, d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(StartupValidation));
	}

	[Fact]
	public void Settings_set_in_code_are_used()
	{
		using var provider = BuildProvider(register: s => s.AddWhyDidYouRender(c => c.Verbosity = TrackingVerbosity.Minimal));

		Assert.Equal(TrackingVerbosity.Minimal, provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.Verbosity);
	}

	[Fact]
	public void Settings_bind_from_a_configuration_section()
	{
		var configuration = JsonConfiguration("""{ "Verbosity": "Verbose", "ExcludeComponents": ["Grid*"] }""");
		using var provider = BuildProvider(register: s => s.AddWhyDidYouRender(configuration));

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

		Assert.Equal(TrackingVerbosity.Verbose, options.Verbosity);
		Assert.False(options.Components.Allows(typeof(GridWidget)));
	}

	[Fact]
	public void Settings_set_in_code_win_over_the_configuration_section()
	{
		var configuration = JsonConfiguration("""{ "Enabled": false, "Verbosity": "Verbose" }""");
		using var provider = BuildProvider(register: s => s.AddWhyDidYouRender(configuration, c => c.Enabled = true));

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

		Assert.True(options.Enabled);
		Assert.Equal(TrackingVerbosity.Verbose, options.Verbosity);
	}

	[Fact]
	public async Task A_click_flows_from_the_tracker_through_the_session_to_ILogger()
	{
		using var bunit = new BunitContext();
		bunit.Services.AddFakeLogging();
		bunit.Services.AddWhyDidYouRender();
		var cut = bunit.Render<Counter>();

		// Awaited: the browser console output's first send can keep bUnit's dispatcher busy, and Click() would then
		// return before the click's render happened.
		await cut.Find("button").ClickAsync(new MouseEventArgs());

		var logs = bunit.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Category == LogCategories.Renders).ToList();
		Assert.Equal(2, logs.Count);
		var click = logs[^1];
		Assert.Equal(LogLevel.Information, click.Level);
		Assert.Contains("Counter render #2: necessary — _count changed [event: Increment]", click.Message);
		var session = await cut.InvokeAsync(() => bunit.Services.GetRequiredService<IRenderTrackingSession>());
		Assert.Contains($"[session {session.Id}]", click.Message);
	}

	[Fact]
	public void A_setting_that_cannot_be_read_turns_tracking_off_and_names_it_without_its_value()
	{
		// WebAssembly and MAUI run no startup check, so the first tracked render is what reads the settings.
		var configuration = JsonConfiguration("""{ "WhyDidYouRender": { "Output": "hunter2" } }""");

		var error = RenderWithUnreadableSettings(s => s.AddWhyDidYouRender(configuration.GetSection("WhyDidYouRender")));

		Assert.Contains("tracking is off: Output couldn't be read (System.InvalidOperationException)", error);
	}

	[Fact]
	public void An_exception_from_the_code_that_sets_the_settings_is_logged_instead_of_thrown_into_the_render()
	{
		var error = RenderWithUnreadableSettings(s => s.AddWhyDidYouRender(_ => throw new FormatException("hunter2 isn't a number")));

		Assert.Contains("tracking is off: the settings couldn't be read (System.FormatException)", error);
	}

	/// <returns>The one error logged, which never holds the settings' value, <c>hunter2</c>.</returns>
	private static string RenderWithUnreadableSettings(Action<IServiceCollection> register)
	{
		using var bunit = new BunitContext();
		bunit.Services.AddFakeLogging();
		register(bunit.Services);

		Assert.Equal("0", bunit.Render<Counter>().Find("button").TextContent);
		bunit.Render<Counter>();

		var logs = bunit.Services.GetFakeLogCollector().GetSnapshot();
		Assert.DoesNotContain(logs, r => r.Category == LogCategories.Renders);
		var error = Assert.Single(logs, r => r.Level >= LogLevel.Warning);
		Assert.Equal((LogLevel.Error, 1200), (error.Level, error.Id.Id));
		Assert.DoesNotContain("hunter2", error.Message);
		Assert.Null(error.Exception);
		return error.Message;
	}

	[Fact]
	public void Invalid_settings_while_tracking_is_off_log_no_error_when_a_component_renders()
	{
		using var bunit = new BunitContext();
		bunit.Services.AddFakeLogging();
		bunit.Services.AddWhyDidYouRender(c =>
		{
			c.Enabled = false;
			c.MaxTrackedFieldsPerComponent = -1;
		});

		bunit.Render<Counter>();

		var logs = bunit.Services.GetFakeLogCollector().GetSnapshot();
		Assert.DoesNotContain(logs, r => r.Level >= LogLevel.Error);
		Assert.Single(logs, r => r.Id.Id == 1202 && r.Message.Contains("MaxTrackedFieldsPerComponent"));
	}

	[Fact]
	public async Task A_hosted_app_logs_a_settings_warning_at_startup_and_not_again_when_a_component_renders()
	{
		using var bunit = new BunitContext();
		bunit.Services.AddFakeLogging();
		bunit.Services.AddWhyDidYouRender(c => c.EnableStateTracking = false);
		var startupValidation = bunit.Services.GetServices<IHostedService>().OfType<StartupValidation>().Single();
		var logs = bunit.Services.GetFakeLogCollector();

		await startupValidation.StartAsync(default);
		var atStartup = logs.GetSnapshot();
		bunit.Render<Counter>();

		var warning = Assert.Single(atStartup);
		Assert.Equal((LogLevel.Warning, 1202), (warning.Level, warning.Id.Id));
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1202);
	}

	private static ServiceProvider BuildProvider(bool validateScopes = false, Action<IServiceCollection>? register = null)
	{
		var services = new ServiceCollection();
		if (register is null)
			services.AddWhyDidYouRender();
		else
			register(services);
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = validateScopes });
	}

	private static IConfiguration JsonConfiguration(string json) =>
		new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

	private sealed class GridWidget;

	private sealed class Counter : TrackedComponentBase
	{
		private int _count;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, Increment));
			builder.AddContent(2, _count);
			builder.CloseElement();
		}

		private void Increment() => _count++;
	}
}
