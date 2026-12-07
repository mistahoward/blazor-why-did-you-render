using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// The ways a 3.x app could call <c>AddWhyDidYouRender</c> still compile without a warning, and do what they did. 3.x
/// took <c>(IConfiguration? configuration = null)</c> or <c>(Action&lt;WhyDidYouRenderConfig&gt; configureOptions)</c>.
/// </summary>
public class RegistrationCompatibilityTests
{
	[Theory]
	[InlineData("services.AddWhyDidYouRender(maybeConfiguration)")]
	[InlineData("services.AddWhyDidYouRender(configuration: null)")]
	[InlineData("services.AddWhyDidYouRender((IConfiguration?)null)")]
	[InlineData("services.AddWhyDidYouRender(configureOptions: configure)")]
	public void A_3x_call_compiles_without_a_warning(string call) => Assert.Empty(ProblemsCompiling(call));

	[Fact]
	public void A_null_configuration_means_the_default_settings()
	{
		// The ! stands in for an app without nullable checks, which gets no warning before the call runs.
		var settings = SettingsAfter(services => services.AddWhyDidYouRender(configuration: null!));

		Assert.Equivalent(new WhyDidYouRenderConfig(), settings, strict: true);
	}

	[Fact]
	public void A_null_configuration_leaves_only_what_the_code_sets()
	{
		var settings = SettingsAfter(services =>
			services.AddWhyDidYouRender(null!, config => config.Verbosity = TrackingVerbosity.Verbose)
		);

		Assert.Equivalent(new WhyDidYouRenderConfig { Verbosity = TrackingVerbosity.Verbose }, settings, strict: true);
	}

	private static WhyDidYouRenderConfig SettingsAfter(Action<IServiceCollection> register)
	{
		var services = new ServiceCollection();
		register(services);
		using var provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptionsMonitor<WhyDidYouRenderConfig>>().CurrentValue;
	}

	private static IEnumerable<Diagnostic> ProblemsCompiling(string call)
	{
		var source = $$"""
			using System;
			using Blazor.WhyDidYouRender.Configuration;
			using Blazor.WhyDidYouRender.Extensions;
			using Microsoft.Extensions.Configuration;
			using Microsoft.Extensions.DependencyInjection;

			public static class App
			{
				public static IServiceCollection Register(
					IServiceCollection services,
					IConfiguration configuration,
					IConfiguration? maybeConfiguration,
					Action<WhyDidYouRenderConfig> configure
				) => {{call}};
			}
			""";
		return ObsoleteShimCompileTests
			.Compile(source, suppressWdyr001: false)
			.GetDiagnostics()
			.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
	}
}
