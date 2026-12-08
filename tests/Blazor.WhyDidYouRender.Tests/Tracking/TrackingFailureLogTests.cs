using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Log 1100 says whether the instance that failed is still tracked. For each kind of failure a test can cause, that's
/// checked against a real tracker and session: the instance renders again, and that render is published or it isn't.
/// Setup fails before the first tracked render, so <see cref="CatalogBuildTests"/> checks that one.
/// </summary>
public class TrackingFailureLogTests
{
	private const string StillTracked = "That instance is still tracked.";
	private const string NoLongerTracked = "That instance is no longer tracked.";

	/// <summary>The kinds the tracker carries on after. It stops tracking the instance after any other.</summary>
	private static readonly string[] _kindsItCarriesOnAfter = ["State", "EventHandlerName", "PublishWarning"];

	public static TheoryData<string> EveryKind => [.. Enum.GetNames<TrackingFailure>()];

	[Fact]
	public Task A_field_that_cannot_be_read() =>
		AssertLogMatchesWhatHappensNext<UnreadableField>(
			"State",
			async (cut, _) =>
			{
				cut.Instance.IsTitleBroken = true;
				await cut.InvokeAsync(cut.Instance.Refresh);
			}
		);

	[Fact]
	public Task An_event_handler_whose_name_cannot_be_read() =>
		AssertLogMatchesWhatHappensNext<UnnamedHandler>(
			"EventHandlerName",
			(cut, _) => ClickWithHandlerFailure(cut, new MissingFieldException("EventCallbackWorkItem", "_delegate"))
		);

	[Fact]
	public Task An_event_that_cannot_be_recorded() =>
		AssertLogMatchesWhatHappensNext<BrokenEvent>(
			"Event",
			(cut, _) => ClickWithHandlerFailure(cut, new InvalidOperationException("not a missing field"))
		);

	[Fact]
	public Task Parameters_that_cannot_be_read() =>
		AssertLogMatchesWhatHappensNext<ExpiredParameters>(
			"Parameters",
			(cut, _) => cut.InvokeAsync(cut.Instance.SetParametersButTrackExpiredOnes)
		);

	[Fact]
	public Task A_render_that_cannot_be_recorded() =>
		AssertLogMatchesWhatHappensNext<BrokenRender>(
			"Render",
			async (cut, _) =>
			{
				cut.Instance.Clock.IsBroken = true;
				await cut.InvokeAsync(cut.Instance.Refresh);
				cut.Instance.Clock.IsBroken = false;
			}
		);

	[Fact]
	public Task A_render_that_cannot_be_sent() => AssertLogMatchesWhatHappensNext<UnsentRender>("Publish", RenderWithoutSending);

	[Fact]
	public Task A_warning_that_cannot_be_sent() => AssertLogMatchesWhatHappensNext<UnsentWarning>("PublishWarning", WarnWithoutSending);

	[Fact]
	public async Task A_warning_that_cannot_be_sent_does_not_hide_a_later_render_that_cannot_be()
	{
		using var bunit = CreateApp(out var output, out var logs);
		var cut = bunit.Render<UnsentWarningThenRender>();

		await WarnWithoutSending(cut, output);
		await RenderWithoutSending(cut, output);

		Assert.Equal(["PublishWarning", "Publish"], FailuresIn(logs).Select(r => r.GetStructuredStateValue("Failure")));
	}

	/// <summary>Covers every kind there is, so a new one fails here until someone decides what the log says about it.</summary>
	[Theory]
	[MemberData(nameof(EveryKind))]
	public void Every_kind_of_failure_says_whether_the_instance_is_still_tracked(string kind)
	{
		using var bunit = CreateApp(out _, out var logs);
		var session = bunit.Services.GetRequiredService<IRenderTrackingContext>();

		session.ReportFailure(Enum.Parse<TrackingFailure>(kind), typeof(Probe), new InvalidOperationException("boom"));

		var outcome = _kindsItCarriesOnAfter.Contains(kind) ? StillTracked : NoLongerTracked;
		Assert.Equal(
			$"WhyDidYouRender hit a failure ({kind}) while tracking an instance of Probe. {outcome}",
			Assert.Single(FailuresIn(logs)).Message
		);
	}

