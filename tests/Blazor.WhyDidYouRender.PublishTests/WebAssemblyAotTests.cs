using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.PackageTests;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>
/// Tracked pages and the verdict scenarios in one WebAssembly app, opened in Chromium. It's published as usual, where the
/// browser interprets .NET's code, and with RunAOTCompilation. Both have to give the same verdicts.
/// </summary>
[Collection(nameof(PublishedApps))]
public class WebAssemblyAotTests(PackedLibraries packages, ITestOutputHelper output)
{
	/// <summary>Set it to "true" to publish with AOT too. CI does in jobs of their own, because it needs a workload.</summary>
	internal const string Switch = "PUBLISH_TEST_WASM_AOT";

	/// <summary>Which of <see cref="_apps"/> to publish, with spaces between them. CI goes through the others once a week.</summary>
	private const string AppsVariable = "PUBLISH_TEST_WASM_APPS";

	private const string Interpreted = "interpreted";
	internal const string Aot = "AOT";
	private const string RuntimeLine = "runtime ";
	private const string IndexBeforeNet10 = "index-before-net10.html";

	/// <summary>Opened with nothing else running. A page that starts among others can lose a message just because that's slow.</summary>
	private const string PageAlone = "Direct";

	private static readonly Dictionary<string, WebAssemblyApp> _apps = new()
	{
		["net10.0"] = new("net10.0", "wasm-tools"),
		["net10.0-full"] = new("net10.0", "wasm-tools", "-p:TrimMode=full"),
		["net9.0"] = new("net9.0", "wasm-tools-net9") { Index = IndexBeforeNet10 },
		["net8.0"] = new("net8.0", "wasm-tools-net8") { Index = IndexBeforeNet10 },
		["net10.0-web-app"] = new("net10.0", "wasm-tools") { Project = "WebApp", Assembly = "WebApp.Client" },
	};

	/// <summary>Apps/WebApp's. Each shows something new after a click.</summary>
	private static readonly Dictionary<string, string> _webAppVerdicts = new()
	{
		[PageAlone] = "necessary",
		["HostsTracker"] = "necessary",
		["ShowsStaticState"] = "necessary",
	};

