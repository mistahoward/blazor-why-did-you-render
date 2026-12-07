using System.IO.Compression;
using Xunit.Sdk;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>How the library's build compiles Scripts/whydidyourender.ts. The targets are in its csproj.</summary>
public class BrowserScriptBuildTests(LibraryCopy library) : IClassFixture<LibraryCopy>
{
	private readonly string _script = library.PathTo("wwwroot/whydidyourender.js");

	[Fact]
	public async Task The_compiler_uses_the_target_in_tsconfig()
	{
		var settings = library.PathTo("tsconfig.json");
		var original = await File.ReadAllTextAsync(settings);
		Assert.Contains("\"target\": \"ES2020\"", original);
		var probe = library.PathTo("Scripts/probe.ts");
		await File.WriteAllTextAsync(probe, "export const orEmpty = (text: string | null) => text ?? \"\";");
		try
		{
			// ES2015 has no ??, so the compiler has to write it out.
			await File.WriteAllTextAsync(settings, original.Replace("\"target\": \"ES2020\"", "\"target\": \"ES2015\""));
			await library.RunAsync("build");
			Assert.DoesNotContain("??", await File.ReadAllTextAsync(library.PathTo("wwwroot/probe.js")));
		}
		finally
		{
			await File.WriteAllTextAsync(settings, original);
			File.Delete(probe);
		}
	}

	[Fact]
	public async Task A_build_compiles_the_script_only_when_it_has_to()
	{
		await library.RunAsync("build");
		File.Delete(_script);
		await library.RunAsync("build");
		Assert.True(File.Exists(_script), "The build didn't bring a deleted script back.");

		var written = File.GetLastWriteTimeUtc(_script);
		await library.RunAsync("build");
		Assert.Equal(written, File.GetLastWriteTimeUtc(_script));
	}

	[Fact]
	public async Task The_package_has_no_script_whose_source_is_gone()
	{
		await File.WriteAllTextAsync(library.PathTo("wwwroot/old.js"), "");
		await library.RunAsync("pack", "-o", library.PathTo("bin/packages"));

		using var package = ZipFile.OpenRead(Directory.GetFiles(library.PathTo("bin/packages"), "*.nupkg").Single());
		var scripts = package.Entries.Select(entry => entry.FullName).Where(name => name.EndsWith(".js", StringComparison.Ordinal));
		Assert.Equal(["staticwebassets/whydidyourender.js"], scripts);
	}

	[Fact]
	public async Task A_build_that_cannot_compile_the_script_fails()
	{
		File.Delete(_script);
		var failure = await Assert.ThrowsAsync<TrueException>(() => library.RunAsync("build", "-p:TscExe=no-such-compiler"));
		Assert.Contains("The browser script can't be compiled", failure.Message);
	}

	[Fact]
	public async Task Packing_without_building_fails_when_the_script_is_missing()
	{
		await library.RunAsync("build");
		File.Delete(_script);
		var failure = await Assert.ThrowsAsync<TrueException>(() => library.RunAsync("pack", "--no-build"));
		Assert.Contains("wwwroot/whydidyourender.js is missing", failure.Message);
	}

	[Fact]
	public async Task The_compiler_settings_stay_out_of_the_build_output()
	{
		await library.RunAsync("build");
		Assert.True(File.Exists(library.PathTo("bin/Release/net10.0/Blazor.WhyDidYouRender.dll")));
		Assert.False(File.Exists(library.PathTo("bin/Release/net10.0/tsconfig.json")), "The build copied tsconfig.json.");
	}
}
