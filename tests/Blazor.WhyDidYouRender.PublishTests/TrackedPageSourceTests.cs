using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.PackageTests;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>Keeps Apps/TrackedPages able to fail: <see cref="TrackedPageTests"/> would stay green without this.</summary>
public class TrackedPageSourceTests
{
	private const string Root = "App.razor";
	private const string RootImports = "_Imports.razor";

	[Fact]
	public void Nothing_in_the_app_names_a_tracked_component()
	{
		var sources = ReadApp();
		var components = ComponentsIn(sources);
		Assert.Contains("Direct", components);
		Assert.Contains("AppPage", components);

		var found = FindNamedComponents(sources);

		Assert.True(
			found.Count == 0,
			$"{string.Join(", ", found)}. Blazor has the trimmer keep every member of a component that's named in markup, as a layout or as "
				+ "the root, TrackedComponentBase's included, for all the pages. The crash this app is there to catch can't happen then."
		);
	}

	[Theory]
	[InlineData(Root, "<Direct />")]
	[InlineData(Root, "<TrackedPages.Direct />")]
	[InlineData(Root, "@{ __builder.OpenComponent<global::TrackedPages.Direct>(0); }")]
	[InlineData(Root, "@(typeof(global::TrackedPages.ThroughBase))")]
	[InlineData(Root, "@(typeof(TrackedComponentBase))")]
	[InlineData(Root, "@(typeof(global::Blazor.WhyDidYouRender.Components.TrackedComponentBase))")]
	[InlineData(Root, "@inherits TrackedComponentBase")]
	[InlineData(Root, "@code { private readonly ComponentRenderTracker _tracker; }")]
	[InlineData(RootImports, "@inherits TrackedComponentBase")]
	[InlineData("App.razor.cs", "public partial class App : TrackedComponentBase;")]
	[InlineData("Direct.razor", "@layout AppPage")]
	[InlineData("Pages/Direct.razor", "<HostsTracker />")]
	public void It_finds_a_component_that_is_named(string file, string added)
	{
		var sources = ReadApp();
		sources[file] = $"{sources.GetValueOrDefault(file)}\n{added}\n";

		Assert.Contains(FindNamedComponents(sources), found => found.StartsWith($"{file}: ", StringComparison.Ordinal));
	}

	private static Dictionary<string, string> ReadApp()
	{
		var app = Path.Combine(PackedLibraries.RepositoryRoot(), "tests", "Blazor.WhyDidYouRender.PublishTests", "Apps", "TrackedPages");
		return Directory
			.EnumerateFiles(app, "*", SearchOption.AllDirectories)
			.Where(file => Path.GetExtension(file) is ".razor" or ".cs")
			.ToDictionary(file => Path.GetRelativePath(app, file).Replace('\\', '/'), File.ReadAllText);
	}

	/// <summary>Every component but the root one, which is all the app's own classes: the ones in Razor files and the ones in C#.</summary>
	private static List<string> ComponentsIn(Dictionary<string, string> sources) =>
		[
			.. sources
				.Keys.Where(file => file != Root && file.EndsWith(".razor", StringComparison.Ordinal))
				.Select(file => Path.GetFileNameWithoutExtension(file))
				.Where(name => name != "_Imports"),
			.. sources.Values.SelectMany(source => Regex.Matches(source, @"\bclass (\w+)").Select(match => match.Groups[1].Value)),
		];

	private static List<string> FindNamedComponents(Dictionary<string, string> sources)
	{
		// "<Name" is a tag, and a type argument too: OpenComponent<Name>.
		var names = string.Join('|', ComponentsIn(sources).Append("TrackedComponentBase").Except(["App"]));
		var named = $@"@layout\b|\b(Default)?Layout\w*|(<|\btypeof\()\s*(global::)?([\w.]+\.)?({names})\b";
		// Blazor doesn't have the trimmer keep anything of a component that's named like this.
		const string shownDynamically = @"<(DynamicComponent Type|LayoutView Layout)=""typeof\(\w+\)"" />";
		// Program.cs names the root component, so it can't be tracked either.
		const string trackedRoot = @"@inherits\b|\bComponentRenderTracker\b|\bclass App\s*:";
		return
		[
			.. sources.SelectMany(source =>
				Regex
					.Matches(
						Regex.Replace(source.Value, shownDynamically, ""),
						source.Key is Root or RootImports or "App.razor.cs" ? $"{named}|{trackedRoot}" : named
					)
					.Select(match => $"{source.Key}: {match.Value}")
			),
		];
	}
}
