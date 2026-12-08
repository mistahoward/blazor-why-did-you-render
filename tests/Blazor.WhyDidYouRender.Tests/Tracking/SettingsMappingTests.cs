using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Config = Blazor.WhyDidYouRender.Configuration.WhyDidYouRenderConfig;
using Options = Blazor.WhyDidYouRender.Tracking.TrackingOptions;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Changes each setting on its own and looks at every option, so one that reaches another setting's option fails, and so
/// does a new setting that isn't in the table.
/// </summary>
public class SettingsMappingTests
{
	/// <summary>Each setting, a value that isn't the one it starts with, and the options that value changes.</summary>
	private static readonly Dictionary<string, Change> _changes = new()
	{
		[nameof(Config.Enabled)] = Copied(false, nameof(Options.Enabled)),
		[nameof(Config.Verbosity)] = Copied(TrackingVerbosity.Verbose, nameof(Options.Verbosity)),
		[nameof(Config.TrackParameterChanges)] = Copied(false, nameof(Options.TrackParameterChanges)),
		[nameof(Config.TrackPerformance)] = Copied(false, nameof(Options.TrackRenderDuration)),
		[nameof(Config.MaxChangesListed)] = Copied(3, nameof(Options.MaxChangesListed)),
		[nameof(Config.DetectAvoidableRenders)] = Copied(false, nameof(Options.DetectAvoidableRenders)),
		[nameof(Config.FrequentRerenderThreshold)] = Copied(12.5, nameof(Options.FrequentRenderThreshold)),
		[nameof(Config.EnableStateTracking)] = Copied(false, nameof(Options.EnableStateTracking)),
		[nameof(Config.AutoTrackFields)] = Copied(false, nameof(Options.AutoTrackFields)),
		[nameof(Config.MaxTrackedFieldsPerComponent)] = Copied(7, nameof(Options.MaxTrackedFieldsPerComponent)),
		[nameof(Config.TrackInheritedFields)] = Copied(false, nameof(Options.TrackInheritedFields)),
		[nameof(Config.OpenTelemetrySpans)] = Copied(TelemetrySpans.Avoidable, nameof(Options.TelemetrySpans)),
		[nameof(Config.EnableOtelMetrics)] = Copied(false, nameof(Options.WritesTelemetryMetrics)),
		[nameof(Config.Output)] = new(
			TrackingOutput.Console,
			(nameof(Options.IsBrowserConsoleHeldBack), false),
			(nameof(Options.WritesTelemetryMetrics), false)
		),
		[nameof(Config.AllowBrowserConsoleOutsideDevelopment)] = new(
			true,
			(nameof(Options.IsBrowserConsoleHeldBack), false),
			(nameof(Options.WritesToBrowserConsole), true)
		),
		// A filter's value is the widgets it lets through. Only the namespace lists and the state lists match full names.
		[nameof(Config.IncludeComponents)] = Filtered(nameof(CounterWidget), nameof(Options.Components), "CounterWidget"),
		[nameof(Config.ExcludeComponents)] = Filtered(nameof(CounterWidget), nameof(Options.Components), "GridWidget"),
		[nameof(Config.IncludeNamespaces)] = Filtered("*.Tests.*CounterWidget", nameof(Options.Components), "CounterWidget"),
		[nameof(Config.ExcludeNamespaces)] = Filtered("*.Tests.*CounterWidget", nameof(Options.Components), "GridWidget"),
		[nameof(Config.IncludeInStateTracking)] = Filtered(
			"*.Tests.*CounterWidget",
			nameof(Options.StateTrackedComponents),
			"CounterWidget"
		),
		[nameof(Config.ExcludeFromStateTracking)] = Filtered(
			"*.Tests.*CounterWidget",
			nameof(Options.StateTrackedComponents),
			"GridWidget"
		),
	};

	public static TheoryData<string> Settings =>
		[
			.. typeof(Config)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Where(p => p.GetCustomAttribute<ObsoleteAttribute>() is null)
				.Select(p => p.Name),
		];

	[Theory]
	[MemberData(nameof(Settings))]
	public void Each_setting_changes_its_own_options_and_no_others(string setting)
	{
		Assert.True(_changes.TryGetValue(setting, out var change), $"Add {setting} to the table, with the options it changes.");
		// Every output is asked for, and a server in production holds the browser console back, so each output setting shows.
		var config = new Config { Output = TrackingOutput.Both | TrackingOutput.OpenTelemetry };
		var before = OptionsFrom(config);

		typeof(Config).GetProperty(setting)!.SetValue(config, change.Value);

		Assert.Equal(change.Options, OptionsFrom(config).Except(before).OrderBy(option => option.Name, StringComparer.Ordinal));
	}

	private static List<(string Name, object? Value)> OptionsFrom(Config config)
	{
		var options = Options.From(config, isBrowser: false, new HostingEnvironment { EnvironmentName = Environments.Production });
		return
		[
			.. typeof(Options)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Select(p => (p.Name, p.GetValue(options) is ComponentFilter filter ? WidgetsAllowedBy(filter) : p.GetValue(options))),
		];
	}

	private static string WidgetsAllowedBy(ComponentFilter filter) =>
		string.Join(", ", new[] { typeof(CounterWidget), typeof(GridWidget) }.Where(filter.Allows).Select(widget => widget.Name));

	private static Change Copied(object value, string option) => new(value, (option, value));

	private static Change Filtered(string pattern, string option, string allowedWidgets) =>
		new(new List<string> { pattern }, (option, allowedWidgets));

	private sealed record Change(object Value, params (string Name, object? Value)[] Options);

	private sealed class CounterWidget;

	private sealed class GridWidget;
}
