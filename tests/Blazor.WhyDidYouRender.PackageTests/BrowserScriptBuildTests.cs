namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>How the library's build compiles Scripts/whydidyourender.ts. The targets are in its csproj.</summary>
public class BrowserScriptBuildTests(LibraryCopy library) : IClassFixture<LibraryCopy>
{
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
}
