using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.PackageTests;

namespace Blazor.WhyDidYouRender.PublishTests;

[CollectionDefinition(nameof(PublishedApps))]
public class PublishedApps : ICollectionFixture<PackedLibraries>
{
	/// <summary>CI sets this in ci.yml, to all three once a week.</summary>
	public static TheoryData<string> Frameworks =>
		[.. (Environment.GetEnvironmentVariable("PUBLISH_TEST_FRAMEWORKS") ?? "net10.0").Split(' ')];

	/// <summary>What CI keeps when the job fails: each publish's log, what the app printed, and a trace of a page that failed.</summary>
	public static string LogPath(string name) =>
		Path.Combine(Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "publish-logs")).FullName, name);

	public static string NameOf(string app, string framework, string[] options) =>
		$"{app}-{framework}{string.Concat(options).Replace("-p:", "-").Replace('=', '-')}";

	/// <summary>Publishes a WebAssembly app with RunAOTCompilation, which takes minutes.</summary>
	public const string WithAot = "-p:WithAot=true";

	/// <returns>The folder a copy of the app was published to, so nothing is built in the repository.</returns>
	public static async Task<string> PublishAsync(PackedLibraries packages, string app, string framework, params string[] options)
	{
		var source = Path.Combine(packages.Root, "tests", "Blazor.WhyDidYouRender.PublishTests", "Apps");
		var copies = Directory.CreateDirectory(Path.Combine(packages.Work, Guid.NewGuid().ToString("N"))).FullName;
		string[] shared = ["Directory.Build.props", "Directory.Packages.props"];
		foreach (var name in shared)
			File.Copy(Path.Combine(packages.Root, name), Path.Combine(copies, name));
		foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
		{
			var copy = Path.Combine(copies, Path.GetRelativePath(source, file));
			Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
			File.Copy(file, copy);
		}
		string[] versions = [$"-p:AppFramework={framework}", $"-p:LibraryVersion={packages.Version}"];
		var log = $"-flp:LogFile={LogPath(NameOf(app, framework, options))}.publish.log;Verbosity=normal";
		var project = Path.Combine(copies, app);
		string[] publish = ["publish", "-c", "Release", "-o", "published", log, .. versions, .. options];
		var limit = TimeSpan.FromMinutes(options.Contains(WithAot) ? 20 : 5);
		var run = await RunAsync(PackedLibraries.Dotnet(project, publish), limit);
		Assert.True(
			run.ExitCode == 0,
			$"`dotnet {string.Join(' ', publish)}` failed with exit code {run.ExitCode}:\n{PackedLibraries.Tail(run.Output + run.Errors)}"
		);
		return Path.Combine(project, "published");
	}

	/// <summary>
	/// An app's author sees the trimmer's warnings about a library, and can't do anything about them. Blazor has some of its
	/// own, which shows that the trimmer lists them in this publish. The compiler's don't show that.
	/// </summary>
	public static async Task AssertNoTrimWarningFromTheLibraryAsync(string app, string framework, params string[] options)
	{
		var log = await File.ReadAllLinesAsync($"{LogPath(NameOf(app, framework, options))}.publish.log");
		var warnings = log.Where(line => Regex.IsMatch(line, @"\b(warning|error) IL\d{4}:"))
			.Select(line => line.Trim())
			.Distinct()
			.ToList();
		Assert.Contains(
			warnings,
			warning => warning.Contains("ILLink : Trim analysis warning") && warning.Contains("Microsoft.AspNetCore.")
		);
		var fromTheLibrary = warnings.Where(warning => warning.Contains(PackedLibraries.Core)).ToList();
		Assert.True(fromTheLibrary.Count == 0, string.Join(Environment.NewLine, fromTheLibrary));
	}

	/// <summary>Without the C++ tools, publishing with Native AOT ends in a linker error that doesn't name them.</summary>
	public static async Task AssertHasNativeToolsAsync(string framework)
	{
		if (OperatingSystem.IsWindows())
		{
			var installer = Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
				"Microsoft Visual Studio",
				"Installer"
			);
			// The publish looks for vswhere on the path too, where only a developer prompt has it.
			Environment.SetEnvironmentVariable("PATH", $"{Environment.GetEnvironmentVariable("PATH")};{installer}");
			string[] find =
			[
				"-latest",
				"-products",
				"*",
				"-requires",
				"Microsoft.VisualStudio.Component.VC.Tools.*",
				"-property",
				"instanceId",
			];
			Assert.True(
				(await RunAsync("vswhere", find)).Output.Trim().Length > 0,
				"Native AOT needs Visual Studio or its Build Tools with \"Desktop development with C++\", and neither is installed."
			);
			return;
		}

		// From .NET 9 on, Native AOT brings its own zlib.
		string[] zlib = framework == "net8.0" ? ["-lz"] : [];
		var link = await RunAsync("clang", ["-xc", "/dev/null", "-shared", "-o", "/dev/null", .. zlib]);
		Assert.True(
			link.ExitCode == 0,
			$"Native AOT on {framework} needs clang{(zlib.Length > 0 ? " and zlib's development files (zlib1g-dev on Ubuntu)" : "")}, and can't link with what's here. {link}"
		);
	}

	/// <summary>Asks in the folder the apps are published in, so it's the same SDK's workloads.</summary>
	public static async Task AssertHasWorkloadAsync(PackedLibraries packages, string workload)
	{
		var list = await RunAsync(PackedLibraries.Dotnet(packages.Work, "workload", "list"), TimeSpan.FromMinutes(1));
		Assert.True(
			Regex.IsMatch(list.Output, $@"^{Regex.Escape(workload)}\s", RegexOptions.Multiline),
			$"{WebAssemblyAotTests.Switch} asks for AOT compilation, which needs the {workload} workload here, and this SDK doesn't have it. {list}"
		);
	}

	public static Task<ProgramRun> RunAsync(string program, params string[] arguments) =>
		RunAsync(
			new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true },
			TimeSpan.FromMinutes(1)
		);

	private static async Task<ProgramRun> RunAsync(ProcessStartInfo start, TimeSpan limit)
	{
		using var process = new Process { StartInfo = start };
		try
		{
			process.Start();
		}
		catch (Win32Exception exception)
		{
			return new(null, "", exception.Message);
		}

		var output = process.StandardOutput.ReadToEndAsync();
		var errors = process.StandardError.ReadToEndAsync();
		using var timeout = new CancellationTokenSource(limit);
		try
		{
			await process.WaitForExitAsync(timeout.Token);
		}
		catch (OperationCanceledException)
		{
			process.Kill(entireProcessTree: true);
			return new(null, await output, $"It ran for more than {limit.TotalMinutes} minute(s). {await errors}");
		}
		return new(process.ExitCode, await output, await errors);
	}
}

/// <param name="ExitCode">Null if it didn't start or didn't end.</param>
/// <param name="Output">What it printed.</param>
/// <param name="Errors">What it printed as errors, or why there's no exit code.</param>
public sealed record ProgramRun(int? ExitCode, string Output, string Errors);
