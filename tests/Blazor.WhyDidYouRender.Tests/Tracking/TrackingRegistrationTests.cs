using System.Globalization;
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
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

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

public class OptionsHolderTests
{
	[Fact]
	public void Invalid_settings_at_startup_turn_tracking_off_and_say_why()
	{
		var (holder, logs, _) = CreateHolder(new WhyDidYouRenderConfig { MaxTrackedFieldsPerComponent = -1 });

		Assert.False(holder.Current.Enabled);
		var error = Assert.Single(logs.GetSnapshot(), r => r.Level == LogLevel.Error);
		Assert.Contains("MaxTrackedFieldsPerComponent can't be negative", error.Message);
	}

	[Fact]
	public void An_invalid_reload_keeps_the_last_good_settings()
	{
		var (holder, logs, monitor) = CreateHolder(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose });
		var before = holder.Current;

		monitor.Change(new WhyDidYouRenderConfig { FrequentRerenderThreshold = double.NaN });

		Assert.Same(before, holder.Current);
		Assert.Contains(logs.GetSnapshot(), r => r.Level == LogLevel.Warning && r.Message.Contains("kept the previous settings"));
	}

	[Fact]
	public void A_valid_reload_replaces_the_snapshot()
	{
		var (holder, _, monitor) = CreateHolder(new WhyDidYouRenderConfig());

		monitor.Change(new WhyDidYouRenderConfig { Enabled = false });

		Assert.False(holder.Current.Enabled);
	}

	[Fact]
	public void Questionable_settings_are_logged_as_warnings_and_still_used()
	{
		var (holder, logs, _) = CreateHolder(new WhyDidYouRenderConfig { Output = TrackingOutput.None });

		Assert.True(holder.Current.Enabled);
		Assert.Contains(logs.GetSnapshot(), r => r.Level == LogLevel.Warning && r.Message.Contains("nothing is written anywhere"));
	}

	[Theory]
	[InlineData(-1, 10, 5.0, "MaxTrackedFieldsPerComponent can't be negative (it's -1).")]
	[InlineData(50, -1, 5.0, "MaxChangesListed (MaxParameterChangesToLog in 3.x) can't be negative (it's -1).")]
	[InlineData(50, 10, -0.5, "FrequentRerenderThreshold must be zero or more renders per second (it's -0.5).")]
	[InlineData(50, 10, double.PositiveInfinity, "FrequentRerenderThreshold must be zero or more renders per second (it's Infinity).")]
	public void Values_that_cannot_mean_anything_are_errors_worded_the_same_in_every_culture(
		int maxFields,
		int maxChanges,
		double threshold,
		string expected
	)
	{
		var config = new WhyDidYouRenderConfig
		{
			MaxTrackedFieldsPerComponent = maxFields,
			MaxChangesListed = maxChanges,
			FrequentRerenderThreshold = threshold,
		};

		Assert.Equal(expected, Assert.Single(ValidateInAnotherCulture(config).Errors));
	}

	[Fact]
	public void Negative_enum_settings_are_worded_the_same_in_every_culture()
	{
		var config = new WhyDidYouRenderConfig
		{
			OpenTelemetrySpans = (TelemetrySpans)(-1),
			Verbosity = (TrackingVerbosity)(-2),
			Output = (TrackingOutput)(-16),
		};

		Assert.Equal(
			["OpenTelemetrySpans has no setting -1.", "Verbosity has no setting -2.", "Output has no setting -16 (it's -16)."],
			ValidateInAnotherCulture(config).Errors
		);
	}

	[Fact]
	public void The_nothing_written_warning_is_worded_the_same_in_every_culture()
	{
		var config = new WhyDidYouRenderConfig { Output = (TrackingOutput)(-16) };

		var warning = Assert.Single(ValidateInAnotherCulture(config).Warnings);

		Assert.Equal("Tracking is on but nothing is written anywhere: Output is -16.", warning);
	}

	/// <summary>
	/// Validates where numbers are written as in Swedish. The culture is built here, so the machine's own data doesn't
	/// matter, and nothing awaits while it's set, so no other test sees it.
	/// </summary>
	private static ConfigValidationResult ValidateInAnotherCulture(WhyDidYouRenderConfig config)
	{
		var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		culture.NumberFormat.NegativeSign = "\u2212";
		culture.NumberFormat.NumberDecimalSeparator = ",";
		culture.NumberFormat.PositiveInfinitySymbol = "\u221e";

		var previous = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = culture;
		try
		{
			return WhyDidYouRenderConfigValidator.Validate(config);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	[Fact]
	public void An_undefined_span_setting_is_an_error()
	{
		var config = new WhyDidYouRenderConfig { OpenTelemetrySpans = (TelemetrySpans)42 };

		Assert.Equal(["OpenTelemetrySpans has no setting 42."], WhyDidYouRenderConfigValidator.Validate(config).Errors);
	}

	[Fact]
	public void An_undefined_verbosity_is_an_error()
	{
		var config = new WhyDidYouRenderConfig { Verbosity = (TrackingVerbosity)7 };

		Assert.Equal(["Verbosity has no setting 7."], WhyDidYouRenderConfigValidator.Validate(config).Errors);
	}

	[Theory]
	[InlineData(16, "Output has no setting 16 (it's 16).")]
	[InlineData(1 | 32, "Output has no setting 32 (it's 33).")]
	public void An_output_with_a_flag_that_does_not_exist_is_an_error(int output, string expected)
	{
		var config = new WhyDidYouRenderConfig { Output = (TrackingOutput)output };

		Assert.Equal([expected], WhyDidYouRenderConfigValidator.Validate(config).Errors);
	}

	[Fact]
	public void Every_combination_of_the_defined_output_flags_is_valid()
	{
#pragma warning disable WDYR001 // 3.x configs still set Logger, so it must stay a valid flag.
		TrackingOutput[] flags =
		[
			TrackingOutput.Console,
			TrackingOutput.BrowserConsole,
			TrackingOutput.Logger,
			TrackingOutput.OpenTelemetry,
		];
#pragma warning restore WDYR001
		var combinations = Enumerable
			.Range(0, 1 << flags.Length)
			.Select(mask => flags.Where((_, bit) => (mask & (1 << bit)) != 0).Aggregate(TrackingOutput.None, (all, flag) => all | flag))
			.ToList();

		Assert.Equal(16, combinations.Distinct().Count());
		Assert.All(
			combinations,
			output =>
				Assert.True(WhyDidYouRenderConfigValidator.Validate(new WhyDidYouRenderConfig { Output = output }).IsValid, $"{output}")
		);
	}

	[Fact]
	public void Zero_counts_and_a_zero_threshold_are_valid()
	{
		var config = new WhyDidYouRenderConfig
		{
			MaxTrackedFieldsPerComponent = 0,
			MaxChangesListed = 0,
			FrequentRerenderThreshold = 0,
		};

		Assert.Empty(WhyDidYouRenderConfigValidator.Validate(config).Errors);
	}

	[Fact]
	public void OpenTelemetry_as_the_only_output_with_nothing_on_gets_only_the_nothing_written_warning()
	{
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry, EnableOtelMetrics = false };

		Assert.Equal(
			["Tracking is on but nothing is written anywhere: Output is OpenTelemetry."],
			WhyDidYouRenderConfigValidator.Validate(config).Warnings
		);
	}

	[Fact]
	public void No_state_tracking_warning_while_tracking_is_off()
	{
		var config = new WhyDidYouRenderConfig { Enabled = false, EnableStateTracking = false };

		Assert.Empty(WhyDidYouRenderConfigValidator.Validate(config).Warnings);
	}

	[Fact]
	public void No_output_warning_when_a_3x_setting_still_turns_OpenTelemetry_on()
	{
#pragma warning disable WDYR001 // EnableOpenTelemetry is the 3.x setting under test.
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.None, EnableOpenTelemetry = true };
#pragma warning restore WDYR001

		Assert.True(TrackingOptions.From(config).WritesTelemetryMetrics);
		Assert.DoesNotContain(WhyDidYouRenderConfigValidator.Validate(config).Warnings, w => w.Contains("nothing is written anywhere"));
	}

	[Fact]
	public void OpenTelemetry_output_with_neither_metrics_nor_spans_is_a_warning()
	{
		var config = new WhyDidYouRenderConfig
		{
			Output = TrackingOutput.Console | TrackingOutput.OpenTelemetry,
			EnableOtelMetrics = false,
		};

		Assert.Equal(
			["OpenTelemetry output is on, but with EnableOtelMetrics off and OpenTelemetrySpans None it records nothing."],
			WhyDidYouRenderConfigValidator.Validate(config).Warnings
		);
	}

	[Fact]
	public void The_state_tracking_warning_says_renders_can_still_be_avoidable_without_fields()
	{
		var config = new WhyDidYouRenderConfig { EnableStateTracking = false };

		var warning = Assert.Single(WhyDidYouRenderConfigValidator.Validate(config).Warnings);
		Assert.Equal(
			"EnableStateTracking is off, so fields aren't compared: a render is \"can't tell\" whenever the component has a field "
				+ "that could have changed, unless a parameter changed or the render was marked intentional.",
			warning
		);
	}

	[Fact]
	public void By_default_renders_go_to_ILogger_and_the_browser_console_and_once_in_WebAssembly()
	{
		var onServer = TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false);
		var inWebAssembly = TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: true);

		Assert.Equal((true, true, false), (onServer.WritesToLogger, onServer.WritesToBrowserConsole, onServer.WritesTelemetryMetrics));
		Assert.Equal((false, true), (inWebAssembly.WritesToLogger, inWebAssembly.WritesToBrowserConsole));
	}

	[Fact]
	public void The_defaults_are_valid_with_no_warnings()
	{
		var validation = WhyDidYouRenderConfigValidator.Validate(new WhyDidYouRenderConfig());

		Assert.True(validation.IsValid);
		Assert.Empty(validation.Warnings);
	}

	[Fact]
	public async Task Startup_validation_stops_a_hosted_app_with_invalid_settings()
	{
		const double invalid = -1;
		using var provider = HostedAppProvider(c => c.FrequentRerenderThreshold = invalid);

		var exception = await Assert.ThrowsAsync<OptionsValidationException>(() => StartupValidationOf(provider).StartAsync(default));

		Assert.Equal([$"FrequentRerenderThreshold must be zero or more renders per second (it's {invalid})."], exception.Failures);
	}

	[Theory]
	[InlineData("true")]
	[InlineData("false")]
	public async Task Startup_validation_stops_a_hosted_app_with_a_setting_that_cannot_be_read(string enabled)
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Enabled", enabled), new("Output", "Browser")]).Build();
		var services = new ServiceCollection();
		services.AddWhyDidYouRender(configuration);
		using var provider = services.BuildServiceProvider();

		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => StartupValidationOf(provider).StartAsync(default));

		Assert.Contains("'Output'", exception.Message);
	}

	[Fact]
	public async Task Startup_validation_passes_valid_settings()
	{
		using var provider = HostedAppProvider(_ => { });

		await StartupValidationOf(provider).StartAsync(default);
	}

	[Fact]
	public async Task Startup_validation_only_warns_once_about_invalid_settings_while_tracking_is_off()
	{
		using var provider = HostedAppProvider(c =>
		{
			c.Enabled = false;
			c.MaxTrackedFieldsPerComponent = -1;
		});

		await StartupValidationOf(provider).StartAsync(default);
		var holder = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();

		Assert.False(holder.Current.Enabled);
		var warning = Assert.Single(provider.GetFakeLogCollector().GetSnapshot());
		Assert.Equal((LogLevel.Warning, 1202), (warning.Level, warning.Id.Id));
		Assert.Contains("MaxTrackedFieldsPerComponent can't be negative", warning.Message);
	}

	[Fact]
	public void Settings_that_cannot_be_read_write_nowhere_until_a_reload_fixes_them()
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Output", "Browser")]).Build();
		var services = new ServiceCollection();
		services.AddWhyDidYouRender(configuration);
		using var provider = services.BuildServiceProvider();
		using var holder = new WhyDidYouRenderOptionsHolder(
			provider.GetRequiredService<IOptionsFactory<WhyDidYouRenderConfig>>(),
			provider.GetServices<IOptionsChangeTokenSource<WhyDidYouRenderConfig>>(),
			new LoggerFactory(),
			new HostingEnvironment { EnvironmentName = Environments.Production }
		);
		Assert.Same(TrackingOptions.Disabled, holder.Current);
		Assert.False(holder.Current.WritesToBrowserConsole);

		configuration["Output"] = "Both";
		configuration.Reload();

		// The server's browser console guard still holds for settings that only became readable later.
		Assert.Equal((true, true), (holder.Current.Enabled, holder.Current.WritesToLogger));
		Assert.False(holder.Current.WritesToBrowserConsole);
	}

	[Fact]
	public void Invalid_settings_while_tracking_is_off_are_a_warning_not_an_error()
	{
		var (holder, logs, _) = CreateHolder(new WhyDidYouRenderConfig { Enabled = false, MaxTrackedFieldsPerComponent = -1 });

		Assert.False(holder.Current.Enabled);
		var warning = Assert.Single(logs.GetSnapshot());
		Assert.Equal((LogLevel.Warning, 1202), (warning.Level, warning.Id.Id));
		Assert.Contains("MaxTrackedFieldsPerComponent can't be negative", warning.Message);
	}

	[Fact]
	public void A_reload_that_turns_tracking_off_with_invalid_settings_turns_it_off()
	{
		var (holder, logs, monitor) = CreateHolder(new WhyDidYouRenderConfig());

		monitor.Change(new WhyDidYouRenderConfig { Enabled = false, MaxTrackedFieldsPerComponent = -1 });

		Assert.False(holder.Current.Enabled);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Message.Contains("kept the previous settings"));
	}

	[Fact]
	public void A_reload_with_the_same_values_keeps_the_snapshot_and_logs_nothing_again()
	{
		var (holder, logs, monitor) = CreateHolder(
			new WhyDidYouRenderConfig { Output = TrackingOutput.None, ExcludeComponents = ["Grid*"] }
		);
		var before = holder.Current;
		var logsBefore = logs.GetSnapshot().Count;

		monitor.Change(new WhyDidYouRenderConfig { Output = TrackingOutput.None, ExcludeComponents = ["Grid*"] });

		Assert.Same(before, holder.Current);
		Assert.Equal(logsBefore, logs.GetSnapshot().Count);
	}

	[Fact]
	public void A_reload_back_to_the_settings_in_use_after_an_invalid_one_keeps_the_snapshot()
	{
		var (holder, _, monitor) = CreateHolder(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose });
		var before = holder.Current;

		monitor.Change(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose, MaxTrackedFieldsPerComponent = -1 });
		monitor.Change(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose });

		Assert.Same(before, holder.Current);
	}

	[Fact]
	public void A_reload_back_to_invalid_startup_settings_after_turning_tracking_off_says_they_are_invalid()
	{
		var invalid = () => new WhyDidYouRenderConfig { MaxTrackedFieldsPerComponent = -1 };
		var (holder, logs, monitor) = CreateHolder(invalid());

		monitor.Change(new WhyDidYouRenderConfig { Enabled = false, FrequentRerenderThreshold = -1 });
		monitor.Change(invalid());

		Assert.False(holder.Current.Enabled);
		var reloadError = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1201);
		Assert.Contains("MaxTrackedFieldsPerComponent can't be negative", reloadError.Message);
	}

	[Fact]
	public void A_reload_with_an_equal_list_keeps_the_snapshot()
	{
		var (holder, _, monitor) = CreateHolder(new WhyDidYouRenderConfig { IncludeNamespaces = ["App.Pages", "App.Shared"] });
		var before = holder.Current;

		monitor.Change(new WhyDidYouRenderConfig { IncludeNamespaces = ["App.Pages", "App.Shared"] });

		Assert.Same(before, holder.Current);
	}

	[Fact]
	public void A_reload_that_changes_any_setting_replaces_the_snapshot()
	{
		var settings = typeof(WhyDidYouRenderConfig).GetProperties().Where(p => p.CanWrite).ToList();
		Assert.NotEmpty(settings);

		Assert.All(
			settings,
			setting =>
			{
				var (holder, _, monitor) = CreateHolder(new WhyDidYouRenderConfig());
				var before = holder.Current;
				var changed = new WhyDidYouRenderConfig();
				setting.SetValue(changed, DifferentValue(setting.PropertyType, setting.GetValue(changed)));

				monitor.Change(changed);

				Assert.True(!ReferenceEquals(before, holder.Current), $"Changing {setting.Name} kept the old snapshot.");
			}
		);
	}

	[Fact]
	public void A_reload_logs_only_the_warnings_it_did_not_log_last_time()
	{
		var (_, logs, monitor) = CreateHolder(new WhyDidYouRenderConfig { Output = TrackingOutput.None });

		monitor.Change(new WhyDidYouRenderConfig { Output = TrackingOutput.None, EnableStateTracking = false });

		var warnings = logs.GetSnapshot().Select(r => r.Message).ToList();
		Assert.Equal(2, warnings.Count);
		Assert.Contains("nothing is written anywhere", warnings[0]);
		Assert.Contains("EnableStateTracking is off", warnings[1]);
	}

	/// <summary>A valid value other than <paramref name="current"/>. A setting of a new type fails here until it's added.</summary>
	private static object DifferentValue(Type type, object? current)
	{
		var enumType = Nullable.GetUnderlyingType(type) ?? type;
		return type switch
		{
			_ when type == typeof(bool) => !(bool)current!,
			_ when type == typeof(int) => (int)current! + 1,
			_ when type == typeof(double) => (double)current! + 1,
			_ when enumType.IsEnum => Enum.GetValues(enumType).Cast<object>().First(v => !v.Equals(current)),
			_ when type == typeof(List<string>) => new List<string> { "Changed" },
			_ when type == typeof(HashSet<string>) => new HashSet<string> { "Changed" },
			_ => throw new InvalidOperationException($"No test value for a setting of type {type}."),
		};
	}

	private static ServiceProvider HostedAppProvider(Action<WhyDidYouRenderConfig> configure)
	{
		var services = new ServiceCollection();
		services.AddFakeLogging();
		services.AddWhyDidYouRender(configure);
		return services.BuildServiceProvider();
	}

	private static IHostedService StartupValidationOf(IServiceProvider provider) =>
		provider.GetServices<IHostedService>().OfType<StartupValidation>().Single();

	private static (WhyDidYouRenderOptionsHolder Holder, FakeLogCollector Logs, TestOptionsMonitor Monitor) CreateHolder(
		WhyDidYouRenderConfig config
	)
	{
		var logs = new FakeLogCollector();
		var monitor = new TestOptionsMonitor(config);
		var holder = new WhyDidYouRenderOptionsHolder(monitor, [monitor], new LoggerFactory([new FakeLoggerProvider(logs)]));
		return (holder, logs, monitor);
	}
}

/// <summary>Stands in for .NET's options: settings tests can push new values through, as a configuration reload would.</summary>
internal sealed class TestOptionsMonitor(WhyDidYouRenderConfig initial)
	: IOptionsFactory<WhyDidYouRenderConfig>,
		IOptionsChangeTokenSource<WhyDidYouRenderConfig>
{
	private WhyDidYouRenderConfig _config = initial;
	private CancellationTokenSource _change = new();

	public string? Name => Options.DefaultName;

	public WhyDidYouRenderConfig Create(string name) => _config;

	public IChangeToken GetChangeToken() => new CancellationChangeToken(_change.Token);

	public void Change(WhyDidYouRenderConfig config)
	{
		_config = config;
		Interlocked.Exchange(ref _change, new()).Cancel();
	}
}
