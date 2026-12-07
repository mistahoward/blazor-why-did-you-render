namespace Blazor.WhyDidYouRender.Tests;

/// <summary>Files from the repository the tests were built in, for tests that check the docs against the code.</summary>
internal static class RepositoryFiles
{
	public static string Root { get; } = FindRoot();

	public static string Read(params string[] pathFromRoot) => File.ReadAllText(Path.Combine([Root, .. pathFromRoot]));

	private static string FindRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
			if (File.Exists(Path.Combine(directory.FullName, "Blazor.WhyDidYouRender.sln")))
				return directory.FullName;
		throw new DirectoryNotFoundException($"No Blazor.WhyDidYouRender.sln above {AppContext.BaseDirectory}.");
	}
}
