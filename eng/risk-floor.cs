#:property PublishAot=false

// The lowest review tier a change can get, from the paths it touches and what its diff does. The fix campaign's
// reviewer may raise the tier, never lower it below this.
//
//   dotnet run eng/risk-floor.cs -- <base-ref> [--high]
//
// Compares the commits since the branch left <base-ref> and prints T1, T2 or T3 on stdout, with the reasons on stderr.
//   T3: public API files, *.Obsolete.cs, src/**/Configuration/**, any .csproj, .props, .targets or .globalconfig,
//       Directory.Build.rsp, global.json, nuget.config, dotnet-tools.json, .editorconfig, BannedSymbols.txt, CLAUDE.md,
//       .github/**, .claude/**, eng/**, BrowserConsoleContractTests.cs, docs/output.md, or a diff to tests/**/*.cs that
//       deletes Assert lines or adds Skip.
//   T2: any other C#, Razor or TypeScript file under src/.
//   T1: everything else.
// --high forces T3, for findings rated high.

using System.Diagnostics;
using System.Text.RegularExpressions;

var positional = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
var forceHigh = args.Contains("--high");
if (positional.Count != 1)
{
	Console.Error.WriteLine("Usage: dotnet run eng/risk-floor.cs -- <base-ref> [--high]");
	return 2;
}

var mergeBase = Git("merge-base", positional[0], "HEAD").Trim();
var paths = Git("diff", "--name-only", "--no-renames", mergeBase, "HEAD")
	.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
	.ToList();

// Only test code counts for Assert and Skip: docs and this script mention both words.
var diffLines = Git("diff", "-U0", "--no-renames", mergeBase, "HEAD", "--", ":(glob)tests/**/*.cs").Split('\n');

var reasons = new List<string>();
if (forceHigh)
{
	reasons.Add("--high: the finding is rated high");
}
reasons.AddRange(paths.Where(IsT3Path).Select(p => $"{p} is a T3 path"));

var deletesAssert = diffLines.Any(l =>
	l.StartsWith('-') && !l.StartsWith("---", StringComparison.Ordinal) && Regex.IsMatch(l, @"\bAssert\b")
);
if (deletesAssert)
{
	reasons.Add("the diff deletes Assert lines");
}
var addsSkip = diffLines.Any(l => l.StartsWith('+') && !l.StartsWith("+++", StringComparison.Ordinal) && Regex.IsMatch(l, @"\bSkip\b"));
if (addsSkip)
{
	reasons.Add("the diff adds Skip");
}

string tier;
if (reasons.Count > 0)
{
	tier = "T3";
}
else
{
	var t2Paths = paths.Where(IsT2Path).ToList();
	reasons.AddRange(t2Paths.Select(p => $"{p} is library code"));
	tier = t2Paths.Count > 0 ? "T2" : "T1";
}

foreach (var reason in reasons)
{
	Console.Error.WriteLine($"{tier}: {reason}");
}
Console.WriteLine(tier);
return 0;

static bool IsT3Path(string path)
{
	var name = Path.GetFileName(path);
	return Regex.IsMatch(name, @"^PublicAPI.*\.txt$")
		|| name.EndsWith(".Obsolete.cs", StringComparison.Ordinal)
		|| (path.StartsWith("src/", StringComparison.Ordinal) && path.Contains("/Configuration/"))
		|| Path.GetExtension(name) is ".csproj" or ".props" or ".targets" or ".globalconfig"
		|| name is "Directory.Build.rsp" or "global.json" or "nuget.config" or "dotnet-tools.json"
		|| name is ".editorconfig" or "BannedSymbols.txt" or "CLAUDE.md"
		|| path.StartsWith(".github/", StringComparison.Ordinal)
		|| path.StartsWith(".claude/", StringComparison.Ordinal)
		|| path.StartsWith("eng/", StringComparison.Ordinal)
		|| name == "BrowserConsoleContractTests.cs"
		|| path == "docs/output.md";
}

static bool IsT2Path(string path) =>
	path.StartsWith("src/", StringComparison.Ordinal) && Path.GetExtension(path) is ".cs" or ".razor" or ".ts";

static string Git(params string[] arguments)
{
	var startInfo = new ProcessStartInfo("git")
	{
		RedirectStandardOutput = true,
		RedirectStandardError = true,
		UseShellExecute = false,
	};
	foreach (var argument in arguments)
	{
		startInfo.ArgumentList.Add(argument);
	}
	using var process = Process.Start(startInfo)!;
	var output = process.StandardOutput.ReadToEnd();
	var error = process.StandardError.ReadToEnd();
	process.WaitForExit();
	if (process.ExitCode != 0)
	{
		throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error.Trim()}");
	}
	return output;
}