	private static async Task AssertLogMatchesWhatHappensNext<TProbe>(
		string kind,
		Func<IRenderedComponent<TProbe>, RecordingOutput, Task> causeFailure
	)
		where TProbe : Probe
	{
		using var bunit = CreateApp(out var output, out var logs);
		var cut = bunit.Render<TProbe>();
		Assert.Equal(1, output.Renders);

		await causeFailure(cut, output);
		var rendersBefore = output.Renders;
		await cut.InvokeAsync(cut.Instance.Refresh);
		var isStillTracked = output.Renders > rendersBefore;

		var failure = Assert.Single(FailuresIn(logs));
		Assert.Equal(kind, failure.GetStructuredStateValue("Failure"));
		Assert.Equal(typeof(TProbe).Name, failure.GetStructuredStateValue("Component"));
		Assert.EndsWith(isStillTracked ? StillTracked : NoLongerTracked, failure.Message);
	}

	private static Task ClickWithHandlerFailure<TProbe>(IRenderedComponent<TProbe> cut, Exception exception)
		where TProbe : Probe
	{
		cut.Instance.HandlerFailure = exception;
		return cut.Find("button").ClickAsync(new MouseEventArgs());
	}

	private static async Task RenderWithoutSending<TProbe>(IRenderedComponent<TProbe> cut, RecordingOutput output)
		where TProbe : Probe
	{
		output.IsBroken = true;
		await cut.InvokeAsync(cut.Instance.Refresh);
		output.IsBroken = false;
	}

	private static async Task WarnWithoutSending<TProbe>(IRenderedComponent<TProbe> cut, RecordingOutput output)
		where TProbe : Probe
	{
		output.IsBroken = true;
		await Task.Run(cut.Instance.Tracker.BeforeStateHasChanged);
		// The warning is posted to the renderer's thread; work queued after it runs once it has been tried.
		await cut.InvokeAsync(() => { });
		output.IsBroken = false;
	}

	private static BunitContext CreateApp(out RecordingOutput output, out FakeLogCollector logs)
	{
		output = new RecordingOutput();
		(var loggerFactory, logs) = CollectedLogs.Create();
		var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		bunit.Services.AddSingleton(loggerFactory);
		bunit.Services.AddSingleton<IRenderEventSink>(output);
		return bunit;
	}

	private static FakeLogRecord[] FailuresIn(FakeLogCollector logs) => [.. logs.GetSnapshot().Where(r => r.Id.Id == 1100)];

	/// <summary>
	/// Counts renders. Broken, it throws before anything is written, which the session doesn't catch, so the failure
	/// reaches the tracker.
	/// </summary>
	private sealed class RecordingOutput : IRenderEventSink
	{
		public int Renders { get; private set; }

		public bool IsBroken { get; set; }

		public string Name => "recording";

		public bool IsEnabled(TrackingOptions options) => IsBroken ? throw new InvalidOperationException("output down") : true;

		public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options) => Renders++;

		public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options) { }
	}

	private sealed class BreakableClock : TimeProvider
	{
		public bool IsBroken { get; set; }

		public override long GetTimestamp() => IsBroken ? throw new InvalidOperationException("clock down") : base.GetTimestamp();
	}

	// A failure is logged once per component type, so each test has its own.
	private sealed class UnreadableField : Probe;

	private sealed class UnnamedHandler : Probe;

	private sealed class BrokenEvent : Probe;

	private sealed class ExpiredParameters : Probe;

	private sealed class BrokenRender : Probe;

	private sealed class UnsentRender : Probe;

	private sealed class UnsentWarning : Probe;

	private sealed class UnsentWarningThenRender : Probe;

	/// <summary>Hosts a tracker, with a way to make each part of it fail.</summary>
	private abstract class Probe : ComponentBase, IHandleEvent
	{
		private ParameterView? _firstParameters;

		protected Probe() => Tracker = ComponentRenderTracker.Attach(this, Clock);

		public ComponentRenderTracker Tracker { get; }

		public BreakableClock Clock { get; } = new();

		public Exception? HandlerFailure { get; set; }

		[IgnoreState]
		public bool IsTitleBroken { get; set; }

		[TrackState]
		public string Title => IsTitleBroken ? throw new InvalidOperationException("no title") : "title";

		[Inject]
		private IServiceProvider Services { get; set; } = default!;

		public void Refresh() => StateHasChanged();

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_firstParameters ??= parameters;
			Tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		/// <summary>Blazor throws when a <see cref="ParameterView"/> is read after the render it came from.</summary>
		public Task SetParametersButTrackExpiredOnes()
		{
			Tracker.OnSetParameters(_firstParameters!.Value, Services);
			return base.SetParametersAsync(ParameterView.Empty);
		}

		Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? arg)
		{
			Tracker.OnEvent(callback, arg, isAfterAwait: false, (ref EventCallbackWorkItem _) => throw HandlerFailure!);
			var task = callback.InvokeAsync(arg);
			StateHasChanged();
			return task;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => { }));
			builder.CloseElement();
		}
	}
}
