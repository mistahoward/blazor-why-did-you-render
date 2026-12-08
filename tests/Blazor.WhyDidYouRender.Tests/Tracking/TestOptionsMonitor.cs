using Blazor.WhyDidYouRender.Configuration;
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

	public string? Name => Options.DefaultName;

	public WhyDidYouRenderConfig Create(string name) => _config;

	public IChangeToken GetChangeToken() => new CancellationChangeToken(_change.Token);

	public void Change(WhyDidYouRenderConfig config)
	{
		_config = config;
		Interlocked.Exchange(ref _change, new()).Cancel();
	}
}
