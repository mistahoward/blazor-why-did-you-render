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
/// <remarks>
/// With <see cref="ExternalAppVariable"/> set, the tests drive an app that's already running instead, such as a
/// published build with its WebAssembly client trimmed the way apps ship it. Its server log can't be read then,
/// so <see cref="CanReadServerLogs"/> is false and the log checks are left to whoever started the app.
/// </remarks>
public sealed class E2EAppFixture : IAsyncLifetime
{
	/// <summary>The address of an already running E2E app to test, such as <c>http://127.0.0.1:5280</c>.</summary>
	public const string ExternalAppVariable = "E2E_APP_URL";

	private AppFactory? _factory;

	public Uri BaseAddress { get; private set; } = default!;

	/// <summary>Whether the app runs in this process, so <see cref="ServerLogs"/> sees its log.</summary>
	public bool CanReadServerLogs => _factory is not null;

	/// <summary>The app's log. Always empty when <see cref="CanReadServerLogs"/> is false.</summary>
	public FakeLogCollector ServerLogs { get; private set; } = new();

	public IBrowser Browser { get; private set; } = default!;

	private IPlaywright? _playwright;

	public async ValueTask InitializeAsync()
	{
		InstallChromium();

		var externalApp = Environment.GetEnvironmentVariable(ExternalAppVariable);
		if (string.IsNullOrEmpty(externalApp))
		{
			_factory = new AppFactory();
			_factory.UseKestrel(port: 0);
			_factory.StartServer();
			BaseAddress = GetListeningAddress(_factory.Services);
			ServerLogs = _factory.Services.GetFakeLogCollector();
		}
		else
		{
			BaseAddress = new Uri(externalApp);
		}

		_playwright = await Playwright.CreateAsync();
		Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
	}

	public async ValueTask DisposeAsync()
	{
		if (Browser is not null)
			await Browser.DisposeAsync();
		_playwright?.Dispose();
		if (_factory is not null)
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
