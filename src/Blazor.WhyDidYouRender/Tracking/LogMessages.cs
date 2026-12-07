using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>The two <c>ILogger</c> categories the library writes to, so apps can set their levels separately.</summary>
internal static class LogCategories
{
	/// <summary>One entry per tracked render: Information, or Warning for avoidable and frequent renders.</summary>
	public const string Renders = "Blazor.WhyDidYouRender.Renders";

	/// <summary>The library's own problems: configuration, tracking failures, an output that stopped working.</summary>
	public const string Library = "Blazor.WhyDidYouRender";
}

/// <summary>
/// The library's own log, for code that mustn't fail because an app's logging provider throws. The log is where problems
/// are reported, so there's nowhere left to report that one, and it's swallowed.
/// </summary>
internal sealed class NonThrowingLogger : ILogger
{
	private readonly ILogger _inner;

	private NonThrowingLogger(ILogger inner) => _inner = inner;

	/// <summary>A logger for <see cref="LogCategories.Library"/>, or one that writes nothing if it can't be created.</summary>
	public static ILogger Create(ILoggerFactory loggerFactory)
	{
		try
		{
			return new NonThrowingLogger(loggerFactory.CreateLogger(LogCategories.Library));
		}
		catch (Exception)
		{
			return NullLogger.Instance;
		}
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel)
	{
		try
		{
			return _inner.IsEnabled(logLevel);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public void Log<TState>(
		LogLevel logLevel,
		EventId eventId,
		TState state,
		Exception? exception,
		Func<TState, Exception?, string> formatter
	)
	{
		try
		{
			_inner.Log(logLevel, eventId, state, exception, formatter);
		}
		catch (Exception)
		{
			// Nowhere to report it: see the summary.
		}
	}
}

/// <summary>
/// Every message the library logs, source-generated so arguments are only formatted when the level is on.
/// Event ids are stable: 1xxx for the library itself, 2xxx for renders.
/// </summary>
internal static partial class LogMessages
{
	[LoggerMessage(EventId = 1000, Level = LogLevel.Debug, Message = "WhyDidYouRender session {SessionId} started.")]
	public static partial void SessionStarted(ILogger logger, string sessionId);

	[LoggerMessage(
		EventId = 1100,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender hit a failure ({Failure}) while tracking an instance of {Component}. {Outcome}"
	)]
	public static partial void TrackingFailed(
		ILogger logger,
		string component,
		TrackingFailure failure,
		string outcome,
		Exception exception
	);

	/// <summary>What a failure meant for the instance it happened in. It has to match what <see cref="ComponentRenderTracker"/> does.</summary>
	public static string OutcomeOf(TrackingFailure failure) =>
		failure switch
		{
			TrackingFailure.State or TrackingFailure.EventHandlerName or TrackingFailure.PublishWarning =>
				"That instance is still tracked.",
			TrackingFailure.Setup
			or TrackingFailure.Parameters
			or TrackingFailure.Render
			or TrackingFailure.Event
			or TrackingFailure.Publish => "That instance is no longer tracked.",
			_ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Decide what the log says about this kind."),
		};

	[LoggerMessage(
		EventId = 1101,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender's {Output} output failed and is off for session {SessionId}. Other outputs keep working."
	)]
	public static partial void OutputFailed(ILogger logger, string output, string sessionId, Exception exception);

	[LoggerMessage(
		EventId = 1102,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender couldn't load its browser console script from {Path}, so browser console output is off for session {SessionId}. Check that static web assets are served (MapStaticAssets or UseStaticFiles), the app's base path, and any content security policy."
	)]
	public static partial void BrowserScriptFailed(ILogger logger, string path, string sessionId, Exception exception);

	[LoggerMessage(
		EventId = 1103,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender's browser console output failed and is off for session {SessionId}."
	)]
	public static partial void BrowserConsoleFailed(ILogger logger, string sessionId, Exception exception);

	[LoggerMessage(
		EventId = 1104,
		Level = LogLevel.Debug,
		Message = "WhyDidYouRender paused browser console output for session {SessionId}: the browser can't be reached right now. It resumes with the next render and reports what was dropped."
	)]
	public static partial void BrowserConsolePaused(ILogger logger, string sessionId, Exception exception);

	[LoggerMessage(
		EventId = 1105,
		Level = LogLevel.Debug,
		Message = "WhyDidYouRender has no browser console output for session {SessionId}: {Reason}."
	)]
	public static partial void BrowserConsoleUnavailable(ILogger logger, string sessionId, string reason);

	[LoggerMessage(
		EventId = 1106,
		Level = LogLevel.Information,
		Message = "WhyDidYouRender's browser console output is off because this server's environment is {Environment}, not Development: on Server, the browser console would show server memory to every user. ILogger and OpenTelemetry output are unaffected. To turn it on, set AllowBrowserConsoleOutsideDevelopment to true."
	)]
	public static partial void BrowserConsoleHeldBack(ILogger logger, string environment);

	[LoggerMessage(
		EventId = 1107,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender's tracking is off, because this app is compiled with Native AOT and the library can't see components' fields there. Components render as usual. To track them, run the app without Native AOT, with dotnet run for example."
	)]
	public static partial void FieldsHidden(ILogger logger);

	[LoggerMessage(
		EventId = 1200,
		Level = LogLevel.Error,
		Message = "WhyDidYouRender's configuration is invalid, so tracking is off: {Errors}"
	)]
	public static partial void ConfigurationInvalidAtStartup(ILogger logger, string errors);

	[LoggerMessage(
		EventId = 1201,
		Level = LogLevel.Warning,
		Message = "WhyDidYouRender's reloaded configuration is invalid, so it kept the previous settings: {Errors}"
	)]
	public static partial void ConfigurationInvalidOnReload(ILogger logger, string errors);

	[LoggerMessage(EventId = 1202, Level = LogLevel.Warning, Message = "WhyDidYouRender configuration: {Warning}")]
	public static partial void ConfigurationWarning(ILogger logger, string warning);

	[LoggerMessage(
		EventId = 2100,
		Level = LogLevel.Warning,
		Message = "{Component} " + RenderEventFormatter.OffRendererThreadProblem + ". {Advice} [session {SessionId}]"
	)]
	public static partial void StateHasChangedOffRendererThread(ILogger logger, string component, string advice, string sessionId);

	/// <summary>For a kind of warning that has no event id of its own yet, so it never goes out under another kind's.</summary>
	[LoggerMessage(EventId = 2199, Level = LogLevel.Warning, Message = "{Component} {Problem}. {Advice} [session {SessionId}]")]
	public static partial void OtherWarning(ILogger logger, string component, string problem, string advice, string sessionId);

	[LoggerMessage(
		EventId = 2000,
		Message = "{Component} " + RenderEventFormatter.RenderNumberLabel + "{RenderNumber}: {Verdict}{Details} [session {SessionId}]"
	)]
	public static partial void Render(
		ILogger logger,
		LogLevel level,
		string component,
		int renderNumber,
		string verdict,
		string details,
		string sessionId
	);
}
