using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// The browser script reads JSON the C# records write, and nothing at run time checks that the two agree: a property
/// renamed on one side is <c>undefined</c> in the script, and its line goes missing without an error. So this compares the
/// script's interfaces with what the serializer writes.
/// </summary>
public class BrowserScriptContractTests
{
	private static readonly string _script = RepositoryFiles.Read("src", "Blazor.WhyDidYouRender", "Scripts", "whydidyourender.ts");

	[Fact]
	public void The_scripts_types_are_exactly_what_dotnet_serializes()
	{
		var serialized = new SortedSet<string>(StringComparer.Ordinal);
		Describe(BrowserConsoleJsonContext.Default.BrowserBatch, serialized);

		var script = TypesInTheScript().ToList();
		var onlyInDotnet = serialized.Except(script).ToList();
		var onlyInTheScript = script.Except(serialized).ToList();
		Assert.True(
			onlyInDotnet.Count + onlyInTheScript.Count == 0,
			$"Only in .NET: {string.Join("; ", onlyInDotnet)}. Only in the script: {string.Join("; ", onlyInTheScript)}."
		);
	}

	[Fact]
	public void The_scripts_address_changes_whenever_the_script_does()
	{
		var withoutCarriageReturns = _script.Replace("\r", "");
		var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(withoutCarriageReturns)))[..12].ToLowerInvariant();

		Assert.True(
			BrowserConsoleSink.ScriptVersion == hash,
			$"whydidyourender.ts changed, so set BrowserConsoleSink.ScriptVersion to \"{hash}\"."
		);
		Assert.EndsWith($"/whydidyourender.js?v={hash}", BrowserConsoleSink.ModulePath);
	}

	/// <summary>Each property as <c>Interface.name: type</c> and each enum as <c>Enum = "A" | "B"</c>, so a failure shows which line to change.</summary>
	private static IEnumerable<string> TypesInTheScript()
	{
		var code = Regex.Replace(_script, @"/\*.*?\*/|//[^\r\n]*", "", RegexOptions.Singleline);
		var enums = Regex.Matches(code, @"^type (\w+ = .+);\r?$", RegexOptions.Multiline).Select(m => m.Groups[1].Value);
		var properties =
			from declaration in Regex.Matches(code, @"^interface (\w+) \{(.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline)
			from line in declaration.Groups[2].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
			select $"{declaration.Groups[1].Value}.{ReadProperty(line)}";
		return enums.Concat(properties);
	}

	/// <summary>Fails on a line it can't read, because skipping one would leave that property unchecked.</summary>
	private static string ReadProperty(string line)
	{
		var isProperty = Regex.IsMatch(line, @"^\w+\??: [^;]+;$");
		Assert.True(isProperty, $"Write each property in whydidyourender.ts as \"name: type;\" on one line, so it's checked: {line}");
		return line.TrimEnd(';');
	}

	private static void Describe(JsonTypeInfo type, SortedSet<string> described)
	{
		// Every value missing, so a property the serializer leaves out when it's empty shows up as optional.
		using var empty = JsonSerializer.SerializeToDocument(RuntimeHelpers.GetUninitializedObject(type.Type), type);
		foreach (var property in type.Properties)
		{
			var declared = type.Type.GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!;
			var optional = empty.RootElement.TryGetProperty(property.Name, out _) ? "" : "?";
			var typeName = NameInTypeScript(new NullabilityInfoContext().Create(declared), described);
			described.Add($"{type.Type.Name}.{property.Name}{optional}: {typeName}");
		}
	}

	private static string NameInTypeScript(NullabilityInfo declared, SortedSet<string> described)
	{
		var name = declared.ElementType is { } element
			? $"{InParenthesesIfUnion(NameInTypeScript(element, described))}[]"
			: NameInTypeScript(declared.Type, described);
		return declared.ReadState == NullabilityState.Nullable ? $"{name} | null" : name;
	}

	private static string InParenthesesIfUnion(string typeName) => typeName.Contains('|') ? $"({typeName})" : typeName;

	private static string NameInTypeScript(Type type, SortedSet<string> described)
	{
		if (type == typeof(string))
			return "string";
		if (type == typeof(int))
			return "number";
		if (type == typeof(bool))
			return "boolean";
		if (type.IsEnum)
		{
			var names = Enum.GetValues(type)
				.Cast<object>()
				.Select(v => JsonSerializer.Serialize(v, type, BrowserConsoleJsonContext.Default));
			described.Add($"{type.Name} = {string.Join(" | ", names)}");
			return type.Name;
		}

		var info = BrowserConsoleJsonContext.Default.GetTypeInfo(type);
		Assert.True(info?.Kind == JsonTypeInfoKind.Object, $"{type} has no TypeScript equivalent here yet.");
		Describe(info!, described);
		return type.Name;
	}
}
