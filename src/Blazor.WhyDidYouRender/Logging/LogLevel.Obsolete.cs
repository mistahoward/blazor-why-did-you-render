namespace Blazor.WhyDidYouRender.Logging;

/// <summary>
/// 3.x's own log levels. Only used by <see cref="Configuration.WhyDidYouRenderConfig.MinimumLogLevel"/>, which does
/// nothing in 4.0: set the level of the <c>Blazor.WhyDidYouRender.Renders</c> log category instead. Removed in 5.0.
/// </summary>
[Obsolete(ObsoleteMessages.TypeOfRemovedSetting, DiagnosticId = ObsoleteMessages.DiagnosticId, UrlFormat = ObsoleteMessages.UrlFormat)]
public enum LogLevel
{
	/// <summary>Detailed diagnostic messages for troubleshooting.</summary>
	Debug = 0,

	/// <summary>General informational messages about normal operation.</summary>
	Info = 1,

	/// <summary>Potential issues that may require attention.</summary>
	Warning = 2,

	/// <summary>Errors that prevent an operation from completing successfully.</summary>
	Error = 3,

	/// <summary>Disables logging.</summary>
	None = 4,
}
