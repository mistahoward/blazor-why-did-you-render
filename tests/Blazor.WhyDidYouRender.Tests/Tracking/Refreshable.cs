using Blazor.WhyDidYouRender.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// A tracked component that a test can ask to render again. It has no state of its own. Each test class derives its own
/// types: a failure is reported once per component type, so tests that shared one would depend on their order.
/// </summary>
internal abstract class Refreshable : TrackedComponentBase
{
	public void Refresh() => StateHasChanged();
}
