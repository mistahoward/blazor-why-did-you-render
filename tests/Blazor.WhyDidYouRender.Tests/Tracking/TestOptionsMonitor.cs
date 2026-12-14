using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Stands in for .NET's options: settings tests can push new values through, as a configuration reload would.</summary>
internal sealed class TestOptionsMonitor(WhyDidYouRenderConfig initial)
	: IOptionsFactory<WhyDidYouRenderConfig>,
		IOptionsChangeTokenSource<WhyDidYouRenderConfig>
{
	private WhyDidYouRenderConfig _config = initial;
	private CancellationTokenSource _change = new();

	/// <summary>An options holder that reads its settings from a monitor, with what it logs.</summary>
	public static (WhyDidYouRenderOptionsHolder Holder, FakeLogCollector Logs, TestOptionsMonitor Monitor) CreateHolder(
		WhyDidYouRenderConfig config,
		IHostEnvironment? serverEnvironment = null
	)
	{
		var logs = new FakeLogCollector();
		var monitor = new TestOptionsMonitor(config);
		var loggerFactory = new LoggerFactory([new FakeLoggerProvider(logs)]);
		return (new WhyDidYouRenderOptionsHolder(monitor, [monitor], loggerFactory, serverEnvironment), logs, monitor);
	}

	public string? Name => Options.DefaultName;

	public WhyDidYouRenderConfig Create(string name) => _config;

	public IChangeToken GetChangeToken() => new CancellationChangeToken(_change.Token);

	public void Change(WhyDidYouRenderConfig config)
	{
		_config = config;
		Interlocked.Exchange(ref _change, new()).Cancel();
	}
}
