using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>
/// Sets up a new Blazor Web App the way README.md says, against the package as it's packed, and builds it. The code
/// comes from the README's own code blocks, and getting-started.md's, so a step they leave out (a missing
/// <c>@using</c>, say) fails here before anyone copies it.
/// </summary>
public partial class ReadmeSetupTests
{
	private const string AppName = "ReadmeCheck";
	private const string PackageId = "Blazor.WhyDidYouRender";

	[Fact(Timeout = 900_000)]
	public async Task The_README_setup_builds_in_a_new_Blazor_Web_App()
	{
		var root = RepositoryRoot();
		var work = Directory.CreateTempSubdirectory("wdyr-readme-").FullName;
		// A version of its own, so NuGet's cache can never hand back an older build.
		var version = $"0.0.0-readme.{DateTime.UtcNow:yyyyMMddHHmmss}";
		try
		{
			// The repository's SDK, not whatever newer one the machine has.
			File.Copy(Path.Combine(root, "global.json"), Path.Combine(work, "global.json"));
			var feed = Directory.CreateDirectory(Path.Combine(work, "feed")).FullName;
			var library = Path.Combine(root, "src", PackageId, $"{PackageId}.csproj");
			await DotnetAsync(root, "pack", library, "-c", "Release", "-o", feed, $"-p:Version={version}");
			AssertPackageHasTheScriptAndTheReadme(Path.Combine(feed, $"{PackageId}.{version}.nupkg"));

			var app = Path.Combine(work, AppName);
			await DotnetAsync(work, "new", "blazor", "-o", app, "--interactivity", "Auto", "--framework", "net10.0");
			await File.WriteAllTextAsync(Path.Combine(app, "nuget.config"), NuGetConfig(feed));
			var server = Path.Combine(app, AppName);
			var client = Path.Combine(app, $"{AppName}.Client");
			await DotnetAsync(app, "add", Path.Combine(server, $"{AppName}.csproj"), "package", PackageId, "--version", version);
			await DotnetAsync(app, "add", Path.Combine(client, $"{AppName}.Client.csproj"), "package", PackageId, "--version", version);

			var setup = Section(await File.ReadAllTextAsync(Path.Combine(root, "README.md")), "## Set it up");
			AddRegistration(Path.Combine(server, "Program.cs"), CodeBlock(setup, "csharp"), "var app = builder.Build();");
			AddRegistration(Path.Combine(client, "Program.cs"), CodeBlock(setup, "csharp"), "await builder.Build().RunAsync();");
			TrackComponent(Path.Combine(client, "Pages", "Counter.razor"), CodeBlock(setup, "razor"));
			var gettingStarted = await File.ReadAllTextAsync(Path.Combine(root, "docs", "getting-started.md"));
			var trackAComponent = CodeBlock(Section(gettingStarted, "## Track a component"), "razor");
			TrackComponent(Path.Combine(server, "Components", "Pages", "Weather.razor"), trackAComponent);

			await DotnetAsync(app, "build", Path.Combine(server, $"{AppName}.csproj"));

			// The app serves the browser console script from the package.
			var manifests = Directory.GetFiles(Path.Combine(server, "bin"), "*.staticwebassets*.json", SearchOption.AllDirectories);
			Assert.Contains(manifests, manifest => File.ReadAllText(manifest).Contains("whydidyourender.js", StringComparison.Ordinal));
		}
		finally
		{
			TryDelete(work);
			TryDelete(Path.Combine(GlobalPackagesFolder(), PackageId.ToLowerInvariant(), version));
		}
	}

	private static void AssertPackageHasTheScriptAndTheReadme(string package)
	{
		using var archive = ZipFile.OpenRead(package);
		var entries = archive.Entries.Select(e => e.FullName).ToList();
		Assert.Contains("staticwebassets/whydidyourender.js", entries);
		Assert.Contains("README.md", entries);
	}

