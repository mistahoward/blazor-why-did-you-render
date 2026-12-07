using System.ComponentModel;
using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Configuration;

// 3.x settings, kept so 3.x code and configuration files still load. Removed in 5.0.
// Settings that do nothing are listed in a startup warning when they're set (WhyDidYouRenderConfigValidator).
// The renamed settings aren't here: each old name is in WhyDidYouRenderConfig.cs, above its new one.
public partial class WhyDidYouRenderConfig
{
	private readonly HashSet<string> _oldNamesInUse = [];

	/// <summary>Still works in 4.0: <c>true</c> adds <see cref="TrackingOutput.OpenTelemetry"/> to <see cref="Output"/>.</summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool EnableOpenTelemetry { get; set; }

	/// <summary>
	/// Still works in 4.0: <c>true</c> records a span for every render, as
	/// <see cref="OpenTelemetrySpans"/> = <see cref="TelemetrySpans.All"/> does. <see cref="OpenTelemetrySpans"/> wins
	/// when both are set. Defaults to <c>false</c>, because spans are opt-in in 4.0.
	/// </summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool EnableOtelTraces { get; set; }

	/// <summary>Does nothing in 4.0: render logs always go through <c>ILogger</c> when <see cref="Output"/> includes it.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableOtelLogs { get; set; } = true;

	/// <summary>Does nothing in 4.0: every render shows its session id.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool IncludeSessionInfo { get; set; } = true;

	/// <summary>Does nothing in 4.0: every render is reported once, with its verdict.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogOnlyWhenParametersChange { get; set; }

	/// <summary>Does nothing in 4.0: the browser console always colors each render by its verdict.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool HighlightUnnecessaryRerenders { get; set; } = true;

	/// <summary>Does nothing in 4.0: <see cref="Verbosity"/> decides how much each render shows.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogStateChanges { get; set; } = true;

	/// <summary>Does nothing in 4.0: <see cref="Verbosity"/> decides how much each render shows.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool LogDetailedStateChanges { get; set; }

	/// <summary>Does nothing in 4.0: how a field is compared depends on its type and on <c>[TrackState]</c>, not on a depth.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxStateComparisonDepth { get; set; } = 3;

	/// <summary>Does nothing in 4.0: use <c>[TrackState(TrackCollectionContents = true)]</c> on each collection field.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableCollectionContentTracking { get; set; }

	/// <summary>Does nothing in 4.0: each component keeps its own state, which goes when the component does.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int StateSnapshotCleanupIntervalMinutes { get; set; } = 10;

	/// <summary>Does nothing in 4.0: each component keeps its own state, which goes when the component does.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxStateSnapshotAgeMinutes { get; set; } = 30;

	/// <summary>Does nothing in 4.0: there's no limit, because each component keeps its own state.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxTrackedComponents { get; set; } = 1000;

	/// <summary>Does nothing in 4.0: set the level of the <c>Blazor.WhyDidYouRender.Renders</c> log category instead.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public Logging.LogLevel MinimumLogLevel { get; set; } = Logging.LogLevel.Info;

	/// <summary>Does nothing in 4.0: render logs are always structured.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableStructuredLogging { get; set; } = true;

	/// <summary>Does nothing in 4.0: the session id ties a user's renders together.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableCorrelationIds { get; set; } = true;

	/// <summary>Does nothing in 4.0: use <see cref="IncludeComponents"/>.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public HashSet<string>? ComponentWhitelist { get; set; }

	/// <summary>Does nothing in 4.0: no user information is ever collected.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool IncludeUserInfo { get; set; }

	/// <summary>Does nothing in 4.0: no client information is ever collected.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool IncludeClientInfo { get; set; }

	/// <summary>Does nothing in 4.0: no user or client information is ever collected.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableSecurityMode { get; set; }

	/// <summary>Does nothing in 4.0: prerendered renders are logged on the server and never sent to the browser.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool TrackDuringPrerendering { get; set; } = true;

	/// <summary>Does nothing in 4.0: renders are tracked the same way before and after a component becomes interactive.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool TrackDuringHydration { get; set; } = true;

	/// <summary>Does nothing in 4.0: sessions keep no data after they end.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxConcurrentSessions { get; set; } = 1000;

	/// <summary>Does nothing in 4.0: sessions keep no data after they end.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int SessionCleanupIntervalMinutes { get; set; } = 30;

	/// <summary>Does nothing in 4.0: the library's own problems are logged once each, under the <c>Blazor.WhyDidYouRender</c> category.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool EnableErrorTracking { get; set; } = true;

