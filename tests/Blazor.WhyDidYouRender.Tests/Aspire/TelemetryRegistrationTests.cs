using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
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
	public void OpenTelemetry_output_stays_on_after_a_reload_that_sets_Output()
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Output", "Both")]).Build();
		var services = new ServiceCollection();
		services.AddWhyDidYouRender(configuration);
		services.AddWhyDidYouRenderTelemetry();
		using var provider = services.BuildServiceProvider();
		var holder = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		Assert.True(holder.Current.WritesTelemetryMetrics);

		configuration["Output"] = "BrowserConsole";
		configuration.Reload();

		Assert.Equal((false, true), (holder.Current.WritesToLogger, holder.Current.WritesTelemetryMetrics));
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

	[Theory]
	[InlineData("EnableOtelTraces", "false", TelemetrySpans.None)]
	[InlineData("EnableOtelTraces", "true", TelemetrySpans.All)]
	[InlineData("OpenTelemetrySpans", "None", TelemetrySpans.None)]
	[InlineData("OpenTelemetrySpans", "Avoidable", TelemetrySpans.Avoidable)]
	public void A_span_setting_wins_over_the_3x_entry_points_default_wherever_it_is_set(string name, string value, TelemetrySpans expected)
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(name, value)]).Build();

		Assert.Equal(expected, SpansOf(services => services.AddWhyDidYouRenderAspire(configuration.Bind)));
		Assert.Equal(expected, SpansOf(services => services.AddWhyDidYouRender(configuration).AddWhyDidYouRenderAspire()));
		Assert.Equal(expected, SpansOf(services => services.AddWhyDidYouRenderAspire().AddWhyDidYouRender(configuration)));
	}

	[Fact]
	public void The_3x_entry_point_turns_spans_off_with_EnableOtelTraces_false_in_code() =>
		Assert.Equal(
			TelemetrySpans.None,
			SpansOf(services => services.AddWhyDidYouRenderAspire(config => config.EnableOtelTraces = false))
		);

	[Fact]
	public void The_startup_warning_names_EnableOtelTraces_only_when_the_app_set_it()
	{
		Assert.Empty(WarningsOf(services => services.AddWhyDidYouRenderAspire()));
		Assert.Contains(
			"EnableOtelTraces (now OpenTelemetrySpans)",
			Assert.Single(WarningsOf(services => services.AddWhyDidYouRenderAspire(config => config.EnableOtelTraces = false)))
		);
	}

	private static TelemetrySpans SpansOf(Action<IServiceCollection> register)
	{
		var services = new ServiceCollection();
		register(services);
		using var provider = services.BuildServiceProvider();
		return provider.GetRequiredService<WhyDidYouRenderOptionsHolder>().Current.TelemetrySpans;
	}

	private static List<string> WarningsOf(Action<IServiceCollection> register)
	{
		var services = new ServiceCollection();
		services.AddFakeLogging();
		register(services);
		using var provider = services.BuildServiceProvider();
		_ = provider.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		return [.. provider.GetFakeLogCollector().GetSnapshot().Where(r => r.Level >= LogLevel.Warning).Select(r => r.Message)];
	}
#pragma warning restore WDYR001
}
