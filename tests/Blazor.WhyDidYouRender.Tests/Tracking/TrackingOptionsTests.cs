using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class TrackingOptionsTests
{
	private static readonly PropertyInfo[] _settings = typeof(TrackingOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance);

	[Fact]
	public void The_default_settings_track_everything_and_write_to_ILogger_and_the_browser_console()
	{
		var defaults = TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false);
		var expected = new Dictionary<string, object>
		{
			[nameof(TrackingOptions.Enabled)] = true,
			[nameof(TrackingOptions.TrackParameterChanges)] = true,
			[nameof(TrackingOptions.DetectAvoidableRenders)] = true,
			[nameof(TrackingOptions.EnableStateTracking)] = true,
			[nameof(TrackingOptions.AutoTrackFields)] = true,
			[nameof(TrackingOptions.TrackInheritedFields)] = true,
			[nameof(TrackingOptions.MaxTrackedFieldsPerComponent)] = 50,
			[nameof(TrackingOptions.TrackRenderDuration)] = true,
			[nameof(TrackingOptions.FrequentRenderThreshold)] = 5.0,
			[nameof(TrackingOptions.Verbosity)] = TrackingVerbosity.Normal,
			[nameof(TrackingOptions.MaxChangesListed)] = 10,
			[nameof(TrackingOptions.WritesToLogger)] = true,
			[nameof(TrackingOptions.WritesToBrowserConsole)] = true,
			[nameof(TrackingOptions.FallsBackToLogger)] = false,
			[nameof(TrackingOptions.IsBrowserConsoleHeldBack)] = false,
			[nameof(TrackingOptions.WritesTelemetryMetrics)] = false,
			[nameof(TrackingOptions.TelemetrySpans)] = TelemetrySpans.None,
		};
		var filters = _settings.Where(p => p.PropertyType == typeof(ComponentFilter)).ToList();

		Assert.Equal(expected.Keys.Order(), _settings.Except(filters).Select(p => p.Name).Order());
		Assert.All(expected, setting => Assert.Equal(setting.Value, _settings.Single(p => p.Name == setting.Key).GetValue(defaults)));
		Assert.All(filters, filter => Assert.True(((ComponentFilter)filter.GetValue(defaults)!).Allows(typeof(TrackingOptionsTests))));
	}

	[Fact]
	public void The_only_ready_made_snapshot_in_the_library_writes_nowhere()
	{
		// A ready-made snapshot doesn't know the host, so one with the browser console on would skip the server's guard.
		var snapshots = typeof(TrackingOptions)
			.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
			.Where(p => p.PropertyType == typeof(TrackingOptions))
			.Select(p => p.Name);

		Assert.Equal([nameof(TrackingOptions.Disabled)], snapshots);
	}

	[Fact]
	public void Disabled_is_tracking_off_with_every_output_off()
	{
		var disabled = TrackingOptions.Disabled;

		Assert.Equal(
			(false, false, false, false, false, TelemetrySpans.None),
			(
				disabled.Enabled,
				disabled.WritesToLogger,
				disabled.WritesToBrowserConsole,
				disabled.IsBrowserConsoleHeldBack,
				disabled.WritesTelemetryMetrics,
				disabled.TelemetrySpans
			)
		);
	}
}
