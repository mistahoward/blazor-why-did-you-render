using System.Reflection;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Components;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Everything v4 keeps only so v3 code compiles carries an [Obsolete] message that links to a section of
/// docs/migrating-to-v4.md. These tests fail when a message has no link, or links to a section that isn't there.
/// </summary>
public partial class MigrationGuideTests
{
	[Fact]
	public void Every_obsolete_member_links_to_a_section_of_the_migration_guide()
	{
		var sections = ReadGuideSectionAnchors();
		var obsoleteMembers = ObsoleteMembers().ToList();

		Assert.NotEmpty(obsoleteMembers);
		Assert.All(
			obsoleteMembers,
			member =>
			{
				var link = GuideLink().Match(member.Attribute.Message ?? "");
				Assert.True(
					link.Success,
					$"{member.Name}'s [Obsolete] message doesn't link to {WhyDidYouRender.ObsoleteMessages.MigrationGuide}."
				);
				Assert.True(
					sections.Contains(link.Groups["anchor"].Value),
					$"{member.Name} links to #{link.Groups["anchor"].Value}, which isn't a heading in docs/migrating-to-v4.md."
				);
			}
		);
	}

	[Fact]
	public void The_v3_entry_point_is_a_compile_error_not_a_warning()
	{
		var renderTrackerService = typeof(TrackedComponentBase).Assembly.GetType("Blazor.WhyDidYouRender.Core.RenderTrackerService");

		var attribute = renderTrackerService?.GetCustomAttribute<ObsoleteAttribute>();

		Assert.NotNull(attribute);
		Assert.True(attribute.IsError);
	}

	private static IEnumerable<(string Name, ObsoleteAttribute Attribute)> ObsoleteMembers()
	{
		const BindingFlags declaredPublic = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
		var packages = new[] { typeof(TrackedComponentBase).Assembly, typeof(WhyDidYouRenderTelemetryExtensions).Assembly };
		foreach (var type in packages.SelectMany(package => package.GetExportedTypes()))
		{
			if (type.GetCustomAttribute<ObsoleteAttribute>() is { } onType)
				yield return (type.FullName!, onType);

			foreach (var member in type.GetMembers(declaredPublic))
				if (member.GetCustomAttribute<ObsoleteAttribute>() is { } onMember)
					yield return ($"{type.Name}.{member.Name}", onMember);
		}
	}

	private static HashSet<string> ReadGuideSectionAnchors()
	{
		var guide = Path.Combine(FindRepositoryRoot(), "docs", "migrating-to-v4.md");
		return [.. File.ReadLines(guide).Where(line => line.StartsWith('#')).Select(line => GitHubAnchor(line.TrimStart('#').Trim()))];
	}

	/// <summary>The anchor GitHub gives a heading: lowercase, punctuation dropped, spaces turned into hyphens.</summary>
	private static string GitHubAnchor(string heading) => NotAnchorCharacter().Replace(heading.ToLowerInvariant(), "").Replace(' ', '-');

	private static string FindRepositoryRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
			if (File.Exists(Path.Combine(directory.FullName, "BlazorRenderTracker.sln")))
				return directory.FullName;
		throw new DirectoryNotFoundException($"No BlazorRenderTracker.sln above {AppContext.BaseDirectory}.");
	}

	[GeneratedRegex(@"docs/migrating-to-v4\.md#(?<anchor>[a-z0-9_-]+)")]
	private static partial Regex GuideLink();

	[GeneratedRegex(@"[^a-z0-9 _-]")]
	private static partial Regex NotAnchorCharacter();
}
