using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.PackageTests;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>Keeps Apps/TrackedPages able to fail: <see cref="TrackedPageTests"/> would stay green without this.</summary>
public class TrackedPageSourceTests
{
	[Fact]
	public void Nothing_in_the_app_names_a_tracked_component()
	{
		var app = Path.Combine(PackedLibraries.RepositoryRoot(), "tests", "Blazor.WhyDidYouRender.PublishTests", "Apps", "TrackedPages");
		var sources = Directory
			.EnumerateFiles(app, "*", SearchOption.AllDirectories)
			.Where(file => Path.GetExtension(file) is ".razor" or ".cs")
			.ToDictionary(file => Path.GetFileName(file), File.ReadAllText);
		// Every component but the root one, which is all the app's own classes: the ones in Razor files and the ones in C#.
		var components = sources
			.Keys.Where(file => file.EndsWith(".razor", StringComparison.Ordinal))
			.Select(file => Path.GetFileNameWithoutExtension(file))
			.Except(["App", "_Imports"])
			.Concat(sources.Values.SelectMany(source => Regex.Matches(source, @"\bclass (\w+)").Select(match => match.Groups[1].Value)))
			.ToList();
		Assert.Contains("Direct", components);
		Assert.Contains("AppPage", components);

		// "<Name" is a tag, and a type argument too: OpenComponent<Name>.
		var name = $@"(<|\btypeof\()\s*([\w.]+\.)?({string.Join('|', components)})\b";
		var found = sources.SelectMany(source =>
			Regex.Matches(source.Value, $@"@layout\b|\b(Default)?Layout\w*|{name}").Select(match => $"{source.Key}: {match.Value}")
		);

		Assert.True(
			!found.Any(),
			$"{string.Join(", ", found)}. Blazor has the trimmer keep every member of a component that's named in markup or as a layout, "
				+ "TrackedComponentBase's included, for all the pages. The crash this app is there to catch can't happen then."
		);
	}
}
