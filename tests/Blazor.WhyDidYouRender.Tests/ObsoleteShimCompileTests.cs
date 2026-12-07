using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Compiles a small 3.x-style app against both packages, with warnings as errors, to check what the migration guide
/// promises: the shims report WDYR001, silencing WDYR001 alone makes the app build, and RenderTrackerService stays an
/// error whatever the app silences.
/// </summary>
public class ObsoleteShimCompileTests
{
	private const string UsesShims = """
		using Blazor.WhyDidYouRender.Aspire;
		using Blazor.WhyDidYouRender.Attributes;
		using Blazor.WhyDidYouRender.Configuration;
		using Blazor.WhyDidYouRender.Extensions;
		using Microsoft.Extensions.DependencyInjection;

		[StateTrackingOptions(AutoTrackSimpleTypes = false)]
		public class Widget { }

		public static class App
		{
			public static WhyDidYouRenderConfig Run(IServiceCollection services, System.IServiceProvider provider)
			{
				provider.InitializeSSRServices();
				services.AddWhyDidYouRenderAspire();
				services.AddWhyDidYouRender(config =>
				{
					config.AutoTrackSimpleTypes = false;
					config.DetectUnnecessaryRerenders = false;
					config.MaxParameterChangesToLog = 5;
				});
				return new WhyDidYouRenderConfig { EnableOpenTelemetry = true, IncludeUserInfo = false, Output = TrackingOutput.Logger };
			}
		}
		""";

	private const string UsesRenderTrackerService = """
		public static class App
		{
			public static Blazor.WhyDidYouRender.Core.RenderTrackerService? Tracker => null;
		}
		""";

	[Fact]
	public void Each_shim_is_a_WDYR001_error_when_warnings_are_errors()
	{
		var errors = Errors(Compile(UsesShims, suppressWdyr001: false));

		Assert.All(errors, error => Assert.Equal("WDYR001", error.Id));
		Assert.Equal(9, errors.Count);
	}

	[Fact]
	public void Silencing_WDYR001_alone_makes_the_app_build()
	{
		var diagnostics = Compile(UsesShims, suppressWdyr001: true)
			.GetDiagnostics()
			.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

		Assert.Empty(diagnostics);
	}

	[Fact]
	public void RenderTrackerService_stays_an_error_when_WDYR001_is_silenced()
	{
		var errors = Errors(Compile(UsesRenderTrackerService, suppressWdyr001: true));

		Assert.NotEmpty(errors);
		Assert.All(
			errors,
			error =>
			{
				Assert.Equal("WDYR001", error.Id);
				Assert.Contains("RenderTrackerService is gone in 4.0", error.GetMessage());
			}
		);
	}

	private static List<Diagnostic> Errors(CSharpCompilation compilation) =>
		[.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

	internal static CSharpCompilation Compile(string source, bool suppressWdyr001)
	{
		var options = new CSharpCompilationOptions(
			OutputKind.DynamicallyLinkedLibrary,
			nullableContextOptions: NullableContextOptions.Enable,
			generalDiagnosticOption: ReportDiagnostic.Error
		);
		if (suppressWdyr001)
			options = options.WithSpecificDiagnosticOptions([new("WDYR001", ReportDiagnostic.Suppress)]);

		return CSharpCompilation.Create("V3App", [CSharpSyntaxTree.ParseText(source)], References(), options);
	}

	/// <summary>Everything the test host loads, which includes both packages and their dependencies.</summary>
	private static IEnumerable<MetadataReference> References() =>
		((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
			.Split(Path.PathSeparator)
			.Select(path => MetadataReference.CreateFromFile(path));
}
