using System.Reflection;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Configuration;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// docs/configuration.md is the one list of settings and attributes. These tests fail when the code has a setting,
/// attribute or attribute property that the page doesn't mention.
/// </summary>
public class ConfigurationDocsTests
{
	private static readonly string _doc = RepositoryFiles.Read("docs", "configuration.md");

	[Fact]
	public void Every_setting_is_in_the_configuration_doc()
	{
		var settings = Current(typeof(WhyDidYouRenderConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance)).ToList();

		Assert.NotEmpty(settings);
		Assert.All(settings, name => Assert.True(_doc.Contains($"`{name}`"), $"docs/configuration.md doesn't mention `{name}`."));
	}

	[Fact]
	public void Every_attribute_and_its_properties_are_in_the_configuration_doc()
	{
		var attributes = typeof(TrackStateAttribute)
			.Assembly.GetExportedTypes()
			.Where(t => t.Namespace == typeof(TrackStateAttribute).Namespace && t.IsSubclassOf(typeof(Attribute)))
			.ToList();

		Assert.NotEmpty(attributes);
		Assert.All(
			attributes,
			attribute =>
			{
				var usage = $"[{attribute.Name[..^"Attribute".Length]}";
				Assert.True(_doc.Contains(usage, StringComparison.Ordinal), $"docs/configuration.md doesn't mention {usage}].");
				var properties = attribute.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
				Assert.All(
					Current(properties),
					name =>
						Assert.True(
							_doc.Contains($"`{name}", StringComparison.Ordinal),
							$"docs/configuration.md doesn't mention {usage}]'s `{name}`."
						)
				);
			}
		);
	}

	/// <summary>The names of members that aren't obsolete: those are in the migration guide instead.</summary>
	private static IEnumerable<string> Current(IEnumerable<PropertyInfo> properties) =>
		properties.Where(p => p.GetCustomAttribute<ObsoleteAttribute>() is null).Select(p => p.Name);
}
