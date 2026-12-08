using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class RenderTrackingSessionTests
{
	[Fact]
	public void A_failing_output_is_turned_off_and_reported_once_while_the_others_keep_working()
	{
		var failing = new RecordingSink("failing") { Throws = true };
		var working = new RecordingSink("working");
		var (session, logs) = CreateSession(failing, working);

		session.Publish(Renders.Create());
		session.Publish(Renders.Create());

		Assert.Equal(1, failing.Calls);
		Assert.Equal(2, working.Calls);
		var report = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
		Assert.Contains("failing output failed", report.Message);
	}

	[Fact]
	public void A_value_that_cannot_be_formatted_does_not_turn_the_logger_output_off()
	{
		var (loggerFactory, renderLogs) = CollectedLogs.Create();
		var (session, logs) = CreateSession(new LoggerSink(loggerFactory));

		session.Publish(Renders.Create(stateChanges: [new("_amount", null, new ThrowingFormattable())]));
		session.Publish(Renders.Create(stateChanges: [new("_count", 0, 1)]));

		Assert.Equal(
			[" — _amount changed", " — _count changed"],
			renderLogs.GetSnapshot().Select(r => r.GetStructuredStateValue("Details"))
		);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Id.Id == 1101);
	}

	[Theory]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Minimal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Normal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Verbose, LogLevel.Information, 1)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Verbose, LogLevel.Warning, 0)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Minimal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Normal, LogLevel.Information, 1)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Verbose, LogLevel.Information, 2)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Verbose, LogLevel.Warning, 1)]
	public async Task A_values_own_ToString_runs_once_for_each_output_that_shows_the_value(
		TrackingOutput output,
		TrackingVerbosity verbosity,
		LogLevel minimumLevel,
		int expectedCalls
	)
	{
		var services = new ServiceCollection();
		services.AddLogging(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(new FakeLoggerProvider()));
		services.AddWhyDidYouRender(config =>
		{
			config.Output = output;
			config.Verbosity = verbosity;
			config.MaxChangesListed = 1;
		});
		await using var provider = services.BuildServiceProvider();
		await using var scope = provider.CreateAsyncScope();
		var listed = new CountingFormattable();
		var pastTheLimit = new CountingFormattable();

		scope
			.ServiceProvider.GetRequiredService<RenderTrackingSession>()
			.Publish(Renders.Create(stateChanges: [new("_listed", null, listed), new("_pastTheLimit", null, pastTheLimit)]));

		Assert.Equal((expectedCalls, 0), (listed.Calls, pastTheLimit.Calls));
	}

	private sealed class CountingFormattable : IFormattable
	{
		public int Calls { get; private set; }

		public string ToString(string? format, IFormatProvider? formatProvider) => $"call {++Calls}";
	}

	[Fact]
	public void Outputs_the_options_turn_off_are_skipped()
	{
		var off = new RecordingSink("off") { Enabled = false };
		var (session, _) = CreateSession(off);

		session.Publish(Renders.Create());

		Assert.Equal(0, off.Calls);
	}

	[Fact]
	public void A_disposed_session_drops_events()
	{
		var sink = new RecordingSink("sink");
		var (session, _) = CreateSession(sink);

		session.Dispose();
		session.Publish(Renders.Create());
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(0, sink.Calls);
	}

	[Fact]
	public void A_warning_reaches_every_output_and_a_failing_one_is_turned_off()
	{
		var failing = new RecordingSink("failing") { Throws = true };
		var working = new RecordingSink("working");
		var (session, logs) = CreateSession(failing, working);

		session.PublishWarning(Warnings.OffRendererThread());
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(1, failing.Calls);
		Assert.Equal(2, working.Calls);
		Assert.Single(logs.GetSnapshot(), r => r.Message.Contains("failing output failed"));
	}

	[Fact]
	public void A_tracking_failure_is_logged_with_the_component_name()
	{
		var (session, logs) = CreateSession();

		session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"));

		var record = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1100);
		Assert.Equal(LogLevel.Warning, record.Level);
		Assert.Contains("List<Int32>", record.Message);
		Assert.IsType<InvalidOperationException>(record.Exception);
	}

	[Fact]
	public void Starting_a_session_logs_its_id_at_debug_level()
	{
		var (session, logs) = CreateSession();

		var started = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1000);
		Assert.Equal(LogLevel.Debug, started.Level);
		Assert.Contains(session.Id, started.Message);
	}

	[Fact]
	public void Creating_a_session_survives_a_logger_that_throws()
	{
		var session = CreateSession(LoggerFactoryThrowingFrom(LogLevel.Debug));

		Assert.NotEmpty(session.Id);
	}

	[Fact]
	public void When_the_logger_throws_the_other_outputs_still_get_every_event()
	{
		var loggerFactory = LoggerFactoryThrowingFrom(LogLevel.Warning);
		var working = new RecordingSink("working");
		var session = CreateSession(loggerFactory, new LoggerSink(loggerFactory), working);

		session.Publish(Renders.Create(isFrequent: true));
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(2, working.Calls);
	}

	[Fact]
	public void Reporting_a_tracking_failure_survives_a_logger_that_throws()
	{
		var session = CreateSession(LoggerFactoryThrowingFrom(LogLevel.Warning));

		var thrown = Record.Exception(() =>
			session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"))
		);

		Assert.Null(thrown);
	}

	[Fact]
	public void A_session_whose_logger_cannot_be_created_works_without_one()
	{
		var working = new RecordingSink("working");
		var services = new ServiceCollection()
			.AddSingleton<IRenderEventSink>(new RecordingSink("failing") { Throws = true })
			.AddSingleton<IRenderEventSink>(working)
			.BuildServiceProvider();
		var holder = new WhyDidYouRenderOptionsHolder(
			new TestOptionsMonitor(new WhyDidYouRenderConfig()),
			[],
			CollectedLogs.Create().Factory
		);
		var session = new RenderTrackingSession(holder, services, new BrokenLoggerFactory());

		session.Publish(Renders.Create());
		session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"));

		Assert.Equal(1, working.Calls);
	}

	[Fact]
	public void A_renders_log_that_cannot_be_created_turns_off_only_the_logger_output()
	{
		var rendersLog = new FailingRendersLogProvider { Fails = true };
		var working = new RecordingSink("working");
		var (provider, logs) = CreateApp(rendersLog, working);
		using var _ = provider;
		using var scope = provider.CreateScope();
		var session = scope.ServiceProvider.GetRequiredService<RenderTrackingSession>();

		var thrown = Record.Exception(() =>
		{
			session.Publish(Renders.Create());
			session.PublishWarning(Warnings.OffRendererThread());
			session.Publish(Renders.Create());
		});

		Assert.Null(thrown);
		Assert.Equal(3, working.Calls);
		Assert.Equal(1, rendersLog.Attempts);
		var report = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
		Assert.Contains("logger output failed", report.Message);
		Assert.IsType<IOException>(report.Exception);
	}

	[Fact]
	public void A_later_session_logs_once_the_renders_log_can_be_created()
	{
		var rendersLog = new FailingRendersLogProvider { Fails = true };
		var working = new RecordingSink("working");
		var (provider, logs) = CreateApp(rendersLog, working);
		using var _ = provider;
		using var firstScope = provider.CreateScope();
		using var laterScope = provider.CreateScope();
		var first = firstScope.ServiceProvider.GetRequiredService<RenderTrackingSession>();
		var later = laterScope.ServiceProvider.GetRequiredService<RenderTrackingSession>();

		first.Publish(Renders.Create());
		rendersLog.Fails = false;
		later.Publish(Renders.Create());
		later.Publish(Renders.Create());
		first.Publish(Renders.Create());

		var renders = logs.GetSnapshot().Where(r => r.Category == LogCategories.Renders).ToArray();
		Assert.Equal([later.Id, later.Id], renders.Select(r => r.GetStructuredStateValue("SessionId")));
		Assert.Equal(4, working.Calls);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
	}

	[Fact]
	public void Reporting_a_tracking_failure_survives_a_component_type_that_cannot_be_read()
	{
		var (session, _) = CreateSession();

		var thrown = Record.Exception(() =>
			session.ReportFailure(TrackingFailure.State, new UnreadableType(), new InvalidOperationException("boom"))
		);

		Assert.Null(thrown);
	}

	/// <summary>Logs from this level up throw.</summary>
	internal static ILoggerFactory LoggerFactoryThrowingFrom(LogLevel level) =>
		LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new ThrowingLoggerProvider(level)));

	private sealed class ThrowingLoggerProvider(LogLevel level) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= level;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter
		) => throw new IOException("log file locked");

		public void Dispose() { }
	}

	/// <summary>The library registered as an app does it, with the logger output on and one more output after it.</summary>
	private static (ServiceProvider Provider, FakeLogCollector Logs) CreateApp(ILoggerProvider loggerProvider, IRenderEventSink sink)
	{
		var logs = new FakeLogCollector();
		var services = new ServiceCollection();
		services.AddLogging(builder =>
			builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(logs)).AddProvider(loggerProvider)
		);
		services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		services.AddSingleton(sink);
		return (services.BuildServiceProvider(), logs);
	}

	/// <summary>Throws from <c>CreateLogger</c> for the renders category while <see cref="Fails"/> is set.</summary>
	private sealed class FailingRendersLogProvider : ILoggerProvider
	{
		public bool Fails { get; set; }

		public int Attempts { get; private set; }

		public ILogger CreateLogger(string categoryName)
		{
			if (categoryName != LogCategories.Renders)
				return NullLogger.Instance;

			Attempts++;
			return Fails ? throw new IOException("log file locked") : NullLogger.Instance;
		}

		public void Dispose() { }
	}

	private sealed class UnreadableType() : TypeDelegator(typeof(object))
	{
		public override string Name => throw new TypeLoadException("can't be read");
	}

	private static (RenderTrackingSession Session, FakeLogCollector Logs) CreateSession(params IRenderEventSink[] sinks)
	{
		var (loggerFactory, logs) = CollectedLogs.Create();
		return (CreateSession(loggerFactory, sinks), logs);
	}

	private static RenderTrackingSession CreateSession(ILoggerFactory loggerFactory, params IRenderEventSink[] sinks)
	{
		var services = new ServiceCollection();
		foreach (var sink in sinks)
			services.AddSingleton<IRenderEventSink>(sink);
		var holder = new WhyDidYouRenderOptionsHolder(new TestOptionsMonitor(new WhyDidYouRenderConfig()), [], loggerFactory);
		return new RenderTrackingSession(holder, services.BuildServiceProvider(), loggerFactory);
	}

	private sealed class RecordingSink(string name) : IRenderEventSink
	{
		public int Calls { get; private set; }

		public bool Throws { get; init; }

		public bool Enabled { get; init; } = true;

		public string Name => name;

		public bool IsEnabled(TrackingOptions options) => Enabled;

		public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
		{
			Calls++;
			if (Throws)
				throw new InvalidOperationException("output down");
		}

		public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
		{
			Calls++;
			if (Throws)
				throw new InvalidOperationException("output down");
		}
	}
}
