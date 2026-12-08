// These tests use the 3.x settings on purpose, to check they keep working as documented until 5.0.
#pragma warning disable WDYR001

using System.Reflection;
using System.Text;
using System.Text.Json;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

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

	[Theory]
	[InlineData(true, TelemetrySpans.None, TelemetrySpans.All)]
	[InlineData(true, TelemetrySpans.Avoidable, TelemetrySpans.Avoidable)]
	[InlineData(false, TelemetrySpans.Avoidable, TelemetrySpans.None)]
	[InlineData(false, TelemetrySpans.All, TelemetrySpans.None)]
	public void The_last_span_setting_in_code_wins(bool oldSetting, TelemetrySpans newSetting, TelemetrySpans whenOldIsLast)
	{
		var newLast = new WhyDidYouRenderConfig { EnableOtelTraces = oldSetting, OpenTelemetrySpans = newSetting };
		var oldLast = new WhyDidYouRenderConfig { OpenTelemetrySpans = newSetting, EnableOtelTraces = oldSetting };

		Assert.Equal(newSetting, SpansOf(newLast));
		Assert.Equal(whenOldIsLast, SpansOf(oldLast));
	}

	[Theory]
	[InlineData("""{ "EnableOtelTraces": true, "OpenTelemetrySpans": "None" }""", TelemetrySpans.None)]
	[InlineData("""{ "OpenTelemetrySpans": "None", "EnableOtelTraces": true }""", TelemetrySpans.None)]
	[InlineData("""{ "OpenTelemetrySpans": "Avoidable", "EnableOtelTraces": false }""", TelemetrySpans.Avoidable)]
	[InlineData("""{ "OpenTelemetrySpans": "Avoidable" }""", TelemetrySpans.Avoidable)]
	[InlineData("""{ "EnableOtelTraces": true }""", TelemetrySpans.All)]
	public void OpenTelemetrySpans_wins_when_configuration_has_both_and_code_wins_over_configuration(string json, TelemetrySpans expected)
	{
		Assert.Equal(expected, SpansOf(Bind(json).Config));

		var oldInCode = Bind(json).Config;
		oldInCode.EnableOtelTraces = false;
		Assert.Equal(TelemetrySpans.None, SpansOf(oldInCode));
		oldInCode.EnableOtelTraces = true;
		Assert.Equal(TelemetrySpans.All, SpansOf(oldInCode));

		var newInCode = Bind(json).Config;
		newInCode.OpenTelemetrySpans = TelemetrySpans.None;
		Assert.Equal(TelemetrySpans.None, SpansOf(newInCode));
	}

	[Fact]
	public void The_warning_names_EnableOtelTraces_but_not_OpenTelemetrySpans()
	{
		Assert.Contains("EnableOtelTraces (now OpenTelemetrySpans)", Assert.Single(Bind("""{ "EnableOtelTraces": true }""").Warnings));
		Assert.Empty(Bind("""{ "OpenTelemetrySpans": "Avoidable" }""").Warnings);
	}

	[Fact]
	public void A_reload_that_adds_or_removes_a_span_setting_takes_effect()
	{
		var keys = new Dictionary<string, string?> { ["Output"] = "OpenTelemetry", ["EnableOtelTraces"] = "true" };
		var configuration = new ConfigurationBuilder().Add(new DictionarySource(keys)).Build();
		using var provider = BuildProvider(configuration);
		var holder = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		Assert.Equal(TelemetrySpans.All, holder.Current.TelemetrySpans);

		keys["OpenTelemetrySpans"] = "None";
		configuration.Reload();
		Assert.Equal(TelemetrySpans.None, holder.Current.TelemetrySpans);

		keys.Remove("OpenTelemetrySpans");
		configuration.Reload();
		Assert.Equal(TelemetrySpans.All, holder.Current.TelemetrySpans);

		keys.Remove("EnableOtelTraces");
		configuration.Reload();
		Assert.Equal(TelemetrySpans.None, holder.Current.TelemetrySpans);
	}

	[Fact]
	public void Output_Logger_still_writes_through_ILogger()
	{
		var options = TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Logger }, isBrowser: false);

		Assert.True(options.WritesToLogger);
		Assert.False(options.WritesToBrowserConsole);
	}

	[Fact]
	public void Renamed_settings_forward_both_ways()
	{
		var setByOldName = new WhyDidYouRenderConfig { AutoTrackSimpleTypes = false, MaxParameterChangesToLog = 3 };
		Assert.Equal((false, 3, true), (setByOldName.AutoTrackFields, setByOldName.MaxChangesListed, setByOldName.DetectAvoidableRenders));
		setByOldName.DetectUnnecessaryRerenders = false;
		Assert.False(setByOldName.DetectAvoidableRenders);

		var setByNewName = new WhyDidYouRenderConfig { AutoTrackFields = false, MaxChangesListed = 3 };
		Assert.Equal(
			(false, 3, true),
			(setByNewName.AutoTrackSimpleTypes, setByNewName.MaxParameterChangesToLog, setByNewName.DetectUnnecessaryRerenders)
		);
		setByNewName.DetectAvoidableRenders = false;
		Assert.False(setByNewName.DetectUnnecessaryRerenders);
	}

	[Theory]
	[InlineData("AutoTrackSimpleTypes", "AutoTrackFields", "false")]
	[InlineData("DetectUnnecessaryRerenders", "DetectAvoidableRenders", "false")]
	[InlineData("MaxParameterChangesToLog", "MaxChangesListed", "3")]
	public void A_renamed_setting_binds_by_either_key_and_only_the_old_one_is_named(string oldName, string newName, string value)
	{
		var byOldKey = Bind($$"""{ "{{oldName}}": {{value}} }""");
		var byNewKey = Bind($$"""{ "{{newName}}": {{value}} }""");

		Assert.Equal(value, Value(byOldKey.Config, newName));
		Assert.Contains($"{oldName} (now {newName})", Assert.Single(byOldKey.Warnings));
		Assert.Equal(value, Value(byNewKey.Config, newName));
		Assert.Empty(byNewKey.Warnings);
	}

	/// <summary>
	/// The binder also sets settings that have no key, to the value they already have. So the new name can only win, even
	/// when it asks for the default, if the binder sets it after the old one.
	/// </summary>
	[Theory]
	[InlineData("AutoTrackSimpleTypes", "false", "AutoTrackFields", "true")]
	[InlineData("AutoTrackSimpleTypes", "true", "AutoTrackFields", "false")]
	[InlineData("DetectUnnecessaryRerenders", "false", "DetectAvoidableRenders", "true")]
	[InlineData("DetectUnnecessaryRerenders", "true", "DetectAvoidableRenders", "false")]
	[InlineData("MaxParameterChangesToLog", "3", "MaxChangesListed", "10")]
	[InlineData("MaxParameterChangesToLog", "10", "MaxChangesListed", "3")]
	[InlineData("MaxParameterChangesToLog", "-1", "MaxChangesListed", "7")]
	public void The_new_name_wins_when_configuration_has_both(string oldName, string oldValue, string newName, string newValue)
	{
		var oldKeyFirst = Bind($$"""{ "{{oldName}}": {{oldValue}}, "{{newName}}": {{newValue}} }""");
		var newKeyFirst = Bind($$"""{ "{{newName}}": {{newValue}}, "{{oldName}}": {{oldValue}} }""");

		Assert.Equal(newValue, Value(oldKeyFirst.Config, newName));
		Assert.Equal(newValue, Value(newKeyFirst.Config, newName));
	}

	[Fact]
	public void A_reload_that_changes_nothing_keeps_the_snapshot_and_names_a_renamed_setting_once()
	{
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["MaxParameterChangesToLog"] = "3" })
			.Build();
		using var provider = BuildProvider(configuration);
		var holder = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		var before = holder.Current;

		configuration.Reload();

		Assert.Same(before, holder.Current);
		Assert.Contains("MaxParameterChangesToLog", Assert.Single(Warnings(provider)));

		configuration["MaxParameterChangesToLog"] = "4";
		configuration.Reload();

		Assert.Equal(4, holder.Current.MaxChangesListed);
		Assert.Single(Warnings(provider));
	}

	[Fact]
	public void An_invalid_value_set_by_its_old_name_is_an_error_that_gives_both_names()
	{
		const int invalid = -1;
		var config = new WhyDidYouRenderConfig { MaxParameterChangesToLog = invalid };

		var error = Assert.Single(WhyDidYouRenderConfigValidator.Validate(config).Errors);

		Assert.Equal($"MaxChangesListed (MaxParameterChangesToLog in 3.x) can't be negative (it's {invalid}).", error);
	}

	[Theory]
	[InlineData(typeof(OptedOutByNewName))]
	[InlineData(typeof(OptedOutByOldName))]
	public void A_component_turns_auto_tracking_off_by_either_attribute_property(Type component)
	{
		var plan = TrackedFieldCatalog.For(component).GetPlan(TestTrackingOptions.Default);

		Assert.Equal(["_marked"], plan.Members.Where(m => m.Kind == MemberKind.State).Select(m => m.DisplayName));
		Assert.False(new StateTrackingOptionsAttribute { AutoTrackFields = false }.AutoTrackSimpleTypes);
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
	public void GetConfigurationSummary_keeps_the_3x_names_for_the_3x_code_that_reads_it()
	{
		var summary = new WhyDidYouRenderConfig { AutoTrackFields = false, DetectAvoidableRenders = false }.GetConfigurationSummary();

		Assert.Equal(false, summary["AutoTrackSimpleTypes"]);
		Assert.Equal(false, summary["DetectUnnecessaryRerenders"]);
	}

	[Fact]
	public void The_warning_names_only_the_old_names_that_change_something()
	{
		var warning = Assert.Single(Bind("""{ "AutoTrackSimpleTypes": true, "MaxParameterChangesToLog": 3 }""").Warnings);

		Assert.Contains("MaxParameterChangesToLog (now MaxChangesListed)", warning);
		Assert.DoesNotContain("AutoTrackSimpleTypes", warning);
	}

	[Fact]
	public void AdaptForEnvironment_changes_nothing()
	{
		var config = new WhyDidYouRenderConfig { Output = TrackingOutput.Both };

		Assert.False(config.AdaptForEnvironment(BlazorHostingModel.WebAssembly));
		Assert.Equal(TrackingOutput.Both, config.Output);
	}

	[StateTrackingOptions(AutoTrackFields = false)]
	private sealed class OptedOutByNewName : WidgetWithTwoFields;

	[StateTrackingOptions(AutoTrackSimpleTypes = false)]
	private sealed class OptedOutByOldName : WidgetWithTwoFields;

	private abstract class WidgetWithTwoFields : ComponentBase
	{
		[TrackState]
		private int _marked = 1;

		private int _unmarked = 1;

		public int Touch() => _marked++ + _unmarked++;
	}

	/// <summary>Reads its keys again on every reload, so a test can remove one.</summary>
	private sealed class DictionarySource(Dictionary<string, string?> keys) : ConfigurationProvider, IConfigurationSource
	{
		public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

		public override void Load() => Data = new Dictionary<string, string?>(keys, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Which renders get a span with these settings and OpenTelemetry output on.</summary>
	private static TelemetrySpans SpansOf(WhyDidYouRenderConfig config)
	{
		config.Output |= TrackingOutput.OpenTelemetry;
		return TrackingOptions.From(config, isBrowser: false).TelemetrySpans;
	}

	/// <summary>The settings and startup warnings an app gets from this configuration section.</summary>
	private static (WhyDidYouRenderConfig Config, List<string> Warnings) Bind(string json)
	{
		using var provider = BuildProvider(
			new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build()
		);
		_ = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		return (provider.GetRequiredService<IOptions<WhyDidYouRenderConfig>>().Value, Warnings(provider));
	}

	private static ServiceProvider BuildProvider(IConfiguration configuration)
	{
		var services = new ServiceCollection();
		services.AddFakeLogging();
		services.AddWhyDidYouRender(configuration);
		return services.BuildServiceProvider();
	}

	private static List<string> Warnings(IServiceProvider provider) =>
		[.. provider.GetFakeLogCollector().GetSnapshot().Where(r => r.Level >= LogLevel.Warning).Select(r => r.Message)];

	/// <summary>The setting's value as it's written in JSON.</summary>
	private static string Value(WhyDidYouRenderConfig config, string name) =>
		JsonSerializer.Serialize(typeof(WhyDidYouRenderConfig).GetProperty(name)!.GetValue(config));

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
