using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A logger factory for the code under test, and the collector that gets everything logged through it.</summary>
internal static class CollectedLogs
{
	public static (ILoggerFactory Factory, FakeLogCollector Logs) Create(LogLevel minimumLevel = LogLevel.Trace)
	{
		var logs = new FakeLogCollector();
		var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(new FakeLoggerProvider(logs)));
		return (factory, logs);
	}
}