	public static TheoryData<string, string> Cases
	{
		get
		{
			var cases = new TheoryData<string, string>();
			foreach (var app in (Environment.GetEnvironmentVariable(AppsVariable) ?? "net10.0").Split(' '))
			{
				cases.Add(app, Interpreted);
				if (Environment.GetEnvironmentVariable(Switch) == "true")
					cases.Add(app, Aot);
			}
			return cases;
		}
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public async Task Pages_and_scenarios_get_the_verdicts_they_should(string app, string compilation)
	{
		Assert.True(_apps.TryGetValue(app, out var tested), $"{AppsVariable} has \"{app}\". It can have {string.Join(", ", _apps.Keys)}.");
		var variant = $"{app}-{compilation}";
		var isAot = compilation == Aot;
		if (isAot)
			await PublishedApps.AssertHasWorkloadAsync(packages, tested.Workload);
		string[] options = ["-p:WithScenarios=true", .. tested.Options, .. isAot ? [PublishedApps.WithAot] : Array.Empty<string>()];
		var clock = Stopwatch.StartNew();
		var published = await PublishedApps.PublishAsync(packages, tested.Project, tested.Framework, options);
		var report = new StringBuilder().AppendLine($"Published ({variant}) in {clock.Elapsed.TotalSeconds:0} s.");
		var problems = new List<string>();

		var log = $"{PublishedApps.LogPath(PublishedApps.NameOf(tested.Project, tested.Framework, options))}.publish.log";
		string[] assemblies = [PackedLibraries.Core, tested.Assembly];
		problems.AddRange(ProblemsWithHowItWasCompiled(isAot, assemblies, await File.ReadAllTextAsync(log), published, report));

		await using var server = tested.IsWebApp ? new RunningApp(published, $"{tested.Project}.dll", "Production") : null;
		var address = server is null ? null : $"{(await server.WaitForLogAsync(@"Now listening on: (http://\S+)")).Groups[1].Value}/";
		var opened = new AppToOpen(variant, published, address, tested.Index);
		var verdicts = tested.IsWebApp ? _webAppVerdicts : TrackedPageTests.Verdicts;
		using var playwright = await Playwright.CreateAsync();
		await using var browser = await TrackedPageTests.LaunchAsync(playwright, variant);
		var alone = await TrackedPageTests.ClickPageAsync(
			browser,
			opened with
			{
				Variant = $"alone-{variant}",
			},
			PageAlone,
			verdicts[PageAlone]
		);
		var scenarios = await TrackedPageTests.VisitAsync(
			browser,
			opened,
			"Scenarios",
			"run every scenario",
			page => page.GetByText("Done").WaitForAsync()
		);
		var together = await TrackedPageTests.ClickEveryPageAsync(browser, opened, verdicts);

		problems.AddRange(ProblemsWithTheScenarios(scenarios, report));
		problems.AddRange(ProblemsWithThePageAlone(alone, report));
		report.AppendLine("Pages, some at once:");
		foreach (var visit in together)
			report.AppendLine($"  {Describe(visit)}");
		PageVisit[] visits = [alone, scenarios, .. together];
		problems.AddRange(visits.SelectMany(visit => visit.Problems));

		output.WriteLine(report.ToString());
		var console = visits.SelectMany(visit => visit.Console.Select(line => $"{line}").Prepend($"=== {visit.Which}"));
		await File.WriteAllTextAsync(PublishedApps.LogPath($"WebAssembly-{variant}.found.log"), report.ToString());
		await File.WriteAllLinesAsync(PublishedApps.LogPath($"WebAssembly-{variant}.console.log"), console);
		if (server is not null)
		{
			var everything = await server.WaitForLogAsync(@"(?s)\A.*\z");
			await File.WriteAllTextAsync(PublishedApps.LogPath($"WebAssembly-{variant}.server.log"), everything.Value);
		}
		Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
	}

	/// <summary>
	/// Two signs of AOT, for the library and for the app: the compiler's line in the publish's log, and the assembly's name in the
	/// runtime the browser downloads. Compiled code is linked into that file, with the name of the assembly it's from.
	/// </summary>
	private static IEnumerable<string> ProblemsWithHowItWasCompiled(
		bool isAot,
		string[] assemblies,
		string log,
		string published,
		StringBuilder report
	)
	{
		var compiled = Regex.Matches(log, @"\[\d+/\d+\] (\S+)\.dll -> \S+\.bc\b").Select(match => match.Groups[1].Value).ToHashSet();
		var runtime = Assert.Single(Directory.GetFiles(Path.Combine(published, "wwwroot", "_framework"), "dotnet.native*.wasm"));
		var code = File.ReadAllBytes(runtime);
		report.AppendLine($"The AOT compiler's lines in the publish log: {compiled.Count} assemblies.");
		report.AppendLine($"{Path.GetFileName(runtime)}: {code.Length / 1024.0 / 1024:0.0} MB.");
		foreach (var assembly in assemblies)
		{
			var isInLog = compiled.Contains(assembly);
			var isInRuntime = code.AsSpan().IndexOf(Encoding.UTF8.GetBytes(assembly)) >= 0;
			var found = $"{assembly}: compiled according to the log: {isInLog}, in the runtime's file: {isInRuntime}";
			report.AppendLine($"  {found}");
			if (isInLog != isAot || isInRuntime != isAot)
				yield return $"{found}. Both should be {isAot}, or this doesn't test what it says.";
		}
	}

	private static IEnumerable<string> ProblemsWithTheScenarios(PageVisit scenarios, StringBuilder report)
	{
		var lines = scenarios.Console.Select(line => line.Text.Trim()).ToList();
		var printed = lines.Where(line => !line.StartsWith(RuntimeLine, StringComparison.Ordinal)).ToList();
		report.AppendLine(
			lines.Find(line => line.StartsWith(RuntimeLine, StringComparison.Ordinal)) ?? "The app didn't print its runtime."
		);
		report.AppendLine($"Tracking turned itself off (event 1107): {printed.Contains("event 1107 Warning")}");
		report.AppendLine("Scenarios:");
		foreach (var line in printed)
			report.AppendLine($"  {line}");
		var expected = VerdictTests.PrintedByAnUntrimmedApp;
		if (!expected.SequenceEqual(printed))
			yield return $"The scenarios printed something else. Missing: {string.Join("; ", expected.Except(printed))}\n"
				+ $"Unexpected: {string.Join("; ", printed.Except(expected))}\nAll of it:\n{string.Join('\n', printed)}";
	}

	/// <summary>The library gives up on a message after a few seconds, and says so with the next one it can show.</summary>
	private static IEnumerable<string> ProblemsWithThePageAlone(PageVisit alone, StringBuilder report)
	{
		report.AppendLine($"Page opened alone:{Environment.NewLine}  {Describe(alone)}");
		if (ReportOf(alone, render: 1) is null || HasLostMessages(alone))
			yield return $"{alone.Which} lost a message. {Describe(alone)}";
	}

	private static string Describe(PageVisit visit) =>
		$"/{visit.Address}: {DescribeRender(visit, 1)}, {DescribeRender(visit, 2)}, lost messages: {HasLostMessages(visit)}";

	/// <summary>Without the styles that the script passes to the console along with the text.</summary>
	private static string DescribeRender(PageVisit visit, int render) =>
		ReportOf(visit, render) is { } line
			? $"#{render} {Regex.Match(line.Text, @"(first render|necessary|avoidable|can't tell)").Value} at {line.Milliseconds} ms"
			: $"#{render} not reported";

	private static ConsoleLine? ReportOf(PageVisit visit, int render) =>
		visit.Console.FirstOrDefault(line => line.Text.Contains($"{TrackedPageTests.NameIn(visit.Address)} render #{render}"));

	private static bool HasLostMessages(PageVisit visit) => visit.Console.Any(line => line.Text.Contains("weren't shown"));

	/// <param name="Framework">What it targets.</param>
	/// <param name="Workload">What AOT needs for that framework. The older ones have their own, with the same SDK.</param>
	/// <param name="Options">How else it's published.</param>
	private sealed record WebAssemblyApp(string Framework, string Workload, params string[] Options)
	{
		public string Project { get; init; } = "TrackedPages";

		/// <summary>The one with the tracked components, which runs in the browser.</summary>
		public string Assembly { get; init; } = "TrackedPages";

		public string Index { get; init; } = "index.html";

		public bool IsWebApp => Project == "WebApp";
	}
}
