using System.ComponentModel;
using System.Globalization;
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
	/// <summary>Every namespace with a public type in the 3.3.1 packages, read from their assemblies.</summary>
	private static readonly string[] _v3Namespaces =
	[
		"Blazor.WhyDidYouRender.Abstractions",
		"Blazor.WhyDidYouRender.Aspire",
		"Blazor.WhyDidYouRender.Attributes",
		"Blazor.WhyDidYouRender.Components",
		"Blazor.WhyDidYouRender.Configuration",
		"Blazor.WhyDidYouRender.Core",
		"Blazor.WhyDidYouRender.Core.StateTracking",
		"Blazor.WhyDidYouRender.Extensions",
		"Blazor.WhyDidYouRender.Helpers",
		"Blazor.WhyDidYouRender.Logging",
		"Blazor.WhyDidYouRender.Records",
		"Blazor.WhyDidYouRender.Records.StateTracking",
		"Blazor.WhyDidYouRender.Services",
	];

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

	/// <summary>
	/// Every shim warns under the one id WDYR001, so an app that treats warnings as errors can silence only this
	/// library's warnings. The id is a promise to users: it can never change once 4.0.0 ships, so it's spelled out here
	/// rather than read from <c>ObsoleteMessages</c>.
	/// </summary>
	[Fact]
	public void Every_obsolete_member_warns_as_WDYR001_and_links_to_how_to_silence_it()
	{
		var sections = ReadGuideSectionAnchors();

		Assert.All(
			ObsoleteMembers(),
			member =>
			{
				Assert.True(
					member.Attribute.DiagnosticId == "WDYR001",
					$"{member.Name}'s [Obsolete] has diagnostic id {member.Attribute.DiagnosticId ?? "(none)"}, not WDYR001."
				);
				var helpLink = string.Format(CultureInfo.InvariantCulture, member.Attribute.UrlFormat ?? "", member.Attribute.DiagnosticId);
				var link = GuideLink().Match(helpLink);
				Assert.True(link.Success, $"{member.Name}'s [Obsolete] help link '{helpLink}' isn't a section of the migration guide.");
				Assert.True(
					sections.Contains(link.Groups["anchor"].Value),
					$"{member.Name}'s help link goes to #{link.Groups["anchor"].Value}, which isn't a heading in docs/migrating-to-v4.md."
				);
			}
		);
	}

	/// <summary>
	/// The links are baked into each binary for good, and 5.0 removes the guide from main, so each binary links to the
	/// guide as of its own release tag (publish.yml builds <c>v4.0.0-rc.1</c> as version <c>4.0.0-rc.1</c>). The anchors
	/// are checked against the local file by the tests above, not by following these links. A local <c>-dev</c> build
	/// has no tag, so it links to main.
	/// </summary>
	[Fact]
	public void Obsolete_messages_link_to_the_guide_at_their_own_release_tag()
	{
		var mainPackage = typeof(TrackedComponentBase).Assembly;
		var aspirePackage = typeof(WhyDidYouRenderTelemetryExtensions).Assembly;
		Assert.Equal(global::Blazor.WhyDidYouRender.GuideRef.Name, GuideRefFor(mainPackage));
		Assert.Equal(global::Blazor.WhyDidYouRender.Aspire.GuideRef.Name, GuideRefFor(aspirePackage));

		Assert.All(
			ObsoleteMembers(),
			member =>
			{
				var package = (member.Member as Type ?? member.Member.DeclaringType!).Assembly;
				var guideAtTag =
					$"https://github.com/mistahoward/blazor-why-did-you-render/blob/{GuideRefFor(package)}/docs/migrating-to-v4.md#";

				Assert.Contains(guideAtTag, member.Attribute.Message);
				Assert.StartsWith(guideAtTag, member.Attribute.UrlFormat);
			}
		);
	}

	[Fact]
	public void The_migration_guide_shows_how_to_silence_WDYR001()
	{
		var guide = RepositoryFiles.Read("docs", "migrating-to-v4.md");

		Assert.Contains("<NoWarn>$(NoWarn);WDYR001</NoWarn>", guide);
		Assert.Contains("<WarningsNotAsErrors>$(WarningsNotAsErrors);WDYR001</WarningsNotAsErrors>", guide);
		Assert.Contains("`#pragma warning disable CS0618`", guide);
	}

	/// <summary>
	/// Members that do nothing in 4.0 still compile, but stay out of IntelliSense so nobody picks them up by accident.
	/// Members that still work (a setting that moved, say) stay visible until 5.0.
	/// </summary>
	[Fact]
	public void Only_obsolete_members_that_do_nothing_are_hidden_from_IntelliSense()
	{
		string[] doNothing =
		[
			WhyDidYouRender.ObsoleteMessages.InitializeCalls,
			WhyDidYouRender.ObsoleteMessages.SettingDoesNothing,
			WhyDidYouRender.ObsoleteMessages.AttributePropertyDoesNothing,
		];

		Assert.All(
			ObsoleteMembers(),
			member =>
			{
				var doesNothing = doNothing.Contains(member.Attribute.Message);
				var isHidden = member.Member.GetCustomAttribute<EditorBrowsableAttribute>()?.State == EditorBrowsableState.Never;
				Assert.True(
					doesNothing == isHidden,
					doesNothing
						? $"{member.Name} does nothing in 4.0 but shows in IntelliSense."
						: $"{member.Name} still works in 4.0 but is hidden from IntelliSense."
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

	/// <summary>
	/// A using line for a namespace that's gone doesn't compile, so the guide's bullets list exactly those. The ones
	/// that only hold obsolete types still compile, and go in 5.0 with them.
	/// </summary>
	[Fact]
	public void The_migration_guide_lists_the_3x_namespaces_that_are_gone_and_the_ones_that_go_in_5()
	{
		var typesByNamespace = new[] { typeof(TrackedComponentBase).Assembly, typeof(WhyDidYouRenderTelemetryExtensions).Assembly }
			.SelectMany(package => package.GetExportedTypes())
			.ToLookup(type => type.Namespace!);
		var gone = _v3Namespaces.Where(name => !typesByNamespace.Contains(name));
		var goneIn5 = _v3Namespaces.Where(name =>
			typesByNamespace.Contains(name) && typesByNamespace[name].All(type => type.IsDefined(typeof(ObsoleteAttribute), inherit: false))
		);

		var section = Regex.Match(
			RepositoryFiles.Read("docs", "migrating-to-v4.md"),
			@"^## Namespaces that are gone\r?\n(?<body>.*?)^## ",
			RegexOptions.Multiline | RegexOptions.Singleline
		);
		Assert.True(section.Success, "docs/migrating-to-v4.md has no \"Namespaces that are gone\" section.");
		var named = NamespaceInGuide()
			.Matches(section.Groups["body"].Value)
			.ToLookup(m => m.Groups["bullet"].Success, m => m.Groups["name"].Value);

		Assert.Equal(gone, named[true]);
		Assert.Equal(goneIn5, named[false]);
	}

	[Theory]
	[InlineData("Blazor.WhyDidYouRender.Abstractions")]
	[InlineData("Blazor.WhyDidYouRender.Core.StateTracking")]
	[InlineData("Blazor.WhyDidYouRender.Helpers")]
	[InlineData("Blazor.WhyDidYouRender.Records")]
	[InlineData("Blazor.WhyDidYouRender.Records.StateTracking")]
	[InlineData("Blazor.WhyDidYouRender.Services")]
	public void A_using_line_for_a_namespace_that_is_gone_is_CS0234(string name)
	{
		var diagnostics = ObsoleteShimCompileTests.Compile($"using {name};", suppressWdyr001: false).GetDiagnostics();

		Assert.Contains("CS0234", diagnostics.Select(diagnostic => diagnostic.Id));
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
	private static IEnumerable<(string Name, string NameInGuide, MemberInfo Member, ObsoleteAttribute Attribute)> ObsoleteMembers()
	{
		const BindingFlags declaredPublic = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
		var packages = new[] { typeof(TrackedComponentBase).Assembly, typeof(WhyDidYouRenderTelemetryExtensions).Assembly };
		foreach (var type in packages.SelectMany(package => package.GetExportedTypes()))
		{
			if (type.GetCustomAttribute<ObsoleteAttribute>() is { } onType)
				yield return (type.FullName!, type.Name, type, onType);

			foreach (var member in type.GetMembers(declaredPublic))
			{
				if (member.GetCustomAttribute<ObsoleteAttribute>() is not { } onMember)
					continue;
				var nameInGuide = type.IsEnum ? $"{type.Name}.{member.Name}" : member.Name;
				yield return ($"{type.Name}.{member.Name}", nameInGuide, member, onMember);
			}
		}
	}

	/// <summary>
	/// The git ref a package's links should use: <c>v</c> and the version it was built as (without the commit hash the
	/// SDK appends after <c>+</c>), or main for a <c>-dev</c> build.
	/// </summary>
	private static string GuideRefFor(Assembly package)
	{
		var version = package.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
		Assert.NotEmpty(version);
		return version.EndsWith("-dev", StringComparison.Ordinal) ? "main" : $"v{version}";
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

	[GeneratedRegex(@"(?<bullet>^- )?`(?<name>Blazor\.WhyDidYouRender\.[A-Za-z.]+)`", RegexOptions.Multiline)]
	private static partial Regex NamespaceInGuide();

	[GeneratedRegex(@"[^a-z0-9 _-]")]
	private static partial Regex NotAnchorCharacter();
}