	/// <summary>Does nothing in 4.0: no error history is kept.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int MaxErrorHistorySize { get; set; } = 1000;

	/// <summary>Does nothing in 4.0: no error history is kept.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public int ErrorCleanupIntervalMinutes { get; set; } = 60;

	/// <summary>Does nothing in 4.0: tracking works the same on every hosting model, so there's nothing to detect.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool AutoDetectEnvironment { get; set; } = true;

	/// <summary>Does nothing in 4.0: tracking works the same on every hosting model, so there's nothing to detect.</summary>
	[Obsolete(ObsoleteMessages.SettingDoesNothing, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public BlazorHostingModel? ForceHostingModel { get; set; }

	/// <summary>Returns the errors 4.0 finds in these settings. The hosting model doesn't matter any more.</summary>
	/// <param name="hostingModel">Not used.</param>
	/// <returns>The errors, empty when the settings are valid.</returns>
	[Obsolete(ObsoleteMessages.ConfigurationMethods, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public List<string> Validate(BlazorHostingModel hostingModel) => [.. WhyDidYouRenderConfigValidator.Validate(this).Errors];

	/// <summary>Throws when 4.0 finds errors in these settings. The hosting model doesn't matter any more.</summary>
	/// <param name="hostingModel">Not used.</param>
	/// <exception cref="InvalidOperationException">The settings have errors.</exception>
	[Obsolete(ObsoleteMessages.ConfigurationMethods, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public void ValidateAndThrow(BlazorHostingModel hostingModel)
	{
		var errors = Validate(hostingModel);
		if (errors.Count > 0)
			throw new InvalidOperationException($"WhyDidYouRender configuration is invalid:\n{string.Join("\n", errors)}");
	}

	/// <summary>Does nothing and returns <c>false</c>: 4.0 adapts to WebAssembly by itself.</summary>
	/// <param name="hostingModel">Not used.</param>
	/// <returns><c>false</c>.</returns>
	[Obsolete(ObsoleteMessages.ConfigurationMethods, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool AdaptForEnvironment(BlazorHostingModel hostingModel) => false;

	/// <summary>Returns the main settings by name.</summary>
	/// <returns>The main settings and their values.</returns>
	[Obsolete(ObsoleteMessages.ConfigurationMethods, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public Dictionary<string, object> GetConfigurationSummary() =>
		new()
		{
			[nameof(Enabled)] = Enabled,
			[nameof(Verbosity)] = Verbosity.ToString(),
			[nameof(Output)] = Output.ToString(),
			[nameof(TrackParameterChanges)] = TrackParameterChanges,
			[nameof(TrackPerformance)] = TrackPerformance,
			[nameof(DetectUnnecessaryRerenders)] = DetectUnnecessaryRerenders,
			[nameof(EnableStateTracking)] = EnableStateTracking,
			[nameof(AutoTrackSimpleTypes)] = AutoTrackSimpleTypes,
			[nameof(MaxTrackedFieldsPerComponent)] = MaxTrackedFieldsPerComponent,
			[nameof(TrackInheritedFields)] = TrackInheritedFields,
			[nameof(OpenTelemetrySpans)] = OpenTelemetrySpans.ToString(),
		};

#pragma warning disable WDYR001 // Reads the 3.x settings: the moved ones to forward them, all of them to say which are in use.
	internal bool AsksForOpenTelemetryTheOldWay => EnableOpenTelemetry;

	internal bool AsksForAllSpansTheOldWay => EnableOtelTraces;

	internal bool AsksForLoggerTheOldWay => Output.HasFlag(TrackingOutput.Logger);

	/// <summary>The 3.x settings that still work, but have a replacement, that are in use.</summary>
	internal List<string> MovedSettingsInUse()
	{
		var inUse = new List<string>();
		if (EnableOpenTelemetry)
			inUse.Add(nameof(EnableOpenTelemetry));
		if (EnableOtelTraces)
			inUse.Add(nameof(EnableOtelTraces));
		if (AsksForLoggerTheOldWay)
			inUse.Add($"{nameof(Output)} = {nameof(TrackingOutput.Logger)}");
		inUse.AddRange(_oldNamesInUse);
		return inUse;
	}

	/// <summary>
	/// Records that a renamed setting was set by its old name, for <see cref="MovedSettingsInUse"/>, unless it changes
	/// nothing: the configuration binder also sets every setting that has no key, to the value it already has.
	/// </summary>
	/// <returns><paramref name="value"/>, to set the new name to.</returns>
	private T SetByOldName<T>(T value, T current, string newName, [CallerMemberName] string oldName = "")
	{
		if (!EqualityComparer<T>.Default.Equals(value, current))
			_oldNamesInUse.Add($"{oldName} (now {newName})");
		return value;
	}

	/// <summary>The 3.x settings that do nothing in 4.0 and are set to something other than their default.</summary>
	internal List<string> SettingsThatDoNothingInUse()
	{
		var defaults = new WhyDidYouRenderConfig();
		var inUse = new List<string>();
		AddIfChanged(EnableOtelLogs, defaults.EnableOtelLogs, nameof(EnableOtelLogs));
		AddIfChanged(IncludeSessionInfo, defaults.IncludeSessionInfo, nameof(IncludeSessionInfo));
		AddIfChanged(LogOnlyWhenParametersChange, defaults.LogOnlyWhenParametersChange, nameof(LogOnlyWhenParametersChange));
		AddIfChanged(HighlightUnnecessaryRerenders, defaults.HighlightUnnecessaryRerenders, nameof(HighlightUnnecessaryRerenders));
		AddIfChanged(LogStateChanges, defaults.LogStateChanges, nameof(LogStateChanges));
		AddIfChanged(LogDetailedStateChanges, defaults.LogDetailedStateChanges, nameof(LogDetailedStateChanges));
		AddIfChanged(MaxStateComparisonDepth, defaults.MaxStateComparisonDepth, nameof(MaxStateComparisonDepth));
		AddIfChanged(EnableCollectionContentTracking, defaults.EnableCollectionContentTracking, nameof(EnableCollectionContentTracking));
		AddIfChanged(
			StateSnapshotCleanupIntervalMinutes,
			defaults.StateSnapshotCleanupIntervalMinutes,
			nameof(StateSnapshotCleanupIntervalMinutes)
		);
		AddIfChanged(MaxStateSnapshotAgeMinutes, defaults.MaxStateSnapshotAgeMinutes, nameof(MaxStateSnapshotAgeMinutes));
		AddIfChanged(MaxTrackedComponents, defaults.MaxTrackedComponents, nameof(MaxTrackedComponents));
		AddIfChanged(MinimumLogLevel, defaults.MinimumLogLevel, nameof(MinimumLogLevel));
		AddIfChanged(EnableStructuredLogging, defaults.EnableStructuredLogging, nameof(EnableStructuredLogging));
		AddIfChanged(EnableCorrelationIds, defaults.EnableCorrelationIds, nameof(EnableCorrelationIds));
		AddIfChanged(ComponentWhitelist, defaults.ComponentWhitelist, nameof(ComponentWhitelist));
		AddIfChanged(IncludeUserInfo, defaults.IncludeUserInfo, nameof(IncludeUserInfo));
		AddIfChanged(IncludeClientInfo, defaults.IncludeClientInfo, nameof(IncludeClientInfo));
		AddIfChanged(EnableSecurityMode, defaults.EnableSecurityMode, nameof(EnableSecurityMode));
		AddIfChanged(TrackDuringPrerendering, defaults.TrackDuringPrerendering, nameof(TrackDuringPrerendering));
		AddIfChanged(TrackDuringHydration, defaults.TrackDuringHydration, nameof(TrackDuringHydration));
		AddIfChanged(MaxConcurrentSessions, defaults.MaxConcurrentSessions, nameof(MaxConcurrentSessions));
		AddIfChanged(SessionCleanupIntervalMinutes, defaults.SessionCleanupIntervalMinutes, nameof(SessionCleanupIntervalMinutes));
		AddIfChanged(EnableErrorTracking, defaults.EnableErrorTracking, nameof(EnableErrorTracking));
		AddIfChanged(MaxErrorHistorySize, defaults.MaxErrorHistorySize, nameof(MaxErrorHistorySize));
		AddIfChanged(ErrorCleanupIntervalMinutes, defaults.ErrorCleanupIntervalMinutes, nameof(ErrorCleanupIntervalMinutes));
		AddIfChanged(AutoDetectEnvironment, defaults.AutoDetectEnvironment, nameof(AutoDetectEnvironment));
		AddIfChanged(ForceHostingModel, defaults.ForceHostingModel, nameof(ForceHostingModel));
		return inUse;

		void AddIfChanged<T>(T value, T defaultValue, string name)
		{
			if (!EqualityComparer<T>.Default.Equals(value, defaultValue))
				inUse.Add(name);
		}
	}
#pragma warning restore WDYR001
}
