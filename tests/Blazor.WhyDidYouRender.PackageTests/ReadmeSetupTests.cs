using System.Text.RegularExpressions;
using static Blazor.WhyDidYouRender.PackageTests.PackedLibraries;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>
/// Sets up new Blazor Web Apps the way the docs say, against the packages as they're packed, then builds and runs them.
/// The code is the docs' own code blocks, so a step they leave out (a missing <c>@using</c>, say) fails here before
/// anyone copies it. The setup goes where a reader puts it; every other block only has to compile, in a file of its own.
/// </summary>
public partial class ReadmeSetupTests(PackedLibraries packages) : IClassFixture<PackedLibraries>
{
	private const string ServerBuilder = "WebApplicationBuilder builder";
	private const string ClientBuilder = "Microsoft.AspNetCore.Components.WebAssembly.Hosting.WebAssemblyHostBuilder builder";

	[Theory(Timeout = 600_000)]
	[InlineData("net8.0")]
	[InlineData("net9.0")]
	[InlineData("net10.0")]
	public async Task The_README_and_getting_started_work_in_a_new_app(string framework)
	{
		var readme = new CodeBlocks(packages.Root, "README.md");
		var guide = new CodeBlocks(packages.Root, "docs/getting-started.md");
		var app = await packages.NewAppAsync("ReadmeCheck", framework, "Auto");
		var server = Path.Combine(app, "ReadmeCheck");
		var client = Path.Combine(app, "ReadmeCheck.Client");
		await DotnetAsync(server, "add", "package", Core, "--version", packages.Version);
		await DotnetAsync(client, "add", "package", Core, "--version", packages.Version);

		var registration = readme.Take("Set it up");
		// In Production only the guide's "Only in development" block runs, so nothing is registered there.
		var (usings, register) = SplitUsings(registration);
		var byEnvironment = $"if (builder.Environment.IsProduction())\nOnlyInDevelopment.Use(builder);\nelse\n{{\n{register}\n}}";
		AddRegistration(server, $"{usings}\n{byEnvironment}", "var app = builder.Build();");
		AddRegistration(client, registration, "await builder.Build().RunAsync();");
		TrackComponent(Path.Combine(client, "Pages", "Counter.razor"), readme.Take("Set it up", "razor"));
		var track = guide.Take("Track a component", "razor");
		TrackComponent(Path.Combine(server, "Components", "Pages", "Weather.razor"), track);

		AddSnippet(server, "WebAppServer", ServerBuilder, guide.Take("Blazor Web App"));
		AddSnippet(client, "WebAppClient", ClientBuilder, guide.Take("Blazor Web App"));
		// The reader's own App component.
		AddSnippet(
			client,
			"Standalone",
			"string[] args",
			guide.Take("Standalone WebAssembly"),
			"using App = ReadmeCheck.Client.Pages.Counter;"
		);
		AddSnippet(server, "Settings", ServerBuilder, guide.Take("Settings"));
		AddSnippet(server, "OnlyInDevelopment", ServerBuilder, guide.Take("Only in development"));
		var sessionId = guide.Take("Only in development", "razor");
		await File.WriteAllTextAsync(Path.Combine(server, "Components", "Pages", "SessionId.razor"), $"@page \"/session-id\"\n{sessionId}");
		const string inject = "@inject IServiceProvider Services\n";
		Assert.Contains(inject, sessionId);
		var property = guide.Take("Only in development", "razor");
		await File.WriteAllTextAsync(
			Path.Combine(server, "Components", "Pages", "TrackedSessionId.razor"),
			$"@page \"/tracked-session-id\"\n{track}{sessionId.Replace(inject, "", StringComparison.Ordinal)}{property}"
		);
		await File.WriteAllTextAsync(
			Path.Combine(server, "OrderGrid.cs"),
			guide.Take("Components that already have a base class")
				+ "public class SomeLibraryComponentBase : Microsoft.AspNetCore.Components.ComponentBase;"
		);
		// MAUI needs its workload, so maui.yml builds the sample instead.
		_ = guide.Take("MAUI Hybrid");
		// The Aspire README's own setup, which the other test builds and runs.
		var aspireSetup = new CodeBlocks(packages.Root, $"src/{Aspire}/README.md").Take("Set it up");
		Assert.Equal(aspireSetup, guide.Take("OpenTelemetry and the Aspire dashboard"));
		readme.AssertAllTaken();
		guide.AssertAllTaken();

		await using var running = await BuildAndRunAsync(server, "ReadmeCheck", framework);
		await running.AssertServesAsync("/counter");
		await running.WaitForLogAsync(RenderOf("Counter"));
		await running.AssertServesAsync("/weather");
		await running.WaitForLogAsync(RenderOf("Weather"));
		Assert.Matches("<p>WhyDidYouRender session [0-9a-f]{8}</p>", await running.AssertServesAsync("/session-id"));
		Assert.Matches("<p>WhyDidYouRender session [0-9a-f]{8}</p>", await running.AssertServesAsync("/tracked-session-id"));
		await running.WaitForLogAsync(RenderOf("TrackedSessionId"));
		await running.AssertServesAsync($"/_content/{Core}/whydidyourender.js");

		await using var unregistered = Run(server, "ReadmeCheck", framework, "Production");
		Assert.DoesNotContain("WhyDidYouRender session", await unregistered.AssertServesAsync("/session-id"));
	}

