using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Builds RenderEvents for output tests without rendering anything.</summary>
internal static class Renders
{
	public static RenderEvent Create(
		RenderVerdict verdict = RenderVerdict.Necessary,
		RenderReason reason = RenderReason.None,
		RenderTriggers? triggers = null,
		IReadOnlyList<FieldChange>? stateChanges = null,
		IReadOnlyList<string>? unobserved = null,
		TimeSpan? duration = null,
		bool isFrequent = false,
		int rendersInLastSecond = 1
	) =>
		new(
			typeof(Renders),
			"Counter",
			3,
			verdict,
			reason,
			triggers ?? RenderTriggers.None,
			stateChanges ?? [],
			unobserved ?? [],
			duration,
			rendersInLastSecond,
			isFrequent,
			null,
			DateTimeOffset.UtcNow
		);

	public static RenderTriggers Event(string name, int stateHasChangedCalls = 0) => new(false, [], [name], stateHasChangedCalls, false);
}
