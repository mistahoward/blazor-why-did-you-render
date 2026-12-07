using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tests.Aspire;

public class TelemetryRegistrationTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OpenTelemetry_output_stays_on_whatever_Output_is_set_to_before_or_after(bool isTelemetryAddedFirst)
	{
		var services = new ServiceCollection();
		if (isTelemetryAddedFirst)
			services.AddWhyDidYouRenderTelemetry();
		services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		if (!isTelemetryAddedFirst)
			services.AddWhyDidYouRenderTelemetry();
		using var provider = services.BuildServiceProvider();

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;

		Assert.True(options.WritesTelemetryMetrics);
		Assert.True(options.WritesToLogger);
		Assert.Equal(TelemetrySpans.None, options.TelemetrySpans);
	}

	[Fact]
	public void It_adds_WhyDidYouRender_when_the_app_has_not()
	{
		var services = new ServiceCollection();

		services.AddWhyDidYouRenderTelemetry();
		using var provider = services.BuildServiceProvider();

		Assert.True(provider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IRenderTrackingSession)));
		Assert.True(provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.WritesTelemetryMetrics);
	}

	[Fact]
	public void Calling_it_twice_adds_its_setup_once()
	{
		var services = new ServiceCollection();
		services.AddWhyDidYouRenderTelemetry();
		var registrationsAfterOneCall = services.Count;

		services.AddWhyDidYouRenderTelemetry();

		Assert.Equal(registrationsAfterOneCall, services.Count);
		Assert.Single(services, d => d.ServiceType == typeof(IPostConfigureOptions<WhyDidYouRenderConfig>));
	}

	[Fact]
	public void The_host_builder_overload_sets_up_the_same_and_returns_the_builder()
	{
		var builder = Host.CreateApplicationBuilder();

		var returned = builder.AddWhyDidYouRenderTelemetry();

		Assert.Same(builder, returned);
		using var host = builder.Build();
		Assert.True(host.Services.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.WritesTelemetryMetrics);
	}

#pragma warning disable WDYR001 // Checks that 3.x's AddWhyDidYouRenderAspire still behaves as documented until 5.0.
	[Fact]
	public void The_3x_entry_point_still_turns_on_OpenTelemetry_with_a_span_for_every_render()
	{
		var services = new ServiceCollection();

		services.AddWhyDidYouRenderAspire(config => config.Verbosity = TrackingVerbosity.Verbose);
		using var provider = services.BuildServiceProvider();

		var options = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current;
		Assert.True(options.WritesTelemetryMetrics);
		Assert.Equal(TelemetrySpans.All, options.TelemetrySpans);
		Assert.Equal(TrackingVerbosity.Verbose, options.Verbosity);
	}
#pragma warning restore WDYR001
}
