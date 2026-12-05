#:property PublishAot=false

// Changelog fragments: each pull request adds its CHANGELOG.md lines as a file in changelog.d/, so parallel
// pull requests never conflict in CHANGELOG.md. See changelog.d/README.md.
//
//   dotnet run eng/changelog.cs -- check [--base <ref>] [--branch <name>]
//   dotnet run eng/changelog.cs -- assemble
//
// check fails unless the branch adds at least one valid fragment, and fails if it edits CHANGELOG.md, except on
// release/* branches. It compares the commits since the branch left <ref> (default origin/main, or origin/ plus
// the pull request's base branch in GitHub Actions). assemble folds every fragment into ## [Unreleased] and
// deletes them.

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

var sections = new (string Name, string Heading)[]
{
	("added", "Added"),
	("changed", "Changed"),
	("deprecated", "Deprecated"),
	("removed", "Removed"),
	("fixed", "Fixed"),
	("security", "Security"),
	("repository", "Repository"),
};
var fragmentName = new Regex(@"^(?<slug>[a-z0-9][a-z0-9-]*)\.(?<section>" + string.Join('|', sections.Select(s => s.Name)) + @")\.md$");
const string FragmentFolder = "changelog.d";
const string ChangelogFile = "CHANGELOG.md";
const string UnreleasedHeading = "## [Unreleased]";

if (args.Length == 0 || args[0] is not ("check" or "assemble"))
{
	Console.Error.WriteLine("Usage: dotnet run eng/changelog.cs -- check [--base <ref>] [--branch <name>] | assemble");
	return 2;
}

var root = Git("rev-parse", "--show-toplevel").Trim();
var fragmentDirectory = Path.Combine(root, FragmentFolder);

return args[0] == "check" ? Check() : Assemble();

int Check()
{
	var branch =
		Option("--branch")
		?? NonEmpty(Environment.GetEnvironmentVariable("GITHUB_HEAD_REF"))
		?? Git("rev-parse", "--abbrev-ref", "HEAD").Trim();
	var baseRef =
		Option("--base")
		?? (NonEmpty(Environment.GetEnvironmentVariable("GITHUB_BASE_REF")) is { } prBase ? $"origin/{prBase}" : "origin/main");

	var errors = ExistingFragments().SelectMany(path => ValidateFragment(Path.GetFileName(path), File.ReadAllText(path))).ToList();

	var isReleaseBranch = branch.StartsWith("release/", StringComparison.Ordinal);
	if (isReleaseBranch)
	{
		Console.WriteLine($"{branch} is a release branch: CHANGELOG.md edits are allowed.");
		return Report(errors);
	}

	var mergeBase = Git("merge-base", baseRef, "HEAD").Trim();
	var changes = Git("diff", "--name-status", "--no-renames", mergeBase, "HEAD")
		.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
		.Select(line => line.Split('\t'))
		.Select(parts => (Status: parts[0], Path: parts[^1]))
		.ToList();

	var editsChangelog = changes.Any(c => c.Path == ChangelogFile);
	if (editsChangelog)
	{
		errors.Add(
			$"{ChangelogFile} is edited directly. Put the lines in a {FragmentFolder}/<slug>.<section>.md file instead; release branches assemble them."
		);
	}

	var addedFragments = changes
		.Where(c => c.Status == "A" && c.Path.StartsWith($"{FragmentFolder}/", StringComparison.Ordinal))
		.Select(c => Path.GetFileName(c.Path))
		.Where(name => fragmentName.IsMatch(name))
		.ToList();
	if (addedFragments.Count == 0)
	{
		errors.Add(
			$"No changelog fragment added since {baseRef}. Add {FragmentFolder}/<slug>.<section>.md, where section is one of: {string.Join(", ", sections.Select(s => s.Name))}."
		);
	}
	else
	{
		Console.WriteLine($"Fragments added: {string.Join(", ", addedFragments)}");
	}

	return Report(errors);
}

