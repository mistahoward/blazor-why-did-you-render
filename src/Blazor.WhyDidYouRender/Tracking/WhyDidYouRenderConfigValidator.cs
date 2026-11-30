using Blazor.WhyDidYouRender.Configuration;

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
	public static ConfigValidationResult Validate(WhyDidYouRenderConfig config)
	{
		var errors = new List<string>();
		var warnings = new List<string>();

		if (config.MaxTrackedFieldsPerComponent < 0)
			errors.Add($"{nameof(config.MaxTrackedFieldsPerComponent)} can't be negative (it's {config.MaxTrackedFieldsPerComponent}).");
		if (config.MaxParameterChangesToLog < 0)
			errors.Add($"{nameof(config.MaxParameterChangesToLog)} can't be negative (it's {config.MaxParameterChangesToLog}).");

		var isThresholdANumber = double.IsFinite(config.FrequentRerenderThreshold);
		if (!isThresholdANumber || config.FrequentRerenderThreshold < 0)
			errors.Add(
				$"{nameof(config.FrequentRerenderThreshold)} must be zero or more renders per second (it's {config.FrequentRerenderThreshold})."
			);

		var isUndefinedSpanSetting = !Enum.IsDefined(config.OpenTelemetrySpans);
		if (isUndefinedSpanSetting)
			errors.Add($"{nameof(config.OpenTelemetrySpans)} has no setting {(int)config.OpenTelemetrySpans}.");

		if (config.Enabled && config.Output == TrackingOutput.None)
			warnings.Add($"Tracking is on but {nameof(config.Output)} is None, so nothing is written anywhere.");
		if (config.Enabled && config.DetectUnnecessaryRerenders && !config.EnableStateTracking)
			warnings.Add(
				$"{nameof(config.EnableStateTracking)} is off, so renders a component asks for itself (events, StateHasChanged) are never judged avoidable."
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