	/// <summary>Adds the code block's <c>using</c>s at the top of Program.cs and its statements before <paramref name="anchor"/>.</summary>
	private static void AddRegistration(string program, string block, string anchor)
	{
		var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var usings = lines.Where(line => line.StartsWith("using ", StringComparison.Ordinal));
		var statements = lines.Where(line => !line.StartsWith("using ", StringComparison.Ordinal));
		var code = File.ReadAllText(program);
		Assert.True(
			code.Contains(anchor, StringComparison.Ordinal),
			$"The template's {program} has no `{anchor}` to add the registration before."
		);
		code = code.Replace(anchor, $"{string.Join('\n', statements)}\n\n{anchor}", StringComparison.Ordinal);
		File.WriteAllText(program, $"{string.Join('\n', usings)}\n{code}");
	}

	/// <summary>Puts the code block under the component's <c>@page</c> directive.</summary>
	private static void TrackComponent(string component, string block)
	{
		var lines = File.ReadAllLines(component).ToList();
		var page = lines.FindIndex(line => line.StartsWith("@page", StringComparison.Ordinal));
		Assert.True(page >= 0, $"The template's {component} has no @page directive.");
		lines.InsertRange(page + 1, block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		File.WriteAllLines(component, lines);
	}

	/// <summary>The text from <paramref name="heading"/> to the next heading at the same level.</summary>
	private static string Section(string markdown, string heading)
	{
		var text = markdown.Replace("\r\n", "\n", StringComparison.Ordinal);
		var start = text.IndexOf($"\n{heading}\n", StringComparison.Ordinal);
		Assert.True(start >= 0, $"No `{heading}` section.");
		var next = text.IndexOf("\n## ", start + heading.Length + 1, StringComparison.Ordinal);
		return next < 0 ? text[start..] : text[start..next];
	}

	private static string CodeBlock(string section, string language)
	{
		var block = FencedBlock().Matches(section).FirstOrDefault(m => m.Groups["language"].Value == language);
		Assert.True(block is not null, $"No ```{language} block in:\n{section}");
		return block.Groups["code"].Value;
	}

	private static string NuGetConfig(string feed) =>
		$"""
			<?xml version="1.0" encoding="utf-8"?>
			<configuration>
			  <packageSources>
			    <clear />
			    <add key="local" value="{feed}" />
			    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
			  </packageSources>
			</configuration>
			""";

	private static async Task DotnetAsync(string workingDirectory, params string[] arguments)
	{
		var start = new ProcessStartInfo("dotnet")
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		// `dotnet test` sets MSBuild variables for its own build; a child build that inherits them can pick the wrong SDK.
		foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
			start.Environment.Remove(name);
		start.Environment["DOTNET_NOLOGO"] = "true";
		start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true";

		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEndAsync();
		var errors = process.StandardError.ReadToEndAsync();
		using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
		try
		{
			await process.WaitForExitAsync(timeout.Token);
		}
		catch (OperationCanceledException)
		{
			process.Kill(entireProcessTree: true);
			throw new TimeoutException($"`dotnet {string.Join(' ', arguments)}` took more than five minutes.");
		}
		var log = await output + await errors;
		Assert.True(
			process.ExitCode == 0,
			$"`dotnet {string.Join(' ', arguments)}` failed with exit code {process.ExitCode}:\n{Tail(log)}"
		);
	}

	private static string Tail(string log) => log.Length <= 6_000 ? log : $"…{log[^6_000..]}";

	private static string GlobalPackagesFolder() =>
		Environment.GetEnvironmentVariable("NUGET_PACKAGES")
		?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

	private static void TryDelete(string directory)
	{
		try
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A build server can hold a file for a moment; the temp folder is cleaned up eventually anyway.
		}
	}

	private static string RepositoryRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
			if (File.Exists(Path.Combine(directory.FullName, "Blazor.WhyDidYouRender.sln")))
				return directory.FullName;
		throw new DirectoryNotFoundException($"No Blazor.WhyDidYouRender.sln above {AppContext.BaseDirectory}.");
	}

	[GeneratedRegex(@"```(?<language>\w+)\n(?<code>.*?)```", RegexOptions.Singleline)]
	private static partial Regex FencedBlock();
}
