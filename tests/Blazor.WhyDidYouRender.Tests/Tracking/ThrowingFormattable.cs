namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A user's value whose formatting is broken.</summary>
internal sealed class ThrowingFormattable : IFormattable
{
	public string ToString(string? format, IFormatProvider? formatProvider) => throw new InvalidOperationException("user code");
}
