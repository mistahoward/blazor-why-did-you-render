using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Blazor.WhyDidYouRender.Configuration;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tracking;

internal enum RenderSeverity
{
	Info,

	/// <summary>An avoidable or frequent render: worth looking at.</summary>
	Warning,
}

/// <summary>One change shown under a render: a parameter or a tracked field, with before and after as text.</summary>
internal sealed record ChangeView(string Kind, string Name, string Previous, string Current, string? Note);

/// <summary>
/// A render as people read it. Every output draws from this, so the wording lives in one place:
/// <see cref="Headline"/> and <see cref="Details"/> make the log line, and the browser console lays out
/// the same pieces as a group.
/// </summary>
/// <remarks>
/// Each piece is worded when the output reads it, so nobody pays for one the output doesn't show. Read what you need on
/// the render thread, and never keep the view: it holds live values, and wording a change calls their own <c>ToString</c>.
/// </remarks>
internal sealed class RenderEventView(RenderEvent render, TrackingOptions options)
{
	private List<string>? _triggers;
	private List<ChangeView>? _changes;

	public string Title => $"{render.ComponentName} {RenderEventFormatter.RenderNumberLabel}{render.RenderNumber}";

	public RenderSeverity Severity => RenderEventFormatter.SeverityOf(render);

	public string Verdict =>
		render.Verdict switch
		{
			RenderVerdict.FirstRender => "first render",
			RenderVerdict.Necessary => "necessary",
			RenderVerdict.Avoidable => "avoidable",
			_ => "can't tell",
		};

	public string Headline => RenderEventFormatter.Explain(render);

	public IReadOnlyList<string> Triggers => _triggers ??= RenderEventFormatter.DescribeTriggers(render);

	public IReadOnlyList<ChangeView> Changes =>
		_changes ??= RenderEventFormatter.DescribeChanges(render).Take(options.MaxChangesListed).ToList();

	public int ChangesNotListed => RenderEventFormatter.CountChanges(render) - Changes.Count;

	public string? Tip => RenderEventFormatter.Tip(render);

	public string? Duration =>
		render.Duration is { } elapsed ? string.Create(CultureInfo.InvariantCulture, $"{elapsed.TotalMilliseconds:0.##} ms") : null;

	public string? Frequency => render.IsFrequent ? $"frequent: {render.RendersInLastSecond} renders in the last second" : null;

	public string Details => RenderEventFormatter.BuildDetails(this, options.Verbosity);
}

/// <summary>A warning as people read it: which component did what, and what to do about it.</summary>
internal sealed record TrackingWarningView(string Component, string Problem, string Advice)
{
	public string Title => $"{Component} {Problem}";
}

/// <summary>Turns a <see cref="RenderEvent"/> into a <see cref="RenderEventView"/>, and a warning into a <see cref="TrackingWarningView"/>.</summary>
internal static class RenderEventFormatter
{
	/// <summary>In the browser console, what comes before the list of what asked for a render.</summary>
	public const string TriggersLabel = "Asked for by:";

	/// <summary>In the browser console, what comes before a tip.</summary>
	public const string TipLabel = "Tip:";

	/// <summary>In the browser console, what comes before the error when the script couldn't draw something.</summary>
	public const string FailureNote = "A render or warning couldn't be shown in full:";

	/// <summary>What comes between the component's name and the render's number, here and in the log's message template.</summary>
	public const string RenderNumberLabel = "render #";

	/// <summary>A constant because the log's message template has it too: a template can't take it as a field without changing.</summary>
	public const string OffRendererThreadProblem = "called StateHasChanged from a background thread";

	private const int MaxValueLength = 80;

	private const string ComparableValues =
		"simple values, sealed immutable records, or plain collections of those marked [TrackState(TrackCollectionContents = true)]";

	/// <summary>On its own, so an output can tell whether anyone will see a render before it formats it.</summary>
	public static RenderSeverity SeverityOf(RenderEvent render) =>
		render.Verdict == RenderVerdict.Avoidable || render.IsFrequent ? RenderSeverity.Warning : RenderSeverity.Info;

	public static RenderEventView Format(RenderEvent render, TrackingOptions options) => new(render, options);

