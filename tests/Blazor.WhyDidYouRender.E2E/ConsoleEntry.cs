using System.Text;
using System.Text.Json;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// One browser console message. Playwright's <see cref="IConsoleMessage.Text"/> joins the raw arguments, so
/// <c>console.log("%c%s", style, text)</c> comes through with its format string and styles. The arguments are
/// requested while the event handler runs, because they can't be read once the page has moved on, and
/// <see cref="ShownTextAsync"/> formats them the way the browser's console shows them.
/// </summary>
public sealed class ConsoleEntry
{
	private readonly Task<IReadOnlyList<JsonElement>> _arguments;
	private readonly Lazy<Task<string>> _shownText;

	private ConsoleEntry(string type, string text, string location, Task<IReadOnlyList<JsonElement>> arguments)
	{
		Type = type;
		Text = text;
		Location = location;
		_arguments = arguments;
		_shownText = new(FormatAsync);
	}

	/// <summary>Playwright's message type: log, info, warning, error, table, startGroupCollapsed, endGroup and so on.</summary>
	public string Type { get; }

	/// <summary>The raw arguments joined by spaces, format string and styles included.</summary>
	public string Text { get; }

	public string Location { get; }

	public static ConsoleEntry From(IConsoleMessage message) =>
		new(message.Type, message.Text, message.Location, ReadArgumentsAsync(message));

	/// <summary>The text as the browser's console shows it: <c>%s</c> replaced by its argument, <c>%c</c> styles dropped.</summary>
	public Task<string> ShownTextAsync() => _shownText.Value;

	public Task<IReadOnlyList<JsonElement>> ArgumentsAsync() => _arguments;

	private async Task<string> FormatAsync()
	{
		var arguments = await _arguments;
		return arguments.Count == 0 ? Text : BrowserConsoleFormat.Apply(arguments);
	}

	private static async Task<IReadOnlyList<JsonElement>> ReadArgumentsAsync(IConsoleMessage message)
	{
		try
		{
			return await Task.WhenAll(message.Args.Select(argument => argument.JsonValueAsync<JsonElement>()));
		}
		catch (PlaywrightException)
		{
			return [];
		}
	}
}

/// <summary>A render's console group: its title and what was logged inside it, in order, as the console shows them.</summary>
public sealed record ConsoleGroup(ShownConsoleMessage Start, IReadOnlyList<ShownConsoleMessage> Body)
{
	public string Title => Start.Text;

	public IEnumerable<string> Types => Body.Select(m => m.Type);

	/// <summary>The rows of the group's table of changes, as (kind, name, before, after, note).</summary>
	public async Task<IReadOnlyList<(string Kind, string Name, string Before, string After, string Note)>> TableRowsAsync()
	{
		var table = Assert.Single(Body, m => m.Type == "table");
		var arguments = await table.Entry.ArgumentsAsync();
		Assert.True(arguments.Count > 0, "The table's rows couldn't be read from the page.");
		return
		[
			.. arguments[0]
				.EnumerateArray()
				.Select(row =>
					(
						row.GetProperty("kind").GetString()!,
						row.GetProperty("name").GetString()!,
						row.GetProperty("before").GetString()!,
						row.GetProperty("after").GetString()!,
						row.GetProperty("note").GetString()!
					)
				),
		];
	}
}

public sealed record ShownConsoleMessage(string Type, string Text, ConsoleEntry Entry);

/// <summary>The browser console's format string rules, for the specifiers the library's script uses and a few more.</summary>
public static class BrowserConsoleFormat
{
	public static string Apply(IReadOnlyList<JsonElement> arguments)
	{
		var isFormatString = arguments[0].ValueKind == JsonValueKind.String;
		if (!isFormatString)
			return string.Join(" ", arguments.Select(AsText));

		var format = arguments[0].GetString()!;
		var next = 1;
		var shown = new StringBuilder();
		for (var i = 0; i < format.Length; i++)
		{
			var isSpecifier = format[i] == '%' && i + 1 < format.Length;
			if (!isSpecifier)
			{
				shown.Append(format[i]);
				continue;
			}

			var specifier = format[++i];
			switch (specifier)
			{
				case '%':
					shown.Append('%');
					break;
				case 'c':
					next++;
					break;
				case 's' or 'd' or 'i' or 'f' or 'o' or 'O' when next < arguments.Count:
					shown.Append(AsText(arguments[next++]));
					break;
				default:
					shown.Append('%').Append(specifier);
					break;
			}
		}

		for (; next < arguments.Count; next++)
			shown.Append(' ').Append(AsText(arguments[next]));
		return shown.ToString();
	}

	private static string AsText(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
}