	[Theory(Timeout = 600_000)]
	[InlineData("net8.0")]
	[InlineData("net9.0")]
	[InlineData("net10.0")]
	public async Task The_Aspire_README_works_in_a_new_app(string framework)
	{
		var readme = new CodeBlocks(packages.Root, $"src/{Aspire}/README.md");
		var app = await packages.NewAppAsync("AspireCheck", framework, "Server");
		await DotnetAsync(app, "add", "package", Aspire, "--version", packages.Version);
		// What the README's AddOtlpExporter and Sdk come from, at the OpenTelemetry version the package itself asks for.
		await DotnetAsync(app, "add", "package", "OpenTelemetry.Exporter.OpenTelemetryProtocol", "--version", "1.15.3");

		AddRegistration(app, readme.Take("Set it up"), "var app = builder.Build();");
		AddSnippet(app, "Configured", ServerBuilder, readme.Take("Set it up"));
		AddSnippet(app, "OwnProvider", ServerBuilder, readme.Take("Your own OpenTelemetry setup"));
		readme.AssertAllTaken();
		var track = new CodeBlocks(packages.Root, "README.md").Take("Set it up", "razor");
		TrackComponent(Path.Combine(app, "Components", "Pages", "Weather.razor"), track);

		await using var running = await BuildAndRunAsync(app, "AspireCheck", framework);
		await running.AssertServesAsync("/weather");
		await running.WaitForLogAsync(RenderOf("Weather"));
	}

	/// <summary>An app of its own, because <c>AddWhyDidYouRenderTelemetry</c> in the other one turns the output on anyway.</summary>
	[Theory(Timeout = 600_000)]
	[InlineData("net8.0")]
	[InlineData("net9.0")]
	[InlineData("net10.0")]
	public async Task The_Aspire_READMEs_own_OpenTelemetry_setup_records_renders(string framework)
	{
		var setup = new CodeBlocks(packages.Root, $"src/{Aspire}/README.md").Take("Your own OpenTelemetry setup");
		Assert.Contains(".AddOtlpExporter()", setup);
		var app = await packages.NewAppAsync("OwnProviderCheck", framework, "Server");
		await DotnetAsync(app, "add", "package", Aspire, "--version", packages.Version);
		await DotnetAsync(app, "add", "package", "OpenTelemetry.Exporter.Console", "--version", "1.15.3");

		// The console in place of an OTLP backend, so the app's own output shows what was recorded.
		var toConsole = setup.Replace(".AddOtlpExporter()", ".AddConsoleExporter()", StringComparison.Ordinal);
		AddRegistration(app, toConsole, "var app = builder.Build();");
		var track = new CodeBlocks(packages.Root, "README.md").Take("Set it up", "razor");
		TrackComponent(Path.Combine(app, "Components", "Pages", "Weather.razor"), track);

		await using var running = await BuildAndRunAsync(app, "OwnProviderCheck", framework);
		await running.AssertServesAsync("/weather");
		await running.WaitForLogAsync(RenderOf("Weather"));
		await running.WaitForLogAsync(@"blazor\.whydidyourender\.renders\b[\s\S]*whydidyourender\.component: Weather\b");
	}

	private static async Task<RunningApp> BuildAndRunAsync(string project, string name, string framework)
	{
		await DotnetAsync(project, "build");
		return Run(project, name, framework);
	}

	private static RunningApp Run(string project, string name, string framework, string environment = "Development") =>
		new(project, Path.Combine(project, "bin", "Debug", framework, $"{name}.dll"), environment);

	private static string RenderOf(string component) => $@"Blazor\.WhyDidYouRender\.Renders\[\d+\]\s+.*\b{component}\b";

	/// <summary>Adds the block's <c>using</c>s at the top of Program.cs and its statements before <paramref name="anchor"/>.</summary>
	private static void AddRegistration(string project, string block, string anchor)
	{
		var program = Path.Combine(project, "Program.cs");
		var code = File.ReadAllText(program);
		Assert.True(
			code.Contains(anchor, StringComparison.Ordinal),
			$"The template's {program} has no `{anchor}` to add the registration before."
		);
		var (usings, statements) = SplitUsings(block);
		File.WriteAllText(program, $"{usings}\n{code.Replace(anchor, $"{statements}\n{anchor}", StringComparison.Ordinal)}");
	}

	/// <summary>Puts the block in a method in a file of its own, so it can't lean on another block's <c>using</c>s.</summary>
	private static void AddSnippet(string project, string name, string parameter, string block, string readerHas = "")
	{
		var (usings, statements) = SplitUsings(block);
		var method = $"internal static class {name}\n{{\npublic static void Use({parameter})\n{{\n{statements}\n}}\n}}\n";
		File.WriteAllText(Path.Combine(project, $"{name}.cs"), $"{usings}\n{readerHas}\n{method}");
	}

	private static (string Usings, string Statements) SplitUsings(string block) =>
		(string.Join('\n', UsingDirective().Matches(block)), UsingDirective().Replace(block, ""));

	/// <summary>Puts the code block under the component's <c>@page</c> directive.</summary>
	private static void TrackComponent(string component, string block)
	{
		var lines = File.ReadAllLines(component).ToList();
		var page = lines.FindIndex(line => line.StartsWith("@page", StringComparison.Ordinal));
		Assert.True(page >= 0, $"The template's {component} has no @page directive.");
		lines.InsertRange(page + 1, block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		File.WriteAllLines(component, lines);
	}

	// Not `using var`, which is a statement.
	[GeneratedRegex(@"^using [\w.]+;$", RegexOptions.Multiline)]
	private static partial Regex UsingDirective();
}
