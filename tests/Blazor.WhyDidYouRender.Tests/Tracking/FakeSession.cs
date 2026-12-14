namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A session that only has an id, for sinks under test.</summary>
internal sealed record FakeSession(string Id) : IRenderTrackingSession;
