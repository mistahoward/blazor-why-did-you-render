using Blazor.WhyDidYouRender.PackageTests;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>
/// The same scenarios, published in each way an app can be. Apps/Verdicts prints every render the library reports, first
/// renders included, and what each scenario shows in the end. These compare all of it, in order.
/// </summary>
[Collection(nameof(PublishedApps))]
public class VerdictTests(PackedLibraries packages)
{
	private const string Necessary = "necessary";
	private const string Avoidable = "avoidable";
	private const string CannotTell = "can't tell";

	/// <summary>One setting of each type they have, as the app read it from configuration.</summary>
	private const string Settings = "settings Console Verbose False 49 7.5 Not*+Nor*";

	public static TheoryData<string> Frameworks => PublishedApps.Frameworks;

	[Theory]
	[MemberData(nameof(Frameworks))]
	public Task Untrimmed(string framework) => AssertPrintsAsync(PrintedByAnUntrimmedApp, framework);

	/// <summary>The default for WebAssembly. It trims .NET, Blazor and the library, but not the app, so nothing changes.</summary>
	[Theory]
	[MemberData(nameof(Frameworks))]
	public Task Trimmed_partial(string framework) => AssertTrimmedAsync(PrintedByAnUntrimmedApp, framework, "partial");

	/// <summary>
	/// Trimming the app too may change only this one. The member that made UnusedMember mutable is gone, so nothing in it can
	/// change, and its renders show nothing new.
	/// </summary>
	[Theory]
	[MemberData(nameof(Frameworks))]
	public Task Trimmed_full(string framework) => AssertTrimmedAsync(Printed(unusedMember: Avoidable), framework, "full");

	[Theory]
	[MemberData(nameof(Frameworks))]
	public async Task Native_AOT_reports_nothing_but_one_warning(string framework)
	{
		await PublishedApps.AssertHasNativeToolsAsync(framework);
		var shown = PrintedByAnUntrimmedApp.Where(line => line.StartsWith("shows ", StringComparison.Ordinal));
		await AssertPrintsAsync(["event 1107 Warning", .. shown], framework, "-p:PublishAot=true");
	}

	/// <summary>What the app prints where the trimmer leaves the app itself alone.</summary>
	internal static string[] PrintedByAnUntrimmedApp => Printed(unusedMember: CannotTell);

	private static string[] Printed(string unusedMember) =>
		[
			Settings,
			.. InFieldAndAsParameter("Immutable", Necessary, Avoidable, shows: "ab"),
			.. InFieldAndAsParameter("Mutable", CannotTell, CannotTell, shows: "ab"),
			.. InFieldAndAsParameter("HoldsMutable", CannotTell, CannotTell, shows: "ab"),
			.. InFieldAndAsParameter("UnusedMember", unusedMember, unusedMember, shows: "a"),
			"RefersToItself #1: first render",
			$"RefersToItself #2: {Avoidable}",
			$"RefersToItself #3: {Avoidable}",
			"shows itself",
		];

	/// <summary>The parent that passes the value on is tracked too, and renders before its child.</summary>
	private static string[] InFieldAndAsParameter(string value, string afterChange, string afterNothing, string shows) =>
		[
			$"InField<{value}> #1: first render",
			$"InField<{value}> #2: {afterChange}",
			$"InField<{value}> #3: {afterNothing}",
			$"shows {shows}",
			$"AsParameter<{value}> #1: first render",
			$"Child<{value}> #1: first render",
			$"AsParameter<{value}> #2: {afterChange}",
			$"Child<{value}> #2: {afterChange}",
			$"AsParameter<{value}> #3: {afterNothing}",
			$"Child<{value}> #3: {afterNothing}",
			$"shows {shows}",
		];

	private async Task AssertTrimmedAsync(string[] expected, string framework, string trimMode)
	{
		string[] options = ["-p:PublishTrimmed=true", $"-p:TrimMode={trimMode}"];
		await AssertPrintsAsync(expected, framework, options);
		await PublishedApps.AssertNoTrimWarningFromTheLibraryAsync("Verdicts", framework, options);
	}

	private async Task AssertPrintsAsync(string[] expected, string framework, params string[] options)
	{
		var published = await PublishedApps.PublishAsync(packages, "Verdicts", framework, options);
		var run = await PublishedApps.RunAsync(Path.Combine(published, "Verdicts"));
		await File.WriteAllTextAsync(
			PublishedApps.LogPath($"{PublishedApps.NameOf("Verdicts", framework, options)}.output.log"),
			run.ToString()
		);
		Assert.True(run.ExitCode == 0, $"The published app failed. {run}");
		var printed = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		Assert.True(
			expected.SequenceEqual(printed),
			$"Missing: {string.Join("; ", expected.Except(printed))}\nUnexpected: {string.Join("; ", printed.Except(expected))}\nAll of it:\n{run.Output}"
		);
	}
}
