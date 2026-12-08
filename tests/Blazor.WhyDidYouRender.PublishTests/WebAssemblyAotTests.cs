using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.PackageTests;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>
/// The tracked pages and the verdict scenarios in one WebAssembly app, opened in Chromium. It's published as usual, where the
/// browser interprets .NET's code, and with RunAOTCompilation. Both have to give the same verdicts.
/// </summary>
[Collection(nameof(PublishedApps))]
public class WebAssemblyAotTests(PackedLibraries packages, ITestOutputHelper output)
{
	/// <summary>Set it to "true" to run the AOT case. CI does in a job of its own, because it needs the wasm-tools workload.</summary>
	internal const string Switch = "PUBLISH_TEST_WASM_AOT";

	private const string Interpreted = "interpreted";
	internal const string Aot = "AOT";
	private const string RuntimeLine = "runtime ";

	/// <summary>Opened with nothing else running. A page that starts among others can lose a message just because that's slow.</summary>
	private const string PageAlone = "Direct";

	public static TheoryData<string> Compilations =>
		Environment.GetEnvironmentVariable(Switch) == "true" ? [Interpreted, Aot] : [Interpreted];

	[Theory]
	[MemberData(nameof(Compilations))]
	public async Task Pages_and_scenarios_get_the_verdicts_they_should(string compilation)
	{
		var isAot = compilation == Aot;
		if (isAot)
			await PublishedApps.AssertHasWebAssemblyToolsAsync(packages);
		string[] options = isAot ? ["-p:WithScenarios=true", PublishedApps.WithAot] : ["-p:WithScenarios=true"];
		var clock = Stopwatch.StartNew();
		var published = await PublishedApps.PublishAsync(packages, "TrackedPages", "net10.0", options);
		var report = new StringBuilder().AppendLine($"Published ({compilation}) in {clock.Elapsed.TotalSeconds:0} s.");
		var problems = new List<string>();

		var log = $"{PublishedApps.LogPath(PublishedApps.NameOf("TrackedPages", "net10.0", options))}.publish.log";
		problems.AddRange(ProblemsWithHowItWasCompiled(isAot, await File.ReadAllTextAsync(log), published, report));

		using var playwright = await Playwright.CreateAsync();
		await using var browser = await TrackedPageTests.LaunchAsync(playwright, compilation);
		var alone = await TrackedPageTests.ClickPageAsync(browser, published, compilation, PageAlone);
		var scenarios = await TrackedPageTests.VisitAsync(
			browser,
			published,
			compilation,
			"Scenarios",
			"run every scenario",
			page => page.GetByText("Done").WaitForAsync()
		);
		var together = await TrackedPageTests.ClickEveryPageAsync(browser, published, compilation);

		problems.AddRange(ProblemsWithTheScenarios(scenarios, report));
		problems.AddRange(ProblemsWithThePageAlone(alone, report));
		report.AppendLine("Pages, some at once:");
		foreach (var visit in together)
			report.AppendLine($"  {Describe(visit)}");
		PageVisit[] visits = [alone, scenarios, .. together];
		problems.AddRange(visits.SelectMany(visit => visit.Problems));

		output.WriteLine(report.ToString());
		var console = visits.SelectMany(visit => visit.Console.Select(line => $"{line}").Prepend($"=== /{visit.Address}"));
		await File.WriteAllTextAsync(PublishedApps.LogPath($"WebAssembly-{compilation}.found.log"), report.ToString());
		await File.WriteAllLinesAsync(PublishedApps.LogPath($"WebAssembly-{compilation}.console.log"), console);
		Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
	}

	/// <summary>
	/// Two signs of AOT, for the library and for the app: the compiler's line in the publish's log, and the assembly's name in the
	/// runtime the browser downloads. Compiled code is linked into that file, with the name of the assembly it's from.
	/// </summary>
	private static IEnumerable<string> ProblemsWithHowItWasCompiled(bool isAot, string log, string published, StringBuilder report)
	{
		var compiled = Regex.Matches(log, @"\[\d+/\d+\] (\S+)\.dll -> \S+\.bc\b").Select(match => match.Groups[1].Value).ToHashSet();
		var runtime = Assert.Single(Directory.GetFiles(Path.Combine(published, "wwwroot", "_framework"), "dotnet.native*.wasm"));
		var code = File.ReadAllBytes(runtime);
		report.AppendLine($"The AOT compiler's lines in the publish log: {compiled.Count} assemblies.");
		report.AppendLine($"{Path.GetFileName(runtime)}: {code.Length / 1024.0 / 1024:0.0} MB.");
		foreach (var assembly in new[] { PackedLibraries.Core, "TrackedPages" })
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
			yield return $"/{alone.Address}, opened alone, lost a message. {Describe(alone)}";
	}

	private static string Describe(PageVisit visit) =>
		$"/{visit.Address}: {DescribeRender(visit, 1)}, {DescribeRender(visit, 2)}, lost messages: {HasLostMessages(visit)}";

	/// <summary>Without the styles that the script passes to the console along with the text.</summary>
	private static string DescribeRender(PageVisit visit, int render) =>
		ReportOf(visit, render) is { } line
			? $"#{render} {Regex.Match(line.Text, @"(first render|necessary|avoidable|can't tell)").Value} at {line.Milliseconds} ms"
			: $"#{render} not reported";

	private static ConsoleLine? ReportOf(PageVisit visit, int render) =>
		visit.Console.Find(line => line.Text.Contains($"{TrackedPageTests.NameIn(visit.Address)} render #{render}"));

	private static bool HasLostMessages(PageVisit visit) => visit.Console.Exists(line => line.Text.Contains("weren't shown"));
}
