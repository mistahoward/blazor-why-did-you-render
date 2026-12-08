using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Blazor.WhyDidYouRender.PackageTests;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>What the package says about itself. The trimmer goes by it, and by default it only trims what says so.</summary>
[Collection(nameof(PublishedApps))]
public class TrimmableTests(PackedLibraries packages)
{
	[Theory]
	[InlineData("net8.0")]
	[InlineData("net9.0")]
	[InlineData("net10.0")]
	public void The_library_is_marked_trimmable_and_not_for_Native_AOT(string framework)
	{
		using var package = ZipFile.OpenRead(Path.Combine(packages.Work, "feed", $"{PackedLibraries.Core}.{packages.Version}.nupkg"));
		using var library = new MemoryStream();
		using (var entry = package.GetEntry($"lib/{framework}/{PackedLibraries.Core}.dll")!.Open())
			entry.CopyTo(library);
		library.Position = 0;
		using var file = new PEReader(library);

		var attributes = AssemblyAttributesOf(file.GetMetadataReader());

		Assert.Contains(attributes, value => value.Contains("IsTrimmable") && value.Contains("True"));
		Assert.DoesNotContain(attributes, value => value.Contains("IsAotCompatible"));
	}

	/// <summary>Each attribute's arguments, as they're stored: the text in them is readable.</summary>
	private static List<string> AssemblyAttributesOf(MetadataReader reader) =>
		[
			.. reader
				.GetAssemblyDefinition()
				.GetCustomAttributes()
				.Select(attribute => Encoding.UTF8.GetString(reader.GetBlobBytes(reader.GetCustomAttribute(attribute).Value))),
		];
}
