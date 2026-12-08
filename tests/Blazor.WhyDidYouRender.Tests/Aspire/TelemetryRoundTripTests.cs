using System.Diagnostics;
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Blazor.WhyDidYouRender.Tests.Aspire;

/// <summary>
/// Renders reach a real OpenTelemetry SDK and its in-memory exporter, both through the providers an app registers with
/// services.AddOpenTelemetry() (as Aspire's service defaults do) and through a provider the app builds itself.
/// Clicks are awaited: with the browser console output on, its first send can keep bUnit's dispatcher busy, and
/// Click() then queues the event and returns before the click's render has happened.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class TelemetryRoundTripTests
{
	[Fact]
	public async Task Render_metrics_reach_the_providers_the_app_registers_without_naming_the_meter()
	{
		var exported = new List<Metric>();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRenderTelemetry();
		bunit.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddInMemoryExporter(exported));
		var meterProvider = bunit.Services.GetRequiredService<MeterProvider>();

		var cut = bunit.Render<Counter>();
		await cut.Find("button").ClickAsync(new MouseEventArgs());
		meterProvider.ForceFlush();

		var renders = Assert.Single(
			exported,
			m => m.Name == WhyDidYouRenderTelemetry.RendersInstrument && m.MeterName == WhyDidYouRenderTelemetry.MeterName
		);
		Assert.Equal(2, SumOf(renders));
	}

	[Fact]
	public async Task Render_spans_reach_the_providers_the_app_registers_when_spans_are_asked_for()
	{
		var exported = new List<Activity>();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRenderTelemetry();
		bunit.Services.AddWhyDidYouRender(config => config.OpenTelemetrySpans = TelemetrySpans.All);
		bunit.Services.AddOpenTelemetry().WithTracing(tracing => tracing.AddInMemoryExporter(exported));
		var tracerProvider = bunit.Services.GetRequiredService<TracerProvider>();

		var cut = bunit.Render<Counter>();
		await cut.Find("button").ClickAsync(new MouseEventArgs());
		tracerProvider.ForceFlush();

		var spans = exported.Where(a => a.Source.Name == WhyDidYouRenderTelemetry.ActivitySourceName).ToList();
		Assert.Equal(2, spans.Count);
		Assert.All(spans, span => Assert.Equal(WhyDidYouRenderTelemetry.RenderSpanName, span.DisplayName));
		Assert.Equal("event", spans[^1].GetTagItem(WhyDidYouRenderTelemetry.TriggerTag));
	}

	[Fact]
	public async Task A_provider_the_app_builds_itself_collects_render_metrics_through_the_instrumentation_hook()
	{
		var exported = new List<Metric>();
		using var meterProvider = Sdk.CreateMeterProviderBuilder()
			.AddWhyDidYouRenderInstrumentation()
			.AddInMemoryExporter(exported)
			.Build();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config => config.Output |= TrackingOutput.OpenTelemetry);

		var cut = bunit.Render<Counter>();
		await cut.Find("button").ClickAsync(new MouseEventArgs());
		meterProvider.ForceFlush();

		var renders = Assert.Single(
			exported,
			m => m.Name == WhyDidYouRenderTelemetry.RendersInstrument && m.MeterName == WhyDidYouRenderTelemetry.MeterName
		);
		Assert.Equal(2, SumOf(renders));
	}

	[Fact]
	public void A_provider_the_app_builds_itself_gets_nothing_until_Output_includes_OpenTelemetry()
	{
		var exported = new List<Metric>();
		using var meterProvider = Sdk.CreateMeterProviderBuilder()
			.AddWhyDidYouRenderInstrumentation()
			.AddInMemoryExporter(exported)
			.Build();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender();

		bunit.Render<Counter>();
		meterProvider.ForceFlush();

		Assert.Empty(exported);
	}

	[Fact]
	public void A_tracer_the_app_builds_itself_collects_render_spans_through_the_instrumentation_hook()
	{
		var exported = new List<Activity>();
		using var tracerProvider = Sdk.CreateTracerProviderBuilder()
			.AddWhyDidYouRenderInstrumentation()
			.AddInMemoryExporter(exported)
			.Build();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config =>
		{
			config.Output |= TrackingOutput.OpenTelemetry;
			config.OpenTelemetrySpans = TelemetrySpans.All;
		});

		bunit.Render<Counter>();
		tracerProvider.ForceFlush();

		Assert.Single(exported, a => a.Source.Name == WhyDidYouRenderTelemetry.ActivitySourceName);
	}

	private static long SumOf(Metric metric)
	{
		long sum = 0;
		foreach (ref readonly var point in metric.GetMetricPoints())
			sum += point.GetSumLong();
		return sum;
	}

	private sealed class Counter : TrackedComponentBase
	{
		private int _count;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => _count++));
			builder.AddContent(2, _count);
			builder.CloseElement();
		}
	}
}
