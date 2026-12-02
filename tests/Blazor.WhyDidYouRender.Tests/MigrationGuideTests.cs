using System.Reflection;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Components;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Everything v4 keeps only so v3 code compiles carries an [Obsolete] message that links to a section of
/// docs/migrating-to-v4.md, and the guide names it. These tests fail when a message has no link, links to a section
/// that isn't there, or the guide doesn't say what became of it.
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
	public void The_migration_guide_names_every_obsolete_member()
	{
		var guide = RepositoryFiles.Read("docs", "migrating-to-v4.md");

		Assert.All(
			ObsoleteMembers(),
			member =>
				Assert.True(
					Regex.IsMatch(guide, $@"\b{Regex.Escape(member.NameInGuide)}\b"),
					$"docs/migrating-to-v4.md doesn't mention {member.NameInGuide} ({member.Name})."
				)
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

	/// <summary>
	/// Every obsolete type and member in both packages. <c>NameInGuide</c> is what the guide calls it: the member's
	/// name, or <c>Type.Value</c> for an enum value, whose bare name (<c>Logger</c>) would match ordinary words.
	/// </summary>
	private static IEnumerable<(string Name, string NameInGuide, ObsoleteAttribute Attribute)> ObsoleteMembers()
	{
		const BindingFlags declaredPublic = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
		var packages = new[] { typeof(TrackedComponentBase).Assembly, typeof(WhyDidYouRenderTelemetryExtensions).Assembly };
		foreach (var type in packages.SelectMany(package => package.GetExportedTypes()))
		{
			if (type.GetCustomAttribute<ObsoleteAttribute>() is { } onType)
				yield return (type.FullName!, type.Name, onType);

			foreach (var member in type.GetMembers(declaredPublic))
			{
				if (member.GetCustomAttribute<ObsoleteAttribute>() is not { } onMember)
					continue;
				var nameInGuide = type.IsEnum ? $"{type.Name}.{member.Name}" : member.Name;
				yield return ($"{type.Name}.{member.Name}", nameInGuide, onMember);
			}
		}
	}

	private static HashSet<string> ReadGuideSectionAnchors() =>
		[
			.. RepositoryFiles
				.Read("docs", "migrating-to-v4.md")
				.Split('\n')
				.Where(line => line.StartsWith('#'))
				.Select(line => GitHubAnchor(line.TrimStart('#').Trim())),
		];

	/// <summary>The anchor GitHub gives a heading: lowercase, punctuation dropped, spaces turned into hyphens.</summary>
	private static string GitHubAnchor(string heading) => NotAnchorCharacter().Replace(heading.ToLowerInvariant(), "").Replace(' ', '-');

	[GeneratedRegex(@"docs/migrating-to-v4\.md#(?<anchor>[a-z0-9_-]+)")]
	private static partial Regex GuideLink();

	[GeneratedRegex(@"[^a-z0-9 _-]")]
	private static partial Regex NotAnchorCharacter();
}
