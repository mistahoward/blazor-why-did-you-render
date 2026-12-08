namespace Blazor.WhyDidYouRender.Configuration;

/// <summary>
/// Configuration options for the WhyDidYouRender tracking system.
/// </summary>
// The configuration binder sets the properties in the order they're declared. A renamed setting's old name has to stay
// above its new one, in this file, so that the new one is set last and wins when configuration has both.
public partial class WhyDidYouRenderConfig
{
	/// <summary>
	/// Turns tracking on and off. On Server, a change in configuration takes effect without a restart, and each
	/// component's next render is reported as a first render. Default: <c>true</c>.
	/// </summary>
	public bool Enabled { get; set; } = true;

	/// <summary>
	/// How much each render says. <see cref="TrackingVerbosity.Minimal"/> is the verdict alone;
	/// <see cref="TrackingVerbosity.Normal"/> adds why, what asked for it and how long it took;
	/// <see cref="TrackingVerbosity.Verbose"/> also lists the changes in each log line. Default: <c>Normal</c>.
	/// </summary>
	public TrackingVerbosity Verbosity { get; set; } = TrackingVerbosity.Normal;

	/// <summary>
	/// Where renders are reported. The default, <see cref="TrackingOutput.Both"/>, is <c>ILogger</c> and the user's
	/// browser console. In WebAssembly, <c>ILogger</c> already writes to the browser console, so each render shows
	/// there once. A server outside the Development environment leaves the browser console out unless
	/// <see cref="AllowBrowserConsoleOutsideDevelopment"/> is set.
	/// </summary>
	public TrackingOutput Output { get; set; } = TrackingOutput.Both;

	/// <summary>
	/// Lets a server outside the Development environment write to the browser console. It's off because on Server
	/// the values in the browser console (fields and parameters, before and after) are server memory, and every user
	/// of the app could read them in their browser's dev tools. With it off there, <see cref="Output"/>'s browser
	/// console part is ignored; <c>ILogger</c> and OpenTelemetry are unaffected, and so are WebAssembly and MAUI
	/// Hybrid, where the browser console is the user's own. Default: <c>false</c>.
	/// </summary>
	public bool AllowBrowserConsoleOutsideDevelopment { get; set; }

	/// <summary>
	/// Compares the parameters a component receives with the ones it had, and watches them between renders for values
	/// the component sets itself. With it off, a render is "can't tell" whenever the parent asked for it, or the component
	/// has a parameter that counts as unseen, unless a field changed or the render was marked intentional. A handler,
	/// <c>RenderFragment</c> or expression only counts when it was replaced since the last render. Parameters marked
	/// <c>[IgnoreState]</c> don't count. Default: <c>true</c>.
	/// </summary>
	public bool TrackParameterChanges { get; set; } = true;

	/// <summary>Times each render's <c>BuildRenderTree</c>. With it off, renders have no time. Default: <c>true</c>.</summary>
	public bool TrackPerformance { get; set; } = true;

	/// <summary>
	/// Component class names to track, with <c>*</c> wildcards, case-insensitive: <c>"Counter"</c>, <c>"*Grid*"</c>.
	/// When it's set, nothing else is tracked. Default: none.
	/// </summary>
	public List<string>? IncludeComponents { get; set; }

	/// <summary>Component class names never tracked, with <c>*</c> wildcards: <c>"*Layout"</c>. Exclusions win. Default: none.</summary>
	public List<string>? ExcludeComponents { get; set; }

	/// <summary>
	/// Full type names to track, namespace included, with <c>*</c> wildcards: <c>"MyApp.Orders.*"</c>. When it's set,
	/// nothing else is tracked. Default: none.
	/// </summary>
	public List<string>? IncludeNamespaces { get; set; }

	/// <summary>Full type names never tracked, with <c>*</c> wildcards. Exclusions win. Default: none.</summary>
	public List<string>? ExcludeNamespaces { get; set; }

	/// <summary>Still works in 4.0: the 3.x name of <see cref="MaxChangesListed"/>, which wins when configuration has both.</summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public int MaxParameterChangesToLog
	{
		get => MaxChangesListed;
		set => MaxChangesListed = SetByOldName(value, MaxChangesListed, nameof(MaxChangesListed));
	}

	/// <summary>
	/// How many changes, parameters and fields together, each render lists. The rest are counted, and <c>0</c> lists
	/// none and only counts them. Default: <c>10</c>.
	/// </summary>
	public int MaxChangesListed { get; set; } = 10;

