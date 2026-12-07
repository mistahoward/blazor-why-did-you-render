using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Include and exclude lists of component names and namespaces, with <c>*</c> wildcards, matched
/// case-insensitively. Patterns are compiled once, and each component type's answer is cached.
/// Exclusions win; an include list, when given, must match.
/// </summary>
internal sealed class ComponentFilter
{
	private readonly Regex[] _includeNames;
	private readonly Regex[] _excludeNames;
	private readonly Regex[] _includeNamespaces;
	private readonly Regex[] _excludeNamespaces;
	private readonly bool _namePatternsMatchFullNames;
	private readonly ConditionalWeakTable<Type, StrongBox<bool>> _decisionByType = new();

	// Made once, so a cached answer costs no allocation: a lambda that calls Decide would capture this on every call.
	private readonly ConditionalWeakTable<Type, StrongBox<bool>>.CreateValueCallback _decide;

	/// <param name="includeNames">Component names that must match, if any are given.</param>
	/// <param name="excludeNames">Component names never tracked.</param>
	/// <param name="includeNamespaces">Patterns over the full type name that must match, if any are given.</param>
	/// <param name="excludeNamespaces">Patterns over the full type name never tracked.</param>
	/// <param name="namePatternsMatchFullNames">Also match name patterns against the full type name, as the state-tracking lists do.</param>
	public ComponentFilter(
		IEnumerable<string>? includeNames,
		IEnumerable<string>? excludeNames,
		IEnumerable<string>? includeNamespaces = null,
		IEnumerable<string>? excludeNamespaces = null,
		bool namePatternsMatchFullNames = false
	)
	{
		_includeNames = Compile(includeNames);
		_excludeNames = Compile(excludeNames);
		_includeNamespaces = Compile(includeNamespaces);
		_excludeNamespaces = Compile(excludeNamespaces);
		_namePatternsMatchFullNames = namePatternsMatchFullNames;
		_decide = type => new(Decide(type));
	}

	/// <summary>A filter that lets every component through.</summary>
	public static ComponentFilter All { get; } = new(null, null);

	public bool Allows(Type componentType) => _decisionByType.GetValue(componentType, _decide).Value;

	private bool Decide(Type componentType)
	{
		var name = componentType.Name;
		var fullName = componentType.FullName ?? name;

		bool MatchesName(Regex pattern) => pattern.IsMatch(name) || (_namePatternsMatchFullNames && pattern.IsMatch(fullName));

		var isExcluded = _excludeNamespaces.Any(p => p.IsMatch(fullName)) || _excludeNames.Any(MatchesName);
		if (isExcluded)
			return false;

		var isOutsideIncludedNamespaces = _includeNamespaces.Length > 0 && !_includeNamespaces.Any(p => p.IsMatch(fullName));
		var isOutsideIncludedNames = _includeNames.Length > 0 && !_includeNames.Any(MatchesName);
		return !isOutsideIncludedNamespaces && !isOutsideIncludedNames;
	}

	private static Regex[] Compile(IEnumerable<string>? patterns) =>
		patterns is null
			? []
			:
			[
				.. patterns
					.Where(p => !string.IsNullOrWhiteSpace(p))
					.Select(p => new Regex(
						"^" + Regex.Escape(p.Trim()).Replace("\\*", ".*", StringComparison.Ordinal) + "$",
						RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
					)),
			];
}
