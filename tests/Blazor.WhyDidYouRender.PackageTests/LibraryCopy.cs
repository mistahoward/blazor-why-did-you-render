using static Blazor.WhyDidYouRender.PackageTests.PackedLibraries;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>The library's project in a temporary folder, so tests can change and build it without touching the repository.</summary>
public sealed class LibraryCopy : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("wdyr-library-").FullName;

	public LibraryCopy()
	{
		var repository = RepositoryRoot();
		var source = Path.Combine(repository, "src");
		var library = Path.Combine(source, Core);
		string[] buildFolders = ["bin", "obj", "wwwroot"];

		// The files next to the solution and in src/ hold the shared settings. In a worktree, .git is a file too.
		var shared = Directory.EnumerateFiles(repository).Concat(Directory.EnumerateFiles(source));
		var own = Directory
			.EnumerateDirectories(library)
			.Where(folder => !buildFolders.Contains(Path.GetFileName(folder)))
			.SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
			.Concat(Directory.EnumerateFiles(library));
		foreach (var file in shared.Concat(own).Where(file => Path.GetFileName(file) != ".git"))
		{
			var copy = Path.Combine(_root, Path.GetRelativePath(repository, file));
			Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
			File.Copy(file, copy);
		}
		Directory.CreateDirectory(PathTo("wwwroot"));
	}

	public string PathTo(string file) => Path.Combine(_root, "src", Core, file);

	/// <summary>Runs `dotnet` on the copy, for net10.0 only: the framework whose build compiles the script.</summary>
	public Task RunAsync(string command, params string[] options) =>
		DotnetAsync(PathTo(""), [command, "-c", "Release", "-p:TargetFrameworks=net10.0", .. options]);

	public void Dispose() => TryDelete(_root);
}
