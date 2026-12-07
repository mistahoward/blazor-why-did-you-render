using System.Diagnostics;
using System.IO.Compression;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>Both libraries, packed once into a local feed, and a temporary folder for the apps that use them.</summary>
public sealed class PackedLibraries : IAsyncLifetime
{
	public const string Core = "Blazor.WhyDidYouRender";
	public const string Aspire = "Blazor.WhyDidYouRender.Aspire";

	private readonly string _work = Directory.CreateTempSubdirectory("wdyr-readme-").FullName;

	public string Root { get; } = RepositoryRoot();

	/// <summary>A version of its own, so NuGet's cache can never hand back an older build.</summary>
	public string Version { get; } = $"0.0.0-readme.{DateTime.UtcNow:yyyyMMddHHmmss}";

	public async Task InitializeAsync()
	{
		// The repository's SDK, not whatever newer one the machine has.
		File.Copy(Path.Combine(Root, "global.json"), Path.Combine(_work, "global.json"));
		var feed = Path.Combine(_work, "feed");
		await File.WriteAllTextAsync(Path.Combine(_work, "nuget.config"), NuGetConfig(feed));
		foreach (var id in new[] { Core, Aspire })
			await DotnetAsync(
				Root,
				"pack",
				Path.Combine(Root, "src", id, $"{id}.csproj"),
				"-c",
				"Release",
				"-o",
				feed,
				$"-p:Version={Version}"
			);
		Assert.Contains("staticwebassets/whydidyourender.js", PackageEntries(feed, Core));
		Assert.All([Core, Aspire], id => Assert.Contains("README.md", PackageEntries(feed, id)));
	}

	public Task DisposeAsync()
	{
		TryDelete(_work);
		foreach (var id in new[] { Core, Aspire })
			TryDelete(Path.Combine(GlobalPackagesFolder(), id.ToLowerInvariant(), Version));
		return Task.CompletedTask;
	}

	/// <summary>
	/// A new Blazor Web App from the framework's own templates. The SDK only has its own version's, so the older ones
	/// are installed from nuget.org into a template folder of the test's own, leaving the machine's alone.
	/// </summary>
	public async Task<string> NewAppAsync(string name, string framework, string interactivity)
	{
		var app = Path.Combine(_work, $"{name}-{framework}");
		var hive = Path.Combine(_work, $"templates-{framework}");
		if (framework != "net10.0" && !Directory.Exists(hive))
		{
			var templates = $"Microsoft.DotNet.Web.ProjectTemplates.{framework["net".Length..]}";
			// Without --force, the install fails on a machine whose own .NET 8 or 9 SDK already brings these templates.
			await DotnetAsync(_work, "new", "install", templates, "--force", "--debug:custom-hive", hive);
		}
		string[] options = ["--interactivity", interactivity, "--framework", framework, "--debug:custom-hive", hive];
		await DotnetAsync(_work, ["new", "blazor", "-n", name, "-o", app, "--no-restore", .. options]);
		return app;
	}

	public static async Task DotnetAsync(string workingDirectory, params string[] arguments)
	{
		using var process = Process.Start(Dotnet(workingDirectory, arguments))!;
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

	public static ProcessStartInfo Dotnet(string workingDirectory, params string[] arguments)
	{
		var start = new ProcessStartInfo("dotnet", arguments)
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		// `dotnet test` sets MSBuild variables for its own build; a child build that inherits them can pick the wrong SDK.
		foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
			start.Environment.Remove(name);
		start.Environment["DOTNET_NOLOGO"] = "true";
		start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true";
		return start;
	}

	public static string Tail(string log) => log.Length <= 6_000 ? log : $"…{log[^6_000..]}";

	private List<string> PackageEntries(string feed, string id)
	{
		using var archive = ZipFile.OpenRead(Path.Combine(feed, $"{id}.{Version}.nupkg"));
		return archive.Entries.Select(entry => entry.FullName).ToList();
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
}
