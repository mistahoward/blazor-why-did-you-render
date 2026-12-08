using System.Globalization;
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
		using var provider = HostedAppProvider(c => c.FrequentRerenderThreshold = -1);

		var exception = await Assert.ThrowsAsync<OptionsValidationException>(() => StartupValidationOf(provider).StartAsync(default));

		Assert.Equal(["FrequentRerenderThreshold must be zero or more renders per second (it's -1)."], exception.Failures);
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
