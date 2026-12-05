namespace Blazor.WhyDidYouRender;

/// <summary>
/// The messages on everything v4 keeps only so v3 code still compiles. Each one points at its section of the
/// migration guide; <c>MigrationGuideTests</c> checks that every section exists.
/// </summary>
internal static class ObsoleteMessages
{
	public const string MigrationGuide = "https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md";

	/// <summary>
	/// The one diagnostic id every shim in both packages warns under, so an app can silence only these warnings. Users
	/// put it in their project files: it can never change once 4.0.0 ships.
	/// </summary>
	public const string DiagnosticId = "WDYR001";

	/// <summary>Where the IDE's link for <see cref="DiagnosticId"/> goes: the guide's section on silencing it.</summary>
	public const string UrlFormat = MigrationGuide + "#wdyr001-silencing-the-3x-warnings";

	public const string InitializeCalls =
		"AddWhyDidYouRender sets everything up in 4.0, so this call does nothing. Remove it. See "
		+ MigrationGuide
		+ "#remove-the-initialize-calls";

	public const string SettingDoesNothing =
		"This setting does nothing in 4.0, and is removed in 5.0. See " + MigrationGuide + "#settings-that-do-nothing";

	public const string SettingMoved =
		"This setting still works in 4.0, but has a replacement, and is removed in 5.0. See " + MigrationGuide + "#settings-that-moved";

	public const string TypeOfRemovedSetting =
		"Only used by 3.x settings that do nothing in 4.0. Removed in 5.0. See " + MigrationGuide + "#settings-that-do-nothing";

	public const string ConfigurationMethods =
		"4.0 checks the settings itself when the app starts, on every hosting model. Removed in 5.0. See "
		+ MigrationGuide
		+ "#validate-and-adaptforenvironment";

	public const string AttributePropertyDoesNothing =
		"This property does nothing in 4.0, and is removed in 5.0. See " + MigrationGuide + "#attribute-properties-that-do-nothing";

	public const string RenderTrackerService =
		"RenderTrackerService is gone in 4.0. Each tracked component has its own ComponentRenderTracker, and renders are "
		+ "reported through ILogger, OpenTelemetry and the browser console. See "
		+ MigrationGuide
		+ "#rendertrackerservice-is-gone";
}