int Assemble()
{
	var fragments = ExistingFragments().Select(path => (Path: path, Name: Path.GetFileName(path), Text: File.ReadAllText(path))).ToList();
	var errors = fragments.SelectMany(f => ValidateFragment(f.Name, f.Text)).ToList();
	if (errors.Count > 0)
	{
		return Report(errors);
	}
	if (fragments.Count == 0)
	{
		Console.WriteLine("No fragments to assemble.");
		return 0;
	}

	var changelogPath = Path.Combine(root, ChangelogFile);
	var bytes = File.ReadAllBytes(changelogPath);
	var hasBom = bytes is [0xEF, 0xBB, 0xBF, ..];
	var text = new UTF8Encoding(false).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
	var newline = text.Contains("\r\n") ? "\r\n" : "\n";
	var lines = text.Replace("\r\n", "\n").Split('\n').ToList();

	if (!lines.Contains(UnreleasedHeading))
	{
		return Report([$"{ChangelogFile} has no '{UnreleasedHeading}' heading."]);
	}

	foreach (var (name, heading) in sections)
	{
		var entries = fragments
			.Where(f => fragmentName.Match(f.Name).Groups["section"].Value == name)
			.OrderBy(f => f.Name, StringComparer.Ordinal)
			.SelectMany(f => FragmentLines(f.Text))
			.ToList();
		if (entries.Count > 0)
		{
			lines = AddToSection(lines, heading, entries);
		}
	}

	var output = string.Join(newline, lines);
	File.WriteAllText(changelogPath, output, new UTF8Encoding(hasBom));
	foreach (var fragment in fragments)
	{
		File.Delete(fragment.Path);
	}
	Console.WriteLine($"Assembled {fragments.Count} fragment(s) into {UnreleasedHeading} and deleted them.");
	return 0;
}

List<string> AddToSection(List<string> lines, string heading, List<string> entries)
{
	var result = new List<string>(lines);
	var start = result.IndexOf(UnreleasedHeading);
	var end = result.FindIndex(start + 1, l => l.StartsWith("## ", StringComparison.Ordinal));
	if (end < 0)
	{
		end = result.Count;
	}

	var headingLine = $"### {heading}";
	var headingIndex = result.FindIndex(start + 1, end - start - 1, l => l.TrimEnd() == headingLine);
	if (headingIndex >= 0)
	{
		var subsectionEnd = result.FindIndex(headingIndex + 1, end - headingIndex - 1, l => l.StartsWith("### ", StringComparison.Ordinal));
		var lastContent = LastNonBlank(result, headingIndex, subsectionEnd < 0 ? end : subsectionEnd);
		var isEmptySubsection = lastContent == headingIndex;
		result.InsertRange(lastContent + 1, isEmptySubsection ? ["", .. entries] : entries);
		return result;
	}

	var order = Array.FindIndex(sections, s => s.Heading == heading);
	var laterHeadingIndex = result.FindIndex(
		start + 1,
		end - start - 1,
		l => l.StartsWith("### ", StringComparison.Ordinal) && Array.FindIndex(sections, s => $"### {s.Heading}" == l.TrimEnd()) > order
	);
	if (laterHeadingIndex >= 0)
	{
		result.InsertRange(laterHeadingIndex, [headingLine, "", .. entries, ""]);
	}
	else
	{
		result.InsertRange(LastNonBlank(result, start, end) + 1, ["", headingLine, "", .. entries]);
	}
	return result;
}

static int LastNonBlank(List<string> lines, int from, int toExclusive)
{
	var index = toExclusive - 1;
	while (index > from && string.IsNullOrWhiteSpace(lines[index]))
	{
		index--;
	}
	return index;
}

static List<string> FragmentLines(string text) =>
	text.Replace("\r\n", "\n").Trim('\n', ' ', '\t').Split('\n').Select(l => l.TrimEnd()).ToList();

IEnumerable<string> ValidateFragment(string name, string text)
{
	if (!fragmentName.IsMatch(name))
	{
		yield return $"{FragmentFolder}/{name}: name it <slug>.<section>.md, with a lowercase slug (a-z, 0-9, -) and a section of {string.Join(", ", sections.Select(s => s.Name))}.";
		yield break;
	}
	var lines = FragmentLines(text);
	if (lines is [""])
	{
		yield return $"{FragmentFolder}/{name} is empty.";
		yield break;
	}
	if (!lines[0].StartsWith("- ", StringComparison.Ordinal))
	{
		yield return $"{FragmentFolder}/{name}: start with a list item ('- ' or '-   '), as the line will appear in {ChangelogFile}.";
	}
	if (lines.Any(l => l.StartsWith('#')))
	{
		yield return $"{FragmentFolder}/{name}: no headings; the file name's section picks the heading.";
	}
}

IEnumerable<string> ExistingFragments() =>
	Directory.Exists(fragmentDirectory)
		? Directory
			.EnumerateFiles(fragmentDirectory)
			.Where(path => !string.Equals(Path.GetFileName(path), "README.md", StringComparison.OrdinalIgnoreCase))
			.Order(StringComparer.Ordinal)
		: [];

static int Report(List<string> errors)
{
	foreach (var error in errors)
	{
		Console.Error.WriteLine($"error: {error}");
	}
	if (errors.Count == 0)
	{
		Console.WriteLine("Changelog check passed.");
	}
	return errors.Count == 0 ? 0 : 1;
}

string? Option(string name)
{
	var index = Array.IndexOf(args, name);
	return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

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
