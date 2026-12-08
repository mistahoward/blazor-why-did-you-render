namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>The values of WhyDidYouRenderTelemetry's tag constants, found by reflection.</summary>
internal static class TelemetryTagNames
{
	public static readonly IReadOnlySet<string> All = typeof(WhyDidYouRenderTelemetry)
		.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
		.Where(field => field.IsLiteral && field.Name.EndsWith("Tag", StringComparison.Ordinal))
		.Select(field => (string)field.GetRawConstantValue()!)
		.ToHashSet();
}