	public static TrackingWarningView FormatWarning(TrackingWarning warning) =>
		warning.Kind switch
		{
			TrackingWarningKind.StateHasChangedOffRendererThread => new(
				warning.ComponentName,
				OffRendererThreadProblem,
				"Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: "
					+ "called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued."
			),
			_ => new(warning.ComponentName, "got a warning", $"Its kind is {warning.Kind}."),
		};

	/// <summary>What the browser console shows after the verdict: how long the render took, and whether it's frequent.</summary>
	public static string? FormatTiming(RenderEventView view)
	{
		var parts = new[] { view.Duration, view.Frequency }.Where(part => part is not null).ToList();
		return parts.Count == 0 ? null : $"({string.Join(", ", parts)})";
	}

	/// <summary>What the browser console shows under the table, or instead of it when the limit is 0. Null when every change is listed.</summary>
	public static string? FormatMoreChanges(RenderEventView view) =>
		view.ChangesNotListed switch
		{
			0 => null,
			var count when view.Changes.Count == 0 => FormatNoneListed(count),
			var count => $"…and {count} more",
		};

	/// <summary>Doesn't call them changes: an unchanged parameter and one that can't be compared have a row too.</summary>
	private static string FormatNoneListed(int count) =>
		count == 1 ? "1 parameter or field not listed" : $"{count} parameters or fields not listed";

	public static string FormatSession(string sessionId, string? rendererName) =>
		string.IsNullOrEmpty(rendererName) ? $"session {sessionId}" : $"session {sessionId} · {rendererName}";

	public static string FormatDropped(int count) =>
		$"{count} message(s) weren't shown: the browser couldn't be reached, or too many arrived at once.";

	/// <summary>
	/// Formats a captured value for output, escaped so it stays on one line, and cut short if it's long. Every value
	/// goes through here, because any of them can hold text a visitor typed. The only user code it calls is
	/// <c>ToString</c>: an <see cref="IFormattable"/>'s, or an immutable type's own (a record's reads its properties).
	/// If that throws, the value prints as its type's name.
	/// </summary>
	public static string FormatValue(object? value)
	{
		var isQuoted = value is string;
		var text = value switch
		{
			null => "null",
			string s => s,
			_ => DescribeOrTypeName(value),
		};
		var lengthInQuotes = text.Length + (isQuoted ? 2 : 0);
		var isShownAsIs = lengthInQuotes <= MaxValueLength && !HasCharacterToEscape(text, isQuoted);
		if (isShownAsIs)
			return isQuoted ? $"\"{text}\"" : text;

		return EscapeAndShorten(text, isQuoted);
	}

