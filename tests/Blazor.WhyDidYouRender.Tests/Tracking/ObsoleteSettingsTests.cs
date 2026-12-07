// These tests use the 3.x settings on purpose, to check they keep working as documented until 5.0.
#pragma warning disable WDYR001

using System.Reflection;
using System.Text;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class ObsoleteSettingsTests
{
	[Fact]
	public void EnableOpenTelemetry_still_turns_OpenTelemetry_output_on()
	{
		Assert.False(TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false).WritesTelemetryMetrics);

		var options = TrackingOptions.From(new WhyDidYouRenderConfig { EnableOpenTelemetry = true }, isBrowser: false);

		Assert.True(options.WritesTelemetryMetrics);
	}

	[Fact]
	public void EnableOtelTraces_still_asks_for_a_span_for_every_render()
	{
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry, EnableOtelTraces = true };

		Assert.Equal(TelemetrySpans.All, TrackingOptions.From(config, isBrowser: false).TelemetrySpans);
	}

	[Fact]
	public void EnableOtelTraces_is_off_by_default_because_spans_are_opt_in()
	{
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry };

		Assert.False(config.EnableOtelTraces);
		Assert.Equal(TelemetrySpans.None, TrackingOptions.From(config, isBrowser: false).TelemetrySpans);
	}

	[Fact]
	public void OpenTelemetrySpans_wins_over_EnableOtelTraces()
	{
		var config = new WhyDidYouRenderConfig
		{
			Output = TrackingOutput.OpenTelemetry,
			EnableOtelTraces = true,
			OpenTelemetrySpans = TelemetrySpans.Avoidable,
		};

		Assert.Equal(TelemetrySpans.Avoidable, TrackingOptions.From(config, isBrowser: false).TelemetrySpans);
	}

	[Fact]
	public void Output_Logger_still_writes_through_ILogger()
	{
		var options = TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Logger }, isBrowser: false);

		Assert.True(options.WritesToLogger);
		Assert.False(options.WritesToBrowserConsole);
	}

	[Fact]
	public void Every_setting_that_does_nothing_is_named_when_it_is_set()
	{
		var settingsThatDoNothing = typeof(WhyDidYouRenderConfig)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Where(p => p.GetCustomAttribute<ObsoleteAttribute>()?.Message == ObsoleteMessages.SettingDoesNothing)
			.ToList();

		Assert.NotEmpty(settingsThatDoNothing);
		Assert.All(
			settingsThatDoNothing,
			setting =>
			{
				var config = new WhyDidYouRenderConfig();
				setting.SetValue(config, ValueOtherThan(setting, setting.GetValue(config)));

				Assert.Equal([setting.Name], config.SettingsThatDoNothingInUse());
			}
		);
	}

	[Fact]
	public void Settings_left_at_their_defaults_are_not_named()
	{
		var config = new WhyDidYouRenderConfig();

		Assert.Empty(config.SettingsThatDoNothingInUse());
		Assert.Empty(config.MovedSettingsInUse());
	}

	[Fact]
	public void A_3x_configuration_file_still_loads_and_startup_names_its_old_settings()
	{
		var configuration = new ConfigurationBuilder()
			.AddJsonStream(
				new MemoryStream(
					Encoding.UTF8.GetBytes(
						"""{ "Output": "Logger", "EnableOpenTelemetry": true, "MaxTrackedComponents": 200, "IncludeSessionInfo": false }"""
					)
				)
			)
			.Build();
		var services = new ServiceCollection();
		services.AddFakeLogging();
		services.AddWhyDidYouRender(configuration);
		using var provider = services.BuildServiceProvider();

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

		Assert.True(options.Enabled);
		Assert.True(options.WritesToLogger);
		Assert.True(options.WritesTelemetryMetrics);
		var warnings = provider.GetFakeLogCollector().GetSnapshot().Where(r => r.Level == LogLevel.Warning).Select(r => r.Message).ToList();
		var doNothing = Assert.Single(warnings, w => w.Contains("#settings-that-do-nothing"));
		Assert.Contains("MaxTrackedComponents", doNothing);
		Assert.Contains("IncludeSessionInfo", doNothing);
		var moved = Assert.Single(warnings, w => w.Contains("#settings-that-moved"));
		Assert.Contains("EnableOpenTelemetry", moved);
		Assert.Contains("Output = Logger", moved);
	}

	[Fact]
	public void Validate_returns_what_the_4_0_checks_find()
	{
		var config = new WhyDidYouRenderConfig { MaxTrackedFieldsPerComponent = -1 };

		var error = Assert.Single(config.Validate(BlazorHostingModel.Server));
		Assert.Contains("MaxTrackedFieldsPerComponent", error);
		Assert.Throws<InvalidOperationException>(() => config.ValidateAndThrow(BlazorHostingModel.WebAssembly));
		Assert.Empty(new WhyDidYouRenderConfig().Validate(BlazorHostingModel.WebAssembly));
	}

	[Fact]
	public void AdaptForEnvironment_changes_nothing()
	{
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.Both };

		Assert.False(config.AdaptForEnvironment(BlazorHostingModel.WebAssembly));
		Assert.Equal(TrackingOutput.Both, config.Output);
	}

	private static object ValueOtherThan(PropertyInfo setting, object? current) =>
		current switch
		{
			bool flag => !flag,
			int number => number + 1,
			Enum value => Enum.GetValues(value.GetType()).Cast<object>().First(other => !other.Equals(value)),
			null when Nullable.GetUnderlyingType(setting.PropertyType) is { IsEnum: true } enumType => Enum.GetValues(enumType)
				.GetValue(0)!,
			null => Activator.CreateInstance(setting.PropertyType)!,
			_ => throw new NotSupportedException($"Pick a non-default value for {setting.Name} ({setting.PropertyType})."),
		};
}
