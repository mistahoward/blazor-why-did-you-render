using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Playwright;

[assembly: AssemblyFixture(typeof(Blazor.WhyDidYouRender.E2E.E2EAppFixture))]
// One app and one browser for the whole run; tests take turns so their server logs and circuits don't mix.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// Hosts the E2E test app on real Kestrel inside the test process, so the tests can read its logs,
/// and launches one headless Chromium for every test to share.
/// </summary>
public sealed class E2EAppFixture : IAsyncLifetime
{
	private readonly AppFactory _factory = new();

	public Uri BaseAddress { get; private set; } = default!;

	public FakeLogCollector ServerLogs { get; private set; } = default!;

	public IBrowser Browser { get; private set; } = default!;

	private IPlaywright? _playwright;

	public async ValueTask InitializeAsync()
	{
		InstallChromium();

		_factory.UseKestrel(port: 0);
		_factory.StartServer();
		BaseAddress = GetListeningAddress(_factory.Services);
		ServerLogs = _factory.Services.GetFakeLogCollector();

		_playwright = await Playwright.CreateAsync();
		Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
	}

	public async ValueTask DisposeAsync()
	{
		if (Browser is not null)
			await Browser.DisposeAsync();
		_playwright?.Dispose();
		await _factory.DisposeAsync();
	}

	/// <summary>
	/// Installs the Chromium build this Playwright version expects. A no-op once it's there, so the
	/// tests run with nothing but `dotnet test`. CI installs it (with Linux dependencies) before the run.
	/// </summary>
	private static void InstallChromium()
	{
		var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
		if (exitCode != 0)
			throw new InvalidOperationException($"Installing Chromium for Playwright failed with exit code {exitCode}.");
	}

	private static Uri GetListeningAddress(IServiceProvider services)
	{
		var addresses = services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
		var address = addresses.FirstOrDefault(a => a.StartsWith("http://", StringComparison.Ordinal));
		return address is null
			? throw new InvalidOperationException($"Kestrel isn't listening on HTTP. Addresses: {string.Join(", ", addresses)}")
			: new Uri(address);
	}

	private sealed class AppFactory : WebApplicationFactory<Program>
	{
		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			builder.UseEnvironment("Development");
			builder.ConfigureLogging(logging => logging.AddFakeLogging());
		}
	}
}
