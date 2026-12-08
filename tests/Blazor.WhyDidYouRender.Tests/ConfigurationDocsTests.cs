using System.Reflection;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Configuration;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// docs/configuration.md is the one list of settings and attributes. These tests fail when the code has a setting without
/// a row there, or an attribute or attribute property that the attribute's own section doesn't mention.
/// </summary>
public class ConfigurationDocsTests
{
	private static readonly string _doc = RepositoryFiles.Read("docs", "configuration.md").ReplaceLineEndings("\n");

	[Fact]
	public void Every_setting_is_in_the_configuration_doc()
	{
		var settings = Current(typeof(WhyDidYouRenderConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance)).ToList();

		Assert.NotEmpty(settings);
		Assert.All(settings, name => Assert.True(_doc.Contains($"\n| `{name}` |"), $"docs/configuration.md has no row for `{name}`."));
	}

	[Fact]
	public void Every_attribute_and_its_properties_are_in_the_attributes_own_section_of_the_configuration_doc()
	{
		var attributes = typeof(TrackStateAttribute)
			.Assembly.GetExportedTypes()
			.Where(t => t.Namespace == typeof(TrackStateAttribute).Namespace && t.IsSubclassOf(typeof(Attribute)))
			.ToList();

		Assert.NotEmpty(attributes);
		Assert.Empty(attributes.SelectMany(PropertiesMissingFromItsSection));
	}

	private static IEnumerable<string> PropertiesMissingFromItsSection(Type attribute)
	{
		var usage = $"[{attribute.Name[..^"Attribute".Length]}]";
		var section = Regex.Match(
			_doc,
			$@"^### `{Regex.Escape(usage)}`\n(?<text>.*?)(?=^##|\z)",
			RegexOptions.Multiline | RegexOptions.Singleline
		);
		Assert.True(section.Success, $"docs/configuration.md has no section for {usage}.");

		// `Name`, or `Name = value`.
		var properties = attribute.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
		return Current(properties)
			.Where(name => !Regex.IsMatch(section.Groups["text"].Value, $"`{name}( = [^`]+)?`"))
			.Select(name => $"{usage} {name}");
	}

	/// <summary>The names of members that aren't obsolete: those are in the migration guide instead.</summary>
	private static IEnumerable<string> Current(IEnumerable<PropertyInfo> properties) =>
		properties.Where(p => p.GetCustomAttribute<ObsoleteAttribute>() is null).Select(p => p.Name);
}