	/// <summary>Still works in 4.0: the 3.x name of <see cref="DetectAvoidableRenders"/>, which wins when configuration has both.</summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool DetectUnnecessaryRerenders
	{
		get => DetectAvoidableRenders;
		set => DetectAvoidableRenders = SetByOldName(value, DetectAvoidableRenders, nameof(DetectAvoidableRenders));
	}

	/// <summary>
	/// Calls renders avoidable. With it off, every render that isn't a first render or necessary is "can't tell". Default:
	/// <c>true</c>.
	/// </summary>
	public bool DetectAvoidableRenders { get; set; } = true;

	/// <summary>
	/// Renders per second, per component, above which a render is flagged as frequent and logged as a warning.
	/// <c>0</c> turns the flag off. Default: <c>5</c>.
	/// </summary>
	public double FrequentRerenderThreshold { get; set; } = 5.0;

	/// <summary>
	/// Compares the component's fields between renders. With it off, no render is called avoidable while the component
	/// has a field that could have changed. Default: <c>true</c>.
	/// </summary>
	public bool EnableStateTracking { get; set; } = true;

	/// <summary>Still works in 4.0: the 3.x name of <see cref="AutoTrackFields"/>, which wins when configuration has both.</summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool AutoTrackSimpleTypes
	{
		get => AutoTrackFields;
		set => AutoTrackFields = SetByOldName(value, AutoTrackFields, nameof(AutoTrackFields));
	}

	/// <summary>
	/// Compares every field and auto-property that isn't <c>readonly</c>, without <c>[TrackState]</c>: simple values
	/// and structs, tuples included, by value, and other objects by reference. With it off, only <c>[TrackState]</c> members
	/// are compared. Default: <c>true</c>.
	/// </summary>
	public bool AutoTrackFields { get; set; } = true;

	/// <summary>
	/// The most fields compared per component, <c>[TrackState]</c> members first. Fields past the limit aren't compared,
	/// so a component that has any gets "can't tell" instead of avoidable. Default: <c>50</c>.
	/// </summary>
	public int MaxTrackedFieldsPerComponent { get; set; } = 50;

	/// <summary>
	/// Compares fields declared in the component's base classes too, up to <c>TrackedComponentBase</c> or
	/// <c>ComponentBase</c>. With it off, only the ones marked <c>[TrackState]</c> are compared. The others can still
	/// change, so a component that has any gets "can't tell" instead of avoidable. Default: <c>true</c>.
	/// </summary>
	public bool TrackInheritedFields { get; set; } = true;

	/// <summary>
	/// Component names, or full type names, whose fields are never compared, with <c>*</c> wildcards. Their parameters
	/// still are. Default: none.
	/// </summary>
	public List<string>? ExcludeFromStateTracking { get; set; }

	/// <summary>
	/// Component names, or full type names, whose fields are compared, with <c>*</c> wildcards. When it's set, other
	/// components' fields aren't. Default: none.
	/// </summary>
	public List<string>? IncludeInStateTracking { get; set; }

	/// <summary>
	/// Still works in 4.0, through <see cref="OpenTelemetrySpans"/>: <c>true</c> turns on <see cref="TelemetrySpans.All"/>
	/// unless some spans are on already, and <c>false</c> turns spans off. It reads as whether any are on. In code the last
	/// assignment wins. When configuration has both, <see cref="OpenTelemetrySpans"/> wins. Defaults to <c>false</c>, because
	/// spans are opt-in in 4.0.
	/// </summary>
	[Obsolete(ObsoleteMessages.SettingMoved, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
	public bool EnableOtelTraces
	{
		get => OpenTelemetrySpans != TelemetrySpans.None;
		set
		{
			// The binder writes this back when it has no key, and that mustn't turn Avoidable into All.
			var changesNothing = value == EnableOtelTraces;
			if (changesNothing)
				return;
			var spans = value ? TelemetrySpans.All : TelemetrySpans.None;
			OpenTelemetrySpans = SetByOldName(spans, OpenTelemetrySpans, nameof(OpenTelemetrySpans));
		}
	}

	/// <summary>
	/// Which renders get an OpenTelemetry span when OpenTelemetry output is on. Each span is its own trace,
	/// linked to whatever was running when the render happened, so a long-lived circuit doesn't collect
	/// thousands of child spans. Default: <see cref="TelemetrySpans.None"/>.
	/// </summary>
	public TelemetrySpans OpenTelemetrySpans { get; set; } = TelemetrySpans.None;

	/// <summary>
	/// Records the render metrics when <see cref="Output"/> includes <see cref="TrackingOutput.OpenTelemetry"/>. Turn it
	/// off to get spans only. Default: <c>true</c>.
	/// </summary>
	public bool EnableOtelMetrics { get; set; } = true;
}
