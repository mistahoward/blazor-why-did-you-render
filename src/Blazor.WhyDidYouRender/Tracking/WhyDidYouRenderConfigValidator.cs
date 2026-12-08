using Blazor.WhyDidYouRender.Configuration;
using static System.FormattableString;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>What's wrong with a configuration: errors make it unusable, warnings are worth knowing about.</summary>
internal sealed record ConfigValidationResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
	public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// The only validation of <see cref="WhyDidYouRenderConfig"/>. It fails only on values that can't mean
/// anything (a negative count, a threshold that isn't a number); everything else is at most a warning,
/// because a diagnostics package shouldn't stop an app from starting over a questionable setting.
/// </summary>
internal static class WhyDidYouRenderConfigValidator
{
	private static readonly int _definedOutputFlags = Enum.GetValues<TrackingOutput>().Aggregate(0, (all, flag) => all | (int)flag);

	public static ConfigValidationResult Validate(WhyDidYouRenderConfig config)
	{
		var errors = new List<string>();
		var warnings = new List<string>();

		if (config.MaxTrackedFieldsPerComponent < 0)
			errors.Add(
				Invariant($"{nameof(config.MaxTrackedFieldsPerComponent)} can't be negative (it's {config.MaxTrackedFieldsPerComponent}).")
			);
		if (config.MaxChangesListed < 0)
			errors.Add(
				Invariant(
					$"{nameof(config.MaxChangesListed)} (MaxParameterChangesToLog in 3.x) can't be negative (it's {config.MaxChangesListed})."
				)
			);

		var isThresholdANumber = double.IsFinite(config.FrequentRerenderThreshold);
		if (!isThresholdANumber || config.FrequentRerenderThreshold < 0)
			errors.Add(
				Invariant(
					$"{nameof(config.FrequentRerenderThreshold)} must be zero or more renders per second (it's {config.FrequentRerenderThreshold})."
				)
			);

		if (!Enum.IsDefined(config.OpenTelemetrySpans))
			errors.Add(Invariant($"{nameof(config.OpenTelemetrySpans)} has no setting {(int)config.OpenTelemetrySpans}."));
		if (!Enum.IsDefined(config.Verbosity))
			errors.Add(Invariant($"{nameof(config.Verbosity)} has no setting {(int)config.Verbosity}."));
		var undefinedOutputFlags = (int)config.Output & ~_definedOutputFlags;
		if (undefinedOutputFlags != 0)
			errors.Add(Invariant($"{nameof(config.Output)} has no setting {undefinedOutputFlags} (it's {(int)config.Output})."));

		var options = TrackingOptions.From(config);
		var writesTelemetry = options.WritesTelemetryMetrics || options.TelemetrySpans != TelemetrySpans.None;
		var writesNowhere = !options.WritesToLogger && !options.WritesToBrowserConsole && !writesTelemetry;
		var asksForTelemetry = config.Output.HasFlag(TrackingOutput.OpenTelemetry) || config.AsksForOpenTelemetryTheOldWay;
		if (config.Enabled && writesNowhere)
		{
			// An enum value without a name is written in the current culture whatever the format provider, so it goes in as a number.
			var output = undefinedOutputFlags == 0 ? config.Output.ToString() : Invariant($"{(int)config.Output}");
			warnings.Add($"Tracking is on but nothing is written anywhere: {nameof(config.Output)} is {output}.");
		}
		else if (config.Enabled && asksForTelemetry && !writesTelemetry)
			warnings.Add(
				$"OpenTelemetry output is on, but with {nameof(config.EnableOtelMetrics)} off "
					+ $"and {nameof(config.OpenTelemetrySpans)} None it records nothing."
			);
		if (config.Enabled && config.DetectAvoidableRenders && !config.EnableStateTracking)
			warnings.Add(
				$"{nameof(config.EnableStateTracking)} is off, so fields aren't compared: a render is \"can't tell\" whenever "
					+ "the component has a field that could have changed, unless a parameter changed or the render was marked intentional."
			);

		var settingsThatDoNothing = config.SettingsThatDoNothingInUse();
		if (settingsThatDoNothing.Count > 0)
			warnings.Add(
				$"These 3.x settings do nothing in 4.0, and are removed in 5.0: {string.Join(", ", settingsThatDoNothing)}. "
					+ $"See {ObsoleteMessages.MigrationGuide}#settings-that-do-nothing"
			);
		var movedSettings = config.MovedSettingsInUse();
		if (movedSettings.Count > 0)
			warnings.Add(
				$"These 3.x settings still work in 4.0, but have replacements and are removed in 5.0: {string.Join(", ", movedSettings)}. "
					+ $"See {ObsoleteMessages.MigrationGuide}#settings-that-moved"
			);

		return new(errors, warnings);
	}
}