	private static bool HasCharacterToEscape(string text, bool isQuoted)
	{
		foreach (var character in text)
		{
			if (NeedsEscape(character, isQuoted))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Characters that could start a new line, drive a terminal or reorder how the line reads. The backslash, so a typed
	/// <c>\n</c> and a real line break never look the same. And a quote inside quotes, which would look like the value's end.
	/// </summary>
	private static bool NeedsEscape(char character, bool isQuoted) =>
		char.IsControl(character)
		|| char.IsSurrogate(character)
		|| character is '\\' or '\u061c' or '\u200e' or '\u200f' or (>= '\u2028' and <= '\u202e') or (>= '\u2066' and <= '\u2069')
		|| (isQuoted && character == '"');

	/// <summary>Counts each escape at its full length, and keeps or drops it whole, like a surrogate pair.</summary>
	private static string EscapeAndShorten(string text, bool isQuoted)
	{
		var shown = new StringBuilder(MaxValueLength);
		var lengthBeforeEllipsis = 0;
		foreach (var piece in SplitAndEscape(text, isQuoted))
		{
			if (shown.Length + piece.Length > MaxValueLength)
			{
				shown.Length = lengthBeforeEllipsis;
				return shown.Append('…').ToString();
			}

			shown.Append(piece);
			if (shown.Length < MaxValueLength)
				lengthBeforeEllipsis = shown.Length;
		}

		return shown.ToString();
	}

	private static IEnumerable<string> SplitAndEscape(string text, bool isQuoted)
	{
		if (isQuoted)
			yield return "\"";

		for (var i = 0; i < text.Length; i++)
		{
			if (char.IsSurrogatePair(text, i))
				yield return text.Substring(i++, 2);
			else
				yield return NeedsEscape(text[i], isQuoted) ? Escape(text[i]) : text[i].ToString();
		}

		if (isQuoted)
			yield return "\"";
	}

	private static string Escape(char character) =>
		character switch
		{
			'\r' => "\\r",
			'\n' => "\\n",
			'\t' => "\\t",
			'\\' => "\\\\",
			'"' => "\\\"",
			_ => $"\\u{(int)character:x4}",
		};

	private static string DescribeOrTypeName(object value)
	{
		try
		{
			// A user's ToString can return null, whatever its signature says.
			return Describe(value) ?? "";
		}
		catch (Exception)
		{
			return $"({TypeNames.Of(value.GetType())})";
		}
	}

	private static string? Describe(object value) =>
		value switch
		{
			Type type => TypeNames.Of(type),
			CollectionSnapshot snapshot => $"[{snapshot.Count} item{(snapshot.Count == 1 ? "" : "s")}]",
			Delegate handler => handler.Method.Name.StartsWith('<') ? "(lambda)" : handler.Method.Name,
			IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
			bool b => b ? "true" : "false",
			_ when ValueComparer.IsImmutable(value.GetType()) && HasOwnToString(value.GetType()) => value.ToString(),
			_ => $"({TypeNames.Of(value.GetType())})",
		};

	public static string Explain(RenderEvent render) =>
		render.Verdict switch
		{
			RenderVerdict.FirstRender => "the baseline later renders are compared with",
			RenderVerdict.Necessary when render.Reason == RenderReason.Intentional =>
				"asked for with StateHasChangedIntentionally, so it isn't judged",
			RenderVerdict.Necessary => $"{JoinNames(ChangedNames(render))} changed",
			RenderVerdict.Avoidable when render.Reason == RenderReason.ParametersUnchanged =>
				"the parent re-rendered and passed the same values",
			RenderVerdict.Avoidable => "nothing it tracks changed since the last render",
			_ => render.Reason switch
			{
				RenderReason.NoObservedTrigger =>
					"nothing WhyDidYouRender can see asked for it (Blazor itself, Hot Reload, or an event on a hosted tracker)",
				RenderReason.LifecycleContinuation => "an async lifecycle method is running or has just finished",
				RenderReason.ParameterCannotBeCompared => $"{JoinNames(UncomparableParameters(render))} can't be compared",
				RenderReason.UnobservedState =>
					$"it can't see inside {JoinNames(render.UnobservedFields.Concat(render.UnobservedServices))}",
				RenderReason.DetectionDisabled => "avoidable-render detection is off",
				RenderReason.ParametersNotTracked => "parameter tracking is off, so it can't see whether a parameter changed",
				_ => "no reason recorded",
			},
		};

	public static string? Tip(RenderEvent render) =>
		(render.Verdict, render.Reason) switch
		{
			(RenderVerdict.Avoidable, RenderReason.ParametersUnchanged) =>
				"When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.",
			(RenderVerdict.Avoidable, _) when render.Triggers.StateHasChangedCalls > 0 =>
				"Only call StateHasChanged when something changed. Event handlers re-render on their own, so they don't need it.",
			(RenderVerdict.Avoidable, _) =>
				"The event handler didn't change anything this component shows. Blazor re-renders after every event a component handles; override ShouldRender if that's expensive.",
			(RenderVerdict.Undetermined, RenderReason.UnobservedState) => UnobservedStateTip(render),
			(RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared) => UncomparableParameterTip(render),
			_ => null,
		};

	private static string? UncomparableParameterTip(RenderEvent render)
	{
		var uncomparable = render.Triggers.Parameters.Where(p => p.Kind == ParameterChangeKind.CannotCompare).ToList();
		if (uncomparable.All(p => p.Current is Expression))
			return "An expression, like the ValueExpression that @bind-Value passes, can't be compared. If this component doesn't use it, remove the parameter: @bind-Value only passes one to a component that has it.";

		// One that can't be passed another way keeps the verdict at "can't tell", whatever is done about the others.
		return uncomparable.All(p => p.Current is Expression || CanBePassedAnotherWay(p))
			? $"Pass what this component shows as {ComparableValues}."
			: null;
	}

	/// <summary>
	/// Not for a fragment, a handler or captured attributes, which mostly hold handlers. Nor where the type isn't the
	/// problem: there's no previous value when no property holds the parameter, and an immutable one's <c>Equals</c> threw.
	/// </summary>
	private static bool CanBePassedAnotherWay(ParameterChange parameter) =>
		parameter is { Previous: not null, Current: not (null or Delegate or IReadOnlyDictionary<string, object?>) }
		&& !ParameterDiff.IsEventCallback(parameter.Current.GetType())
		&& IsKnownToChangeInPlace(parameter.Current.GetType());

	/// <summary>False for a type whose fields can't be read, which can be why the parameter wasn't compared in the first place.</summary>
	private static bool IsKnownToChangeInPlace(Type type)
	{
		try
		{
			return ValueComparer.LoadFailureOf(type) is null && !ValueComparer.CannotChangeInPlace(type);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string? UnobservedStateTip(RenderEvent render)
	{
		var attributes = render.UnseenCapturedAttributes;
		const string MarkIt = "doesn't change what this component shows, mark it [IgnoreState]";
		const string OnAService = "on its [Inject] property (an @inject line can't take it) or its primary constructor parameter.";
		var showInstead =
			$"{(attributes is null ? "Keep" : $"Apart from {attributes}, keep")} what the component shows in {ComparableValues}.";
		var ownedService = OwnsAService(render.ComponentType)
			? " For the one OwningComponentBase<TService> owns, inherit OwningComponentBase instead and keep the service in a marked field."
			: "";
		return (render.UnobservedFields.Any(name => name != attributes), render.UnobservedServices.Count > 0) switch
		{
			(true, true) => $"If a field, property or service {MarkIt}, a service {OnAService}{ownedService} {showInstead}",
			(false, true) => $"If a service {MarkIt}, {OnAService}{ownedService}",
			(true, false) => $"If a field or property {MarkIt}. {showInstead}",
			_ => CapturedAttributesTip(render),
		};
	}

	/// <summary>Only for the component's own renders: [IgnoreState] leaves captured attributes in for the ones its parent asks for.</summary>
	private static string? CapturedAttributesTip(RenderEvent render) =>
		render.UnseenCapturedAttributes is { } attributes && !render.Triggers.ParametersSet
			? $"If nothing in {attributes} changes unless the parent passes new attributes, mark that property [IgnoreState]."
			: null;

	/// <summary>Whether Blazor declares the property that holds the component's service, where nobody can put an attribute.</summary>
	private static bool OwnsAService(Type componentType)
	{
		for (var type = componentType; type is not null; type = type.BaseType)
		{
			if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(OwningComponentBase<>))
				return true;
		}

		return false;
	}

	public static List<string> DescribeTriggers(RenderEvent render)
	{
		var triggers = new List<string>();
		var triggerSet = render.Triggers;
		if (triggerSet.ParametersSet)
			triggers.Add(triggerSet.Parameters.Count == 0 ? "parameters set" : $"parameters set ({triggerSet.Parameters.Count})");
		triggers.AddRange(triggerSet.Events.Select(name => $"event: {name}"));
		var calls = triggerSet.StateHasChangedCalls;
		var viaInvokeAsync = Math.Min(triggerSet.StateHasChangedViaInvokeAsync, calls);
		var whereFrom =
			viaInvokeAsync == 0 ? ""
			: viaInvokeAsync == calls ? " (via InvokeAsync)"
			: $" ({viaInvokeAsync} via InvokeAsync)";
		if (calls == 1)
			triggers.Add($"StateHasChanged{whereFrom}");
		else if (calls > 1)
			triggers.Add($"{calls} StateHasChanged → 1 render{whereFrom}");
		if (triggerSet.IsIntentional)
			triggers.Add("marked intentional");
		if (triggerSet.IsLifecycleContinuation)
			triggers.Add("async lifecycle");
		return triggers;
	}

	/// <summary>
	/// The rows that explain most come first, so the limit on rows cuts the ones that explain least. A row is worded as
	/// it's read, so the ones past the limit never are.
	/// </summary>
	public static IEnumerable<ChangeView> DescribeChanges(RenderEvent render)
	{
		var parameters = ParametersWithARow(render).ToList();
		IEnumerable<ChangeView> RowsFor(ParameterChangeKind kind, string? note) =>
			parameters.Where(p => p.Kind == kind).Select(p => DescribeParameter(p, note));

		return RowsFor(ParameterChangeKind.Changed, null)
			.Concat(render.StateChanges.Select(DescribeField))
			.Concat(RowsFor(ParameterChangeKind.CannotCompare, "can't compare"))
			.Concat(RowsFor(ParameterChangeKind.EqualValue, "new instance, equal value"))
			.Concat(RowsFor(ParameterChangeKind.Unchanged, "unchanged"));
	}

	/// <summary>How many rows <see cref="DescribeChanges"/> has, without wording any.</summary>
	public static int CountChanges(RenderEvent render) => ParametersWithARow(render).Count() + render.StateChanges.Count;

	/// <summary>Where the parent passed back what the component had already assigned, the state row shows the real change.</summary>
	private static IEnumerable<ParameterChange> ParametersWithARow(RenderEvent render)
	{
		var assignedByTheComponent = render
			.StateChanges.Where(c => c.IsParameter)
			.Select(c => c.Name)
			.ToHashSet(StringComparer.OrdinalIgnoreCase);
		return render.Triggers.Parameters.Where(p => !assignedByTheComponent.Contains(p.Name));
	}

	private static ChangeView DescribeParameter(ParameterChange parameter, string? note) =>
		new(
			parameter.IsCascading ? "cascading" : "parameter",
			parameter.Name,
			FormatValue(parameter.Previous),
			FormatValue(parameter.Current),
			note
		);

	private static ChangeView DescribeField(FieldChange field)
	{
		var (kind, note) = field.IsParameter ? ("parameter", "set by the component") : ("state", null);
		return new(kind, field.Name, FormatValue(field.Previous), FormatValue(field.Current), note);
	}

	public static string BuildDetails(RenderEventView view, TrackingVerbosity verbosity)
	{
		if (verbosity == TrackingVerbosity.Minimal)
			return "";

		var parts = new List<string> { $" — {view.Headline}" };
		if (view.Triggers.Count > 0)
			parts.Add($" [{string.Join(", ", view.Triggers)}]");
		if (view.Duration is not null)
			parts.Add($" ({view.Duration})");
		if (view.Frequency is not null)
			parts.Add($" {view.Frequency}");

		if (verbosity != TrackingVerbosity.Verbose)
			return string.Concat(parts);

		if (view.Changes.Count > 0)
		{
			var listed = view.Changes.Select(c => $"{c.Name}: {c.Previous} → {c.Current}{(c.Note is null ? "" : $" ({c.Note})")}");
			var more = view.ChangesNotListed > 0 ? $" and {view.ChangesNotListed} more" : "";
			parts.Add($"; {string.Join(", ", listed)}{more}");
		}
		else if (view.ChangesNotListed > 0)
		{
			parts.Add($"; {FormatNoneListed(view.ChangesNotListed)}");
		}

		return string.Concat(parts);
	}

	private static IEnumerable<string> ChangedNames(RenderEvent render) =>
		render
			.Triggers.Parameters.Where(p => p.Kind == ParameterChangeKind.Changed)
			.Select(p => p.Name)
			.Concat(render.StateChanges.Select(s => s.Name));

	private static IEnumerable<string> UncomparableParameters(RenderEvent render) =>
		render.Triggers.Parameters.Where(p => p.Kind == ParameterChangeKind.CannotCompare).Select(p => p.Name);

	private static string JoinNames(IEnumerable<string> names)
	{
		var list = names.ToList();
		return list.Count switch
		{
			0 => "nothing",
			1 => list[0],
			2 => $"{list[0]} and {list[1]}",
			_ => $"{string.Join(", ", list.Take(list.Count - 1))} and {list[^1]}",
		};
	}

	/// <summary>Records and types that override <c>ToString</c> say something useful; the default just repeats the full type name.</summary>
	[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
		"Trimming",
		"IL2070",
		Justification = "FormatValue calls ToString, so the trimmer keeps the override of every class that's created. No verdict depends on it."
	)]
	private static bool HasOwnToString(Type type)
	{
		var toString = type.GetMethod(nameof(ToString), genericParameterCount: 0, Type.EmptyTypes);
		return toString is not null && toString.DeclaringType != typeof(object) && toString.DeclaringType != typeof(ValueType);
	}
}
