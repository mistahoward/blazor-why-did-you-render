using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A logger factory that can't create a logger, as when one of its providers throws from <c>CreateLogger</c>.</summary>
internal sealed class BrokenLoggerFactory : ILoggerFactory
{
	public ILogger CreateLogger(string categoryName) => throw new IOException("log file locked");

	public void AddProvider(ILoggerProvider provider) { }

	public void Dispose() { }
}
