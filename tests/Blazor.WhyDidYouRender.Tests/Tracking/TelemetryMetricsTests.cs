using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>MetricCollector is a MeterListener underneath, which sees every meter in the process, so these run on their own.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public class TelemetryMetricsTests
{
	private static readonly TrackingOptions _metricsOn = TrackingOptions.From(
		new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry },
		false
	);

	[Fact]
	public void Each_render_counts_once_with_fixed_tags()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var sink = new TelemetrySink(meterFactory);

		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			new FakeSession("s"),
			_metricsOn
		);

		var measurement = Assert.Single(renders.GetMeasurementSnapshot());
		Assert.Equal(1, measurement.Value);
		Assert.Equal("Counter", measurement.Tags[WhyDidYouRenderTelemetry.ComponentTag]);
		Assert.Equal("event", measurement.Tags[WhyDidYouRenderTelemetry.TriggerTag]);
		Assert.Equal("avoidable", measurement.Tags[WhyDidYouRenderTelemetry.VerdictTag]);
	}

	[Fact]
	public void An_intentional_render_has_its_own_trigger_tag()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(false, [], ["Click"], 1, false) { IsIntentional = true };

		new TelemetrySink(meterFactory).Write(Renders.Create(triggers: triggers), new FakeSession("s"), _metricsOn);

		Assert.Equal("intentional", Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Fact]
	public void A_warning_is_counted_with_its_kind_and_component()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);

		new TelemetrySink(meterFactory).WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), _metricsOn);

		var measurement = Assert.Single(warnings.GetMeasurementSnapshot());
		Assert.Equal("Ticker", measurement.Tags[WhyDidYouRenderTelemetry.ComponentTag]);
		Assert.Equal("state_has_changed_off_renderer_thread", measurement.Tags[WhyDidYouRenderTelemetry.WarningTag]);
	}

	[Fact]
	public void Metric_tags_have_the_documented_names_and_each_is_a_constant()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);
		var sink = new TelemetrySink(meterFactory);

		sink.Write(Renders.Create(), new FakeSession("s"), _metricsOn);
		sink.WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), _metricsOn);

		var renderTags = Assert.Single(renders.GetMeasurementSnapshot()).Tags.Keys.Order();
		var warningTags = Assert.Single(warnings.GetMeasurementSnapshot()).Tags.Keys.Order();
		Assert.Equal(["whydidyourender.component", "whydidyourender.trigger", "whydidyourender.verdict"], renderTags);
		Assert.Equal(["whydidyourender.component", "whydidyourender.warning"], warningTags);
		Assert.All(renderTags.Concat(warningTags), key => Assert.Contains(key, TelemetryTagNames.All));
	}

	[Theory]
	[InlineData("FirstRender", false, 0, false, "first")]
	[InlineData("Necessary", true, 0, false, "parameters")]
	[InlineData("Necessary", false, 2, false, "state_has_changed")]
	[InlineData("Undetermined", false, 0, true, "lifecycle")]
	[InlineData("Undetermined", false, 0, false, "none")]
	public void The_trigger_tag_takes_one_of_a_fixed_set(
		string verdict,
		bool parametersSet,
		int stateHasChangedCalls,
		bool lifecycle,
		string expected
	)
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(parametersSet, [], [], stateHasChangedCalls, lifecycle);

		new TelemetrySink(meterFactory).Write(
			Renders.Create(Enum.Parse<RenderVerdict>(verdict), triggers: triggers),
			new FakeSession("s"),
			_metricsOn
		);

		Assert.Equal(expected, Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Theory]
	[InlineData("FirstRender", true, true, 1, true, true, "first")]
	[InlineData("Necessary", true, true, 1, true, true, "intentional")]
	[InlineData("Necessary", true, true, 1, true, false, "event")]
	[InlineData("Necessary", true, false, 1, true, false, "state_has_changed")]
	[InlineData("Necessary", true, false, 0, true, false, "parameters")]
	public void When_causes_combine_the_trigger_tag_takes_the_first_in_the_documented_order(
		string verdict,
		bool parametersSet,
		bool hasEvent,
		int stateHasChangedCalls,
		bool lifecycle,
		bool intentional,
		string expected
	)
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(parametersSet, [], hasEvent ? ["Click"] : [], stateHasChangedCalls, lifecycle)
		{
			IsIntentional = intentional,
		};

		new TelemetrySink(meterFactory).Write(
			Renders.Create(Enum.Parse<RenderVerdict>(verdict), triggers: triggers),
			new FakeSession("s"),
			_metricsOn
		);

		Assert.Equal(expected, Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Fact]
	public void Render_time_is_recorded_in_seconds()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var durations = meterFactory.Collect<double>(WhyDidYouRenderTelemetry.RenderDurationInstrument);

		new TelemetrySink(meterFactory).Write(Renders.Create(duration: TimeSpan.FromMilliseconds(250)), new FakeSession("s"), _metricsOn);

		Assert.Equal(0.25, Assert.Single(durations.GetMeasurementSnapshot()).Value, 3);
	}

	[Fact]
	public void The_sink_is_off_unless_OpenTelemetry_output_is_on()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		var sink = new TelemetrySink(meterFactory);

		Assert.False(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig(), false)));
		Assert.True(sink.IsEnabled(_metricsOn));
		Assert.False(
			sink.IsEnabled(
				TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry, EnableOtelMetrics = false }, false)
			)
		);
	}

	private static ServiceProvider CreateMeterFactory() => new ServiceCollection().AddMetrics().BuildServiceProvider();
}
