namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>Kinds of tracking failure, each reported at most once per component type.</summary>
[Flags]
internal enum TrackingFailure
{
	Setup = 1,
	Parameters = 2,
	State = 4,
	Render = 8,
	Event = 16,
	Publish = 32,

	/// <summary>An event's handler couldn't be read. The event is still counted, under a fallback name, and tracking goes on.</summary>
	EventHandlerName = 64,

	/// <summary>A warning about the component couldn't be sent. Tracking goes on.</summary>
	PublishWarning = 128,
}
