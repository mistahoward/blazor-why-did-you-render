using System.Text.RegularExpressions;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>
/// A document's code blocks. A test takes each block it applies, and <see cref="AssertAllTaken"/> fails on any left
/// over, so a block added to the document can't go unchecked.
/// </summary>
internal sealed partial class CodeBlocks
{
	private static readonly string[] NotAppCode = ["bash", "json", "text"];

	private readonly string _document;
	private readonly List<(string Heading, string Language, string Code)> _left = [];

	public CodeBlocks(string root, string document)
	{
		_document = document;
		var text = File.ReadAllText(Path.Combine(root, document)).Replace("\r\n", "\n", StringComparison.Ordinal);
		var heading = "";
		foreach (Match match in HeadingOrBlock().Matches(text))
		{
			var language = match.Groups["language"].Value;
			if (match.Groups["heading"].Success)
				heading = match.Groups["heading"].Value;
			else if (!NotAppCode.Contains(language))
				_left.Add((heading, language, match.Groups["code"].Value));
		}
	}

	/// <summary>The next block in <paramref name="language"/> under <paramref name="heading"/>.</summary>
	public string Take(string heading, string language = "csharp")
	{
		var index = _left.FindIndex(block => block.Heading == heading && block.Language == language);
		Assert.True(index >= 0, $"{_document} has no ```{language} block left under \"{heading}\".");
		var code = _left[index].Code;
		_left.RemoveAt(index);
		return code;
	}

	public void AssertAllTaken() =>
		Assert.True(
			_left.Count == 0,
			$"{_document} has code blocks this test doesn't apply yet:\n"
				+ string.Join('\n', _left.Select(block => $"Under \"{block.Heading}\", ```{block.Language}\n{block.Code}"))
		);

	[GeneratedRegex(@"^## (?<heading>[^\n]+)$|```(?<language>[^\n]*)\n(?<code>.*?)```", RegexOptions.Singleline | RegexOptions.Multiline)]
	private static partial Regex HeadingOrBlock();
}
